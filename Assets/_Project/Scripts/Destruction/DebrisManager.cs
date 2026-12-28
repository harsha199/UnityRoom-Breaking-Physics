using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Owns all debris. This is what keeps a destruction game smooth on a phone:
    ///  - fractured prefabs are pooled, so nothing is Instantiated or Destroyed while you smash;
    ///  - pieces ride on pooled group bodies, with a hard cap on awake ones (LevelBudgets.AwakeBodies): the oldest shrink away;
    ///  - pieces lying still on solid ground get their physics frozen, and thaw if hit;
    ///  - per-frame work is spread out (a few sleep checks and prewarms each frame).
    /// One is created automatically if the scene has none; add one yourself to tune the numbers.
    /// </summary>
    [AddComponentMenu("Rage Room/Debris Manager")]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class DebrisManager : MonoBehaviour
    {
        [Header("Budget")]
        [Tooltip("Seconds an evicted piece group takes to shrink away.")]
        [Min(0.01f)] public float shrinkTime = 0.35f;

        [Tooltip("New piece groups ignore their siblings for this long, so pieces that spawn touching don't push each other apart (needs the DebrisFresh layer).")]
        [Min(0f)] public float freshTime = 0.15f;

        [Header("Spreading the work over frames")]
        [Min(1)] public int sleepChecksPerFrame = 24;
        [Min(1)] public int prewarmPerFrame = 2;

        [Tooltip("Seconds the pieces of a reclaimed set take to shrink away (when a prefab's pool runs dry).")]
        [Min(0.01f)] public float reclaimTime = 0.2f;

        [Tooltip("Pooled group bodies created per frame while the level loads.")]
        [Min(1)] public int groupPrewarmPerFrame = 64;

        /// <summary>Tests only: a smaller awake-body budget than the graphics level's (0 = use LevelBudgets).</summary>
        internal int awakeBodiesOverride;

        static DebrisManager s_instance;

        /// <summary>The scene's manager, created on first use. Null in edit mode or while quitting.</summary>
        public static DebrisManager Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Debris Manager]").AddComponent<DebrisManager>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>Most group bodies awake at once (LevelBudgets.AwakeBodies).</summary>
        public int AwakeBodies => awakeBodiesOverride > 0 ? awakeBodiesOverride : LevelBudgets.AwakeBodies;

        /// <summary>Group bodies currently simulated (not counting groups that kept their object's own body).</summary>
        public int LiveCount => _liveGroups.Count;

        /// <summary>The awake-body budget under its 3.x name: read-only now, set by the graphics level (<see cref="AwakeBodies"/>).</summary>
        public int maxLiveFragments => AwakeBodies;

        /// <summary>Group bodies handed out this frame; capped at LevelBudgets.NewBodiesPerFrame.</summary>
        public int NewBodiesThisFrame
        {
            get
            {
                if (_newBodiesFrame != Time.frameCount) { _newBodiesFrame = Time.frameCount; _newBodies = 0; }
                return _newBodies;
            }
        }

        /// <summary>Of the live groups, how many have settled and had their physics frozen.</summary>
        public int FrozenCount
        {
            get
            {
                int frozen = 0;
                for (int i = 0; i < _liveGroups.Count; i++)
                    if (_liveGroups[i].IsFrozen) frozen++;
                return frozen;
            }
        }

        /// <summary>Raised for every puff of dust: where, which material, and how much volume (m³) it stands for.</summary>
        public event System.Action<Vector3, BreakableMaterialProfile, float> Dusted;

        /// <summary>Pooled group bodies created so far (they are never destroyed).</summary>
        internal int GroupsCreated => _groupsCreated;
        internal int GroupPoolSize => AwakeBodies + LevelBudgets.NewBodiesPerFrame;

        /// <summary>Pooled bodies for parts that roll or flutter by themselves: none until an item that has such parts is in the room.</summary>
        internal int PartsCreated => _partsCreated;

        sealed class Pool
        {
            public readonly Stack<FragmentSet> free = new Stack<FragmentSet>();
            public readonly List<FragmentSet> inUse = new List<FragmentSet>();
            public int created;
            public int prewarmTarget;
            public float nearest = float.PositiveInfinity;
        }

        struct GroupAge
        {
            public readonly PieceGroup group;
            public readonly int stamp;
            public GroupAge(PieceGroup group, int stamp)
            {
                this.group = group;
                this.stamp = stamp;
            }
        }

        readonly Dictionary<FragmentSet, Pool> _pools = new Dictionary<FragmentSet, Pool>();
        readonly List<FragmentSet> _prewarmQueue = new List<FragmentSet>();
        Collider[] _overlaps = new Collider[64]; // grows when a query fills it: see WakeAround

        readonly Stack<PieceGroup> _freeGroups = new Stack<PieceGroup>(256);
        readonly List<PieceGroup> _liveGroups = new List<PieceGroup>(256);
        readonly Queue<GroupAge> _groupAge = new Queue<GroupAge>(256);
        readonly List<PieceGroup> _freshGroups = new List<PieceGroup>(128);
        readonly List<PieceGroup> _shrinkingGroups = new List<PieceGroup>(64);
        readonly Stack<PieceGroup> _freeParts = new Stack<PieceGroup>(32);
        bool _wantsParts;
        int _partsCreated;
        Transform _groupRoot;
        int _groupsCreated;
        int _groupSleepCursor;
        int _newBodiesFrame = -1;
        int _newBodies;
        int _setOrder;

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("More than one DebrisManager in the scene; removing the extra one.", this);
                Destroy(this);
                return;
            }
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        /// <summary>
        /// Ask for copies of a fractured prefab to be built ahead of time (spread over a few frames). Each breakable
        /// in the scene asks for its own; a prefab keeps at most LevelBudgets.PooledSetsPerPrefab. Prefabs whose
        /// breakables are nearest the player are built first.
        /// </summary>
        public void Prewarm(FragmentSet prefab, int copies) => Prewarm(prefab, copies, transform.position);

        /// <summary>As <see cref="Prewarm(FragmentSet, int)"/>, for a breakable standing at <paramref name="at"/>.</summary>
        public void Prewarm(FragmentSet prefab, int copies, Vector3 at)
        {
            if (prefab == null || copies <= 0) return;
            if (prefab.Graph != null && prefab.Graph.HasMovingParts) _wantsParts = true;
            Pool pool = GetPool(prefab);
            Camera view = Camera.main;
            if (view != null) pool.nearest = Mathf.Min(pool.nearest, (at - view.transform.position).sqrMagnitude);
            int target = Mathf.Min(LevelBudgets.PooledSetsPerPrefab, pool.prewarmTarget + copies);
            if (target <= pool.prewarmTarget) return;
            pool.prewarmTarget = target;
            if (!_prewarmQueue.Contains(prefab)) _prewarmQueue.Add(prefab);
        }

        // ---------------- Glue path: pooled sets and group bodies ----------------

        /// <summary>
        /// A pooled set of <paramref name="prefab"/>'s pieces for <paramref name="owner"/> to break into. Never
        /// instantiates once the pool is warm: when it's empty, the oldest set in use is reclaimed (its pieces vanish).
        /// When this takes the last free set, the oldest set in use starts shrinking away so the next break finds one.
        /// </summary>
        internal FragmentSet TakeSet(FragmentSet prefab, Breakable owner)
        {
            if (prefab == null) return null;
            Pool pool = GetPool(prefab);
            FragmentSet set = PopFree(pool);
            if (set == null)
            {
                FragmentSet oldest = OldestInUse(pool, true);
                if (oldest == null) oldest = OldestInUse(pool, false);
                if (oldest != null) { ReleaseSet(oldest); set = PopFree(pool); }
            }
            if (set == null && pool.created < Mathf.Max(1, LevelBudgets.PooledSetsPerPrefab))
                set = CreateInstance(prefab, pool); // only before the pool is warm (the level is still loading)
            if (set == null) return null;

            set.InUse = true;
            set.recycling = false;
            set.Owner = owner;
            set.takenOrder = ++_setOrder;
            pool.inUse.Add(set);

            if (pool.free.Count == 0 && pool.inUse.Count > 1 && OldestInUse(pool, true) == null)
            {
                FragmentSet next = OldestInUse(pool, false);
                if (next != null && next != set) ReclaimSet(next, reclaimTime);
            }
            return set;
        }

        /// <summary>Finish with a set now: its groups go back to the pool and its pieces back into it.</summary>
        internal void ReleaseSet(FragmentSet set)
        {
            if (set == null) return;
            for (int i = _liveGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _liveGroups[i];
                if (SetOf(g) == set) { RemoveLiveGroup(g); RetireGroup(g, false); }
            }
            for (int i = _shrinkingGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _shrinkingGroups[i];
                if (SetOf(g) == set) { SwapRemove(_shrinkingGroups, i); RetireGroup(g, false); }
            }
            Breakable owner = set.Owner;
            System.Action reclaimed = set.onReclaimed;
            set.onReclaimed = null;
            set.ReturnPieces();
            FragmentSet prefab = set.SourcePrefab;
            if (prefab != null)
            {
                Pool pool = GetPool(prefab);
                pool.inUse.Remove(set);
                if (!pool.free.Contains(set)) pool.free.Push(set);
            }
            if (owner != null && reclaimed != null) reclaimed();
        }

        /// <summary>Shrink a set's pieces away over <paramref name="seconds"/>, then return it to the pool.</summary>
        internal void ReclaimSet(FragmentSet set, float seconds)
        {
            if (set == null || !set.InUse) return;
            set.recycling = true;
            int shrinking = 0;
            for (int i = _liveGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _liveGroups[i];
                if (SetOf(g) != set) continue;
                BeginShrinkGroup(g, seconds);
                shrinking++;
            }
            for (int i = 0; i < _shrinkingGroups.Count; i++) if (SetOf(_shrinkingGroups[i]) == set) shrinking++;
            if (shrinking == 0) ReleaseSet(set);
        }

        /// <summary>
        /// A pooled body for one group of <paramref name="owner"/>'s pieces, with the group's mass properties (item
        /// frame; mass floored at max(profile.minFragmentMass, 5 g)). Null once this frame's cap of new bodies is
        /// reached: the caller turns that group into dust. Makes room by shrinking the oldest live group when the
        /// awake budget is full. The caller places it and adds the pieces.
        /// </summary>
        public PieceGroup SpawnGroup(Breakable owner, int groupId, MassProperties props, BodyClass cls)
        {
            if (NewBodiesThisFrame >= LevelBudgets.NewBodiesPerFrame) return null;
            MakeGroupRoom(1);
            PieceGroup g = TakeFreeGroup();
            if (g == null) return null;

            float floor = Mathf.Max(owner != null && owner.profile != null ? owner.profile.minFragmentMass : 0f, MinGroupMass);
            if (props.mass < floor)
            {
                if (props.mass > 0f) props = props.WithMass(floor);
                else { props.mass = floor; props.inertiaTensor = Vector3.one * 1e-7f; props.inertiaTensorRotation = Quaternion.identity; }
            }
            g.Assign(owner, groupId, props, cls);
            RegisterGroup(g);
            _newBodies++;
            return g;
        }

        /// <summary>
        /// As <see cref="SpawnGroup"/>, for one loose part that moves by itself: a gear that rolls, a sheet that glides
        /// down. A sheet keeps its real few grams. With every such body in use it falls like any other piece.
        /// </summary>
        internal PieceGroup SpawnPart(Breakable owner, int groupId, MassProperties props, BodyClass cls, in BreakGraph.Piece part)
        {
            if (NewBodiesThisFrame >= LevelBudgets.NewBodiesPerFrame) return null;
            PieceGroup g = props.mass > 0f ? TakeFreePart() : null;
            if (g == null) return SpawnGroup(owner, groupId, props, cls);
            MakeGroupRoom(1);
            if (!part.Flutters && props.mass < MinGroupMass) props = props.WithMass(MinGroupMass);
            g.Assign(owner, groupId, props, cls);
            g.Part.ActAs(part, props);
            RegisterGroup(g);
            _newBodies++;
            return g;
        }

        PieceGroup TakeFreePart()
        {
            if (_freeParts.Count == 0) FinishOldestShrinking(true);
            if (_freeParts.Count > 0) return _freeParts.Pop();
            return _partsCreated < LevelBudgets.MovingParts ? CreatePart() : null; // the pool isn't warm yet (still loading)
        }

        PieceGroup CreatePart()
        {
            PieceGroup g = NewBody("Loose Part");
            g.MakePart();
            _partsCreated++;
            return g;
        }

        /// <summary>Lightest group body: about 1:1000 against the 6.4 kg bowling ball rolling over shards (§6.13).</summary>
        public const float MinGroupMass = 0.005f;

        /// <summary>A puff of dust standing in for <paramref name="volume"/> m³ of broken material.</summary>
        public void Dust(Vector3 point, BreakableMaterialProfile profile, float volume)
        {
            if (profile == null || !(volume > 0f)) return;
            ParticleSystem puff = profile.smallDebrisEffect != null ? profile.smallDebrisEffect : profile.hitEffect;
            if (puff != null) FxPool.Play(puff, point, Quaternion.identity);
            Dusted?.Invoke(point, profile, volume);
        }

        static FragmentSet SetOf(PieceGroup g)
        {
            IReadOnlyList<Fragment> pieces = g.Pieces;
            for (int i = 0; i < pieces.Count; i++)
                if (pieces[i] != null && pieces[i].Set != null) return pieces[i].Set;
            return null;
        }

        static FragmentSet PopFree(Pool pool)
        {
            while (pool.free.Count > 0)
            {
                FragmentSet set = pool.free.Pop();
                if (set != null) return set;
            }
            return null;
        }

        static FragmentSet OldestInUse(Pool pool, bool recycling)
        {
            FragmentSet oldest = null;
            for (int i = 0; i < pool.inUse.Count; i++)
            {
                FragmentSet s = pool.inUse[i];
                if (s == null || s.recycling != recycling) continue;
                if (oldest == null || s.takenOrder < oldest.takenOrder) oldest = s;
            }
            return oldest;
        }

        PieceGroup TakeFreeGroup()
        {
            while (_freeGroups.Count > 0)
            {
                PieceGroup g = _freeGroups.Pop();
                if (g != null) return g;
            }
            FinishOldestShrinking(false);
            if (_freeGroups.Count > 0) return _freeGroups.Pop();
            if (_groupsCreated < GroupPoolSize) return CreateGroup(); // the pool isn't warm yet (still loading)
            return null;
        }

        /// <summary>Out of bodies: finish the group that has been shrinking longest, now. Bodies for moving parts are a pool of their own.</summary>
        void FinishOldestShrinking(bool parts)
        {
            int oldest = -1;
            for (int i = 0; i < _shrinkingGroups.Count; i++)
                if ((_shrinkingGroups[i].Part != null) == parts
                    && (oldest < 0 || _shrinkingGroups[i].shrinkStartedAt < _shrinkingGroups[oldest].shrinkStartedAt)) oldest = i;
            if (oldest < 0) return;
            PieceGroup g = _shrinkingGroups[oldest];
            SwapRemove(_shrinkingGroups, oldest);
            RetireGroup(g, true);
        }

        PieceGroup CreateGroup()
        {
            PieceGroup g = NewBody("Piece Group");
            _groupsCreated++;
            return g;
        }

        PieceGroup NewBody(string bodyName)
        {
            if (_groupRoot == null)
            {
                _groupRoot = new GameObject("[Piece Groups]").transform;
                _groupRoot.SetParent(transform, false);
            }
            var go = new GameObject(bodyName);
            go.SetActive(false);
            go.transform.SetParent(_groupRoot, false);
            go.AddComponent<Rigidbody>();
            PieceGroup g = go.AddComponent<PieceGroup>();
            g.Init();
            g.GroupId = -1;
            return g;
        }

        void RunGroupPrewarm()
        {
            int budget = groupPrewarmPerFrame;
            int target = GroupPoolSize;
            while (_groupsCreated < target && budget-- > 0) _freeGroups.Push(CreateGroup());
            while (_wantsParts && _partsCreated < LevelBudgets.MovingParts && budget-- > 0) _freeParts.Push(CreatePart());
        }

        void RegisterGroup(PieceGroup g)
        {
            g.state = PieceGroup.State.Live;
            g.stamp++;
            g.activatedAt = Time.time;
            g.sleepingSince = -1f;
            g.liveIndex = _liveGroups.Count;
            _liveGroups.Add(g);
            _groupAge.Enqueue(new GroupAge(g, g.stamp));

            int fresh = RageRoomLayers.FreshDebris;
            int debris = RageRoomLayers.Debris;
            if (fresh >= 0 && freshTime > 0f)
            {
                g.SetLayer(fresh);
                g.isFresh = true;
                _freshGroups.Add(g);
            }
            else
            {
                g.SetLayer(debris >= 0 ? debris : 0);
            }
        }

        void MakeGroupRoom(int incoming)
        {
            int allowed = Mathf.Max(0, AwakeBodies - incoming);
            while (_liveGroups.Count > allowed && _groupAge.Count > 0)
            {
                GroupAge oldest = _groupAge.Dequeue();
                if (IsCurrent(oldest)) BeginShrinkGroup(oldest.group, shrinkTime);
            }
            if (_groupAge.Count > AwakeBodies * 4 + 64)
            {
                int count = _groupAge.Count;
                for (int i = 0; i < count; i++)
                {
                    GroupAge entry = _groupAge.Dequeue();
                    if (IsCurrent(entry)) _groupAge.Enqueue(entry);
                }
            }
        }

        static bool IsCurrent(GroupAge entry)
            => entry.group != null && entry.group.state == PieceGroup.State.Live && entry.group.stamp == entry.stamp;

        void PromoteFreshGroups(float now)
        {
            int debris = RageRoomLayers.Debris;
            for (int i = _freshGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _freshGroups[i];
                bool stillFresh = g != null && g.state == PieceGroup.State.Live && g.isFresh;
                if (stillFresh && now - g.activatedAt < freshTime) continue;
                if (stillFresh)
                {
                    g.isFresh = false;
                    g.SetLayer(debris >= 0 ? debris : 0);
                }
                SwapRemove(_freshGroups, i);
            }
        }

        void CheckGroupSleepers(float now)
        {
            int checks = Mathf.Min(sleepChecksPerFrame, _liveGroups.Count);
            for (int k = 0; k < checks && _liveGroups.Count > 0; k++)
            {
                if (_groupSleepCursor >= _liveGroups.Count) _groupSleepCursor = 0;
                PieceGroup g = _liveGroups[_groupSleepCursor++];
                BreakableMaterialProfile profile = g.Profile;
                if (g.Body == null) continue;
                if (profile != null && profile.maxLifetime > 0f && now - g.activatedAt > profile.maxLifetime)
                {
                    BeginShrinkGroup(g, shrinkTime);
                    continue;
                }
                if (g.IsFrozen) continue;
                if (!g.Body.IsSleeping())
                {
                    g.sleepingSince = -1f;
                    continue;
                }
                if (g.sleepingSince < 0f)
                {
                    g.sleepingSince = now;
                    continue;
                }
                float wait = profile != null ? profile.freezeAfterSleep : 2f;
                if (now - g.sleepingSince >= wait && RestsOnSolidGround(g.Bounds())) g.Freeze();
            }
        }

        void BeginShrinkGroup(PieceGroup g, float seconds)
        {
            if (g.state != PieceGroup.State.Live) return;
            RemoveLiveGroup(g);
            g.state = PieceGroup.State.Shrinking;
            g.shrinkStartedAt = Time.time;
            g.shrinkDuration = Mathf.Max(0.01f, seconds);
            Bounds area = g.Bounds();
            g.SetCollidersEnabled(false);
            WakeAround(area); // anything balanced on this group should fall, not float
            if (g.Body != null) g.Body.isKinematic = true;
            _shrinkingGroups.Add(g);
        }

        void UpdateShrinkingGroups(float now)
        {
            for (int i = _shrinkingGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _shrinkingGroups[i];
                if (g == null) { SwapRemove(_shrinkingGroups, i); continue; }
                float t = (now - g.shrinkStartedAt) / g.shrinkDuration;
                if (t < 1f)
                {
                    g.transform.localScale = Vector3.one * (1f - t * t);
                    continue;
                }
                SwapRemove(_shrinkingGroups, i);
                RetireGroup(g, true);
            }
        }

        /// <summary>Back to the pool; a reclaimed set with nothing left out goes back to its pool too.</summary>
        void RetireGroup(PieceGroup g, bool releaseFinishedSet)
        {
            if (g == null) return;
            FragmentSet set = SetOf(g);
            g.Release();
            g.transform.SetParent(_groupRoot != null ? _groupRoot : transform, false);
            (g.Part != null ? _freeParts : _freeGroups).Push(g);
            if (!releaseFinishedSet || set == null || !set.recycling) return;
            for (int i = 0; i < _liveGroups.Count; i++) if (SetOf(_liveGroups[i]) == set) return;
            for (int i = 0; i < _shrinkingGroups.Count; i++) if (SetOf(_shrinkingGroups[i]) == set) return;
            ReleaseSet(set);
        }

        /// <summary>A live group that stops dead (it hit the visor): back to the pool this frame, its set released if it was the last piece out.</summary>
        internal void RetireNow(PieceGroup g)
        {
            if (g == null || g.state != PieceGroup.State.Live) return;
            RemoveLiveGroup(g);
            RetireGroup(g, true);
        }

        void RemoveLiveGroup(PieceGroup g)
        {
            int index = g.liveIndex;
            if (index < 0 || index >= _liveGroups.Count || _liveGroups[index] != g)
            {
                index = _liveGroups.IndexOf(g);
                if (index < 0) return;
            }
            int last = _liveGroups.Count - 1;
            if (index < last)
            {
                PieceGroup moved = _liveGroups[last];
                _liveGroups[index] = moved;
                moved.liveIndex = index;
            }
            _liveGroups.RemoveAt(last);
            g.liveIndex = -1;
        }

        static void SwapRemove(List<PieceGroup> list, int index)
        {
            int last = list.Count - 1;
            if (index < last) list[index] = list[last];
            list.RemoveAt(last);
        }

        /// <summary>Wake (and un-freeze) everything resting in an area, e.g. when what it rested on vanished.</summary>
        public void WakeAround(Bounds area)
        {
            area.Expand(0.1f);
            // OverlapBoxNonAlloc drops whatever doesn't fit the buffer, which would leave part of a deep heap frozen
            // in mid-air. If the buffer fills up, double it and ask again (it's reused from then on).
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(area.center, area.extents, _overlaps, Quaternion.identity,
                       Physics.AllLayers, QueryTriggerInteraction.Ignore)) == _overlaps.Length)
                _overlaps = new Collider[_overlaps.Length * 2];
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = _overlaps[i].attachedRigidbody;
                if (body == null) continue;
                var group = body.GetComponent<PieceGroup>();
                if (group != null)
                {
                    if (group.state == PieceGroup.State.Live) group.Thaw();
                    continue;
                }
                if (!body.isKinematic) body.WakeUp();
            }
        }

        /// <summary>Remove all debris immediately (for resetting the room).</summary>
        public void ClearAll()
        {
            foreach (Pool pool in _pools.Values)
                for (int i = pool.inUse.Count - 1; i >= 0; i--) ReleaseSet(pool.inUse[i]);
            while (_liveGroups.Count > 0)
            {
                PieceGroup g = _liveGroups[_liveGroups.Count - 1];
                RemoveLiveGroup(g);
                RetireGroup(g, false);
            }
            for (int i = _shrinkingGroups.Count - 1; i >= 0; i--) RetireGroup(_shrinkingGroups[i], false);
            _shrinkingGroups.Clear();
            _freshGroups.Clear();
            _groupAge.Clear();
        }

        /// <summary>Pieces that fell out of the room are taken away, so they stop counting against the budget.</summary>
        void RetireFallen()
        {
            for (int i = _liveGroups.Count - 1; i >= 0; i--)
            {
                PieceGroup g = _liveGroups[i];
                if (g.transform.position.y >= RealWorldPhysics.LostBelow) continue;
                RemoveLiveGroup(g);
                RetireGroup(g, false);
            }
        }

        void Update()
        {
            float now = Time.time;
            RunGroupPrewarm();
            RunPrewarm();
            PromoteFreshGroups(now);
            CheckGroupSleepers(now);
            RetireFallen();
            UpdateShrinkingGroups(now);
        }

        Pool GetPool(FragmentSet prefab)
        {
            if (!_pools.TryGetValue(prefab, out Pool pool))
            {
                pool = new Pool();
                _pools.Add(prefab, pool);
            }
            return pool;
        }

        FragmentSet CreateInstance(FragmentSet prefab, Pool pool)
        {
            // Created active so every piece runs Awake now (not mid-smash), then parked inactive.
            FragmentSet set = Instantiate(prefab, transform);
            set.name = prefab.name;
            set.SourcePrefab = prefab;
            set.gameObject.SetActive(false);
            pool.created++;
            return set;
        }

        void RunPrewarm()
        {
            int budget = prewarmPerFrame;
            // Nearest to the player first (insertion sort; the queue holds one entry per prefab).
            for (int i = 1; i < _prewarmQueue.Count; i++)
            {
                FragmentSet item = _prewarmQueue[i];
                float d = item != null ? GetPool(item).nearest : float.PositiveInfinity;
                int j = i - 1;
                while (j >= 0 && (_prewarmQueue[j] != null ? GetPool(_prewarmQueue[j]).nearest : float.PositiveInfinity) < d)
                {
                    _prewarmQueue[j + 1] = _prewarmQueue[j];
                    j--;
                }
                _prewarmQueue[j + 1] = item;
            }
            for (int i = _prewarmQueue.Count - 1; i >= 0 && budget > 0; i--)
            {
                FragmentSet prefab = _prewarmQueue[i];
                if (prefab == null)
                {
                    _prewarmQueue.RemoveAt(i);
                    continue;
                }
                Pool pool = GetPool(prefab);
                while (pool.created < pool.prewarmTarget && budget > 0)
                {
                    pool.free.Push(CreateInstance(prefab, pool));
                    budget--;
                }
                if (pool.created >= pool.prewarmTarget) _prewarmQueue.RemoveAt(i);
            }
        }

        bool RestsOnSolidGround(Bounds b)
        {
            int mask = Physics.DefaultRaycastLayers & ~DebrisMask();
            if (!Physics.Raycast(b.center, Vector3.down, out RaycastHit hit, b.extents.y + 0.05f, mask, QueryTriggerInteraction.Ignore))
                return false;
            return hit.rigidbody == null || hit.rigidbody.isKinematic;
        }

        static int DebrisMask()
        {
            int mask = 0;
            if (RageRoomLayers.Debris >= 0) mask |= 1 << RageRoomLayers.Debris;
            if (RageRoomLayers.FreshDebris >= 0) mask |= 1 << RageRoomLayers.FreshDebris;
            return mask;
        }

    }
}
