using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The safety visor the player wears (spec §6.14). What breaks nearby throws pieces at the camera: any piece whose path
    /// crosses the camera inside 0.2 s hits the visor and stops there, and a heavy break within 2 m sends up to three pieces
    /// at the edges of the view on purpose. Each material leaves its own thing on the visor, which slides down and fades.
    /// At most 24 items at once (the oldest goes first), the middle of the view is never covered for more than half a second,
    /// and the settings can switch it all off. The items are 24 pooled quads under the camera, made once.
    /// </summary>
    [AddComponentMenu("Rage Room/Visor")]
    [DisallowMultipleComponent]
    public class Visor : MonoBehaviour
    {
        public Camera viewCamera;

        [Tooltip("RageRoom/VisorDrop: bends the view behind each item. Used where the shader is there, runs, and the level isn't Low.")]
        public Material refractionMaterial;

        [Tooltip("A plain alpha-blended unlit sprite: used wherever the refraction material can't be.")]
        public Material spriteMaterial;

        [Tooltip("One alpha mask for each VisorShape (Drop, Shard, Star, Smudge, Spark).")]
        public Texture2D[] masks = new Texture2D[ShapeCount];

        [Tooltip("The matching normal maps, which say which way each shape bends the light.")]
        public Texture2D[] normals = new Texture2D[ShapeCount];

        [Tooltip("The small tick of a shard or chip landing on the visor.")]
        public SoundSet tick;

        [Tooltip("The soft splat of juice or water.")]
        public SoundSet splat;

        public const int MaxItems = 24;
        const int ShapeCount = 5;

        /// <summary>How far, in degrees, a piece may be turned toward the camera: the break's natural spread.</summary>
        public const float SpreadHalfAngle = 25f;

        const float CentreClearSeconds = 0.3f;   // slides out of the middle in this long, so never longer than 0.5 s there
        const float MinTickGap = 0.04f;          // a shatter's twenty hits are a patter, not twenty voices
        const float PowderGap = 0.5f;
        const float QuadDepth = 0.1f;            // m in front of the camera (past the near plane, in front of the weapon)

        /// <summary>The visor on the main camera: the extinguisher and the dragon reach it through this.</summary>
        public static Visor Main { get; private set; }

        public int ActiveCount { get; private set; }

        /// <summary>True while the quads bend the view; false while they are plain sprites.</summary>
        internal bool Refracting { get; private set; }

        /// <summary>In third person nothing sticks before your eyes: the items go on as always but are not drawn.</summary>
        internal bool Covered
        {
            get => _covered;
            set
            {
                if (_covered == value) return;
                _covered = value;
                for (int i = 0; i < MaxItems; i++) if (_drawn[i] != null) _drawn[i].enabled = !value;
            }
        }
        bool _covered;
        readonly MeshRenderer[] _drawn = new MeshRenderer[MaxItems];

        internal int EvictedCount;
        internal Vector2 LastHitScreen;

        public struct Redirect
        {
            public PieceGroup group;
            public float degrees;
            public Vector2 screen;
        }

        /// <summary>The pieces the last heavy break turned toward the camera.</summary>
        internal readonly List<Redirect> LastRedirects = new List<Redirect>(VisorHits.MaxSent);
        /// <summary>The speed (m/s) of each piece the last break showed the visor, as it judged them. For tests.</summary>
        internal readonly List<float> LastSeenSpeeds = new List<float>(16);

        struct Item
        {
            public bool active;
            public VisorItemKind kind;
            public int serial;
            public Vector2 pos, vel, acc;
            public float age, life, size, width, rot, spin;
        }

        struct Pending
        {
            public PieceGroup group;
            public float due;
            public Vector2 screen;
            public VisorRule rule;
        }

        readonly Item[] _items = new Item[MaxItems];
        readonly Transform[] _quads = new Transform[MaxItems];
        readonly Material[] _materials = new Material[MaxItems];
        readonly List<Pending> _pending = new List<Pending>(16);

        /// <summary>A break waiting for its blow to take effect: PhysX applies AddForce impulses in the next step.</summary>
        struct Deferred
        {
            public int tick;
            public Vector3 point;
            public BreakKind kind;
            public RealMaterial made;
            public List<PieceGroup> groups;
        }
        const int StepsForImpulses = 2;
        const int MaxDeferred = 32;
        readonly List<Deferred> _deferred = new List<Deferred>(8);
        readonly Stack<List<PieceGroup>> _spareLists = new Stack<List<PieceGroup>>();
        int _ticks;
        readonly List<Vector3> _velocities = new List<Vector3>(32);
        readonly List<PieceGroup> _movers = new List<PieceGroup>(32);
        readonly List<int> _picked = new List<int>(VisorHits.MaxSent);
        int _serial;
        float _lastTick = -10f, _lastPowder = -10f;
        Mesh _quadMesh;

        void Awake()
        {
            if (viewCamera == null) viewCamera = GetComponent<Camera>();
            if ((spriteMaterial == null && refractionMaterial == null) || viewCamera == null) return;
            _quadMesh = new Mesh { name = "Visor Quad" };
            _quadMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            _quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            _quadMesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            for (int i = 0; i < MaxItems; i++)
            {
                var quad = new GameObject("Visor Item " + i);
                quad.transform.SetParent(transform, false);
                quad.AddComponent<MeshFilter>().sharedMesh = _quadMesh;
                var renderer = quad.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = !_covered;
                quad.SetActive(false);
                _quads[i] = quad.transform;
                _drawn[i] = renderer;
            }
            RefreshMaterials();
        }

        /// <summary>
        /// Chooses what the quads are drawn with: the refraction material where the shader is in the project, runs on this
        /// device and the graphics level isn't Low; otherwise the plain sprite material (spec §6.14).
        /// </summary>
        internal void RefreshMaterials()
        {
            Refracting = refractionMaterial != null && refractionMaterial.shader != null && refractionMaterial.shader.isSupported && LevelBudgets.VisorRefraction;
            Material source = Refracting || spriteMaterial == null ? refractionMaterial : spriteMaterial;
            if (source == null) return;
            for (int i = 0; i < MaxItems; i++)
            {
                if (_quads[i] == null) continue;
                if (_materials[i] != null) Destroy(_materials[i]);
                _materials[i] = new Material(source);
                _quads[i].GetComponent<MeshRenderer>().sharedMaterial = _materials[i];
                if (_items[i].active) ApplyShape(i, VisorHits.ShapeOf(_items[i].kind));
            }
        }

        void ApplyShape(int i, VisorShape shape)
        {
            Material m = _materials[i];
            if (m == null) return;
            Texture2D mask = masks != null && (int)shape < masks.Length ? masks[(int)shape] : null;
            Texture2D normal = normals != null && (int)shape < normals.Length ? normals[(int)shape] : null;
            m.SetTexture(Refracting ? "_MainTex" : "_BaseMap", mask);
            if (Refracting) m.SetTexture("_NormalMap", normal);
        }

        void OnEnable()
        {
            Main = this;
            Breakable.AnySeparated += OnSeparated;
        }

        void OnDisable()
        {
            Breakable.AnySeparated -= OnSeparated;
            for (int i = 0; i < _deferred.Count; i++) { _deferred[i].groups.Clear(); _spareLists.Push(_deferred[i].groups); }
            _deferred.Clear();
            if (Main == this) Main = null;
        }

        void OnDestroy()
        {
            if (_quadMesh != null) Destroy(_quadMesh);
            for (int i = 0; i < MaxItems; i++) if (_materials[i] != null) Destroy(_materials[i]);
        }

        void OnSeparated(Breakable source, BreakEvent e)
        {
            if (!FeelSettings.VisorEffectsEnabled || source == null) return;
            if (!source.TryGetComponent(out RealBody body)) return;
            IReadOnlyList<PieceGroup> groups = e.newGroupBodies;
            if (groups == null || groups.Count == 0 || _deferred.Count >= MaxDeferred) return; // a cosmetic: skip it in a huge smash
            // A weapon's blow is added to the pieces with AddForce, which PhysX applies in the next simulation step: judge them
            // two steps on (one for the step that applies it, one more so FixedUpdate runs after it), when their speeds are real.
            List<PieceGroup> copy = _spareLists.Count > 0 ? _spareLists.Pop() : new List<PieceGroup>(16);
            copy.Clear();
            for (int i = 0; i < groups.Count; i++) copy.Add(groups[i]);
            _deferred.Add(new Deferred { tick = _ticks, point = e.point, kind = e.kind, made = body.material, groups = copy });
        }

        void FixedUpdate()
        {
            _ticks++;
            for (int i = 0; i < _deferred.Count; )
            {
                Deferred d = _deferred[i];
                if (_ticks - d.tick < StepsForImpulses) { i++; continue; }
                _deferred.RemoveAt(i);
                Consider(d.point, d.kind, d.made, d.groups);
                d.groups.Clear();
                _spareLists.Push(d.groups);
            }
        }

        /// <summary>
        /// A break at 'breakPoint': turn a few pieces toward the camera if it was heavy and close, then watch every piece that
        /// will cross the camera inside the next 0.2 s; each one hits the visor when it gets there, and stops.
        /// </summary>
        internal void Consider(Vector3 breakPoint, BreakKind kind, RealMaterial made, IReadOnlyList<PieceGroup> groups)
        {
            LastRedirects.Clear();
            LastSeenSpeeds.Clear();
            if (!FeelSettings.VisorEffectsEnabled || viewCamera == null || groups == null) return;
            Vector3 camPos = viewCamera.transform.position;
            float distance = Vector3.Distance(breakPoint, camPos);
            if (!VisorHits.InRange(distance)) return;
            VisorRule rule = VisorHits.RuleFor(made, out _);
            if (!rule.any) return;

            _movers.Clear();
            _velocities.Clear();
            for (int i = 0; i < groups.Count; i++)
            {
                PieceGroup g = groups[i];
                if (g == null || g.Body == null || g.Owner == null) continue;
                _movers.Add(g);
                _velocities.Add(g.Body.linearVelocity);
                LastSeenSpeeds.Add(g.Body.linearVelocity.magnitude);
            }

            if (kind == BreakKind.Shatter && distance <= VisorHits.HeavyRange)
            {
                VisorHits.PickTowardCamera(_velocities, breakPoint, camPos, SpreadHalfAngle, VisorHits.MaxSent, _picked);
                float around = Random.value * Mathf.PI * 2f;
                for (int k = 0; k < _picked.Count; k++)
                {
                    PieceGroup g = _movers[_picked[k]];
                    Vector3 v = _velocities[_picked[k]];
                    around += Mathf.PI * 2f / 3f + Random.value * 0.6f; // spread round the view, not stacked
                    Vector2 spot = VisorHits.EdgePoint(around, VisorHits.EdgeAimFraction + Random.value * 0.12f);
                    Vector3 aim = VisorHits.NearPlanePoint(viewCamera, spot);
                    // fast enough to land inside the window: a piece that dawdles would be a piece that never arrives
                    float speed = Mathf.Max(v.magnitude, Vector3.Distance(g.transform.position, aim) / (VisorHits.Window * 0.8f));
                    Vector3 turned = VisorHits.Redirect(v.normalized * speed, g.transform.position, aim, SpreadHalfAngle);
                    g.Body.linearVelocity = turned;
                    _velocities[_picked[k]] = turned;
                    LastRedirects.Add(new Redirect { group = g, degrees = Vector3.Angle(v, turned), screen = spot });
                }
            }

            Transform view = viewCamera.transform;
            float halfH = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float reach = viewCamera.nearClipPlane * halfH * ((float)Screen.width / Screen.height) * 1.02f; // the view's corner on the near plane
            for (int i = 0; i < _movers.Count; i++)
            {
                PieceGroup g = _movers[i];
                if (!VisorHits.PathCrossesCamera(g.transform.position, _velocities[i], camPos, view.forward, viewCamera.nearClipPlane, VisorHits.Window,
                        reach, out float t, out Vector3 hit)) continue;
                Vector2 screen = VisorHits.ScreenPoint(viewCamera, hit);
                if (screen.x < 0f || screen.y < 0f || screen.x > Screen.width || screen.y > Screen.height) continue;
                if (_pending.FindIndex(p => p.group == g) >= 0) continue;
                _pending.Add(new Pending { group = g, due = Time.time + t, screen = screen, rule = rule });
            }
        }

        /// <summary>Put something on the visor: one item, and its tick or splat.</summary>
        public void Hit(VisorItemKind kind, Vector2 screenPoint)
        {
            if (!FeelSettings.VisorEffectsEnabled) return;
            Spawn(kind, screenPoint);
            LastHitScreen = screenPoint;
            PlaySound(VisorHits.Splats(kind) ? splat : tick);
        }

        /// <summary>What a break of a material leaves: its main thing with the tick, and the second thing beside it, silently.</summary>
        public void Strike(VisorRule rule, Vector2 screenPoint)
        {
            if (!rule.any || !FeelSettings.VisorEffectsEnabled) return;
            Hit(rule.kind, screenPoint);
            if (!rule.hasSecond) return;
            Vector2 beside = screenPoint + new Vector2(Random.Range(-0.02f, 0.02f), Random.Range(-0.02f, 0.02f)) * Screen.height;
            Spawn(rule.second, beside);
        }

        /// <summary>The extinguisher spraying a surface 'distance' metres away dusts the visor if it is within a metre.</summary>
        public void Powder(float distance)
        {
            if (distance > 1f || !FeelSettings.VisorEffectsEnabled || Time.time - _lastPowder < PowderGap) return;
            _lastPowder = Time.time;
            Spawn(VisorItemKind.Powder, VisorHits.EdgePoint(Random.value * Mathf.PI * 2f, 0.2f + Random.value * 0.2f));
        }

        /// <summary>
        /// A thrown candy at 'p' moving at 'v': if it reaches the visor within the next 'dt' seconds at
        /// <see cref="VisorHits.MinCandySpeed"/> or faster, it taps the visor (a Candy item for a quarter of a second) and
        /// this returns true, so the caller bounces it back. A lob, or a candy passing the face, returns false.
        /// </summary>
        public bool HitByCandy(Vector3 p, Vector3 v, float dt)
        {
            if (!FeelSettings.VisorEffectsEnabled || viewCamera == null) return false;
            Transform view = viewCamera.transform;
            if (-Vector3.Dot(v, view.forward) < VisorHits.MinCandySpeed) return false;
            if (!VisorHits.PathCrossesCamera(p, v, view.position, view.forward, viewCamera.nearClipPlane, dt, VisorHits.FaceRadius, out float _, out Vector3 hit))
                return false;
            Hit(VisorItemKind.Candy, OnVisor(hit));
            return true;
        }

        /// <summary>
        /// A tuft of cotton or a feather at 'position' drifted into the visor: it clings for 1.5–3 s, then slides outward
        /// and is gone a second later. Returns false (the tuft stays in the air) when visor effects are off.
        /// </summary>
        public bool TouchedByStuffing(Vector3 position)
        {
            if (!FeelSettings.VisorEffectsEnabled || viewCamera == null) return false;
            int slot = Spawn(VisorItemKind.Stuffing, OnVisor(position));
            _items[slot].life = Random.Range(VisorHits.StuffingClingMin, VisorHits.StuffingClingMax) + VisorHits.StuffingDrift;
            return true;
        }

        /// <summary>Where something at 'world' near the face meets the visor: its offset from the view axis, seen on the visor's plane.</summary>
        Vector2 OnVisor(Vector3 world)
        {
            Transform view = viewCamera.transform;
            Vector3 off = world - view.position;
            Vector3 lateral = off - view.forward * Vector3.Dot(off, view.forward);
            if (lateral.magnitude > VisorHits.FaceRadius) lateral = lateral.normalized * VisorHits.FaceRadius;
            Vector2 screen = VisorHits.ScreenPoint(viewCamera, view.position + view.forward * QuadDepth + lateral);
            return new Vector2(Mathf.Clamp(screen.x, 0f, Screen.width), Mathf.Clamp(screen.y, 0f, Screen.height));
        }

        public int CountOf(VisorItemKind kind)
        {
            int n = 0;
            for (int i = 0; i < MaxItems; i++) if (_items[i].active && _items[i].kind == kind) n++;
            return n;
        }

        internal List<int> Serials()
        {
            var list = new List<int>(MaxItems);
            for (int i = 0; i < MaxItems; i++) if (_items[i].active) list.Add(_items[i].serial);
            return list;
        }

        internal bool AnyInCentre()
        {
            for (int i = 0; i < MaxItems; i++) if (_items[i].active && VisorHits.InCentre(_items[i].pos)) return true;
            return false;
        }

        void PlaySound(SoundSet set)
        {
            float now = Time.unscaledTime;
            if (set == null || !set.HasClips || viewCamera == null || now - _lastTick < MinTickGap) return;
            _lastTick = now;
            ImpactAudio.Play(set, viewCamera.transform.position + viewCamera.transform.forward * 0.1f, 0.5f);
        }

        int Spawn(VisorItemKind kind, Vector2 screen)
        {
            int slot = -1, oldest = 0;
            for (int i = 0; i < MaxItems; i++)
            {
                if (!_items[i].active) { slot = i; break; }
                if (_items[i].serial < _items[oldest].serial) oldest = i;
            }
            if (slot < 0) { slot = oldest; EvictedCount++; } // the oldest one gives way
            float h = Screen.height;
            var item = new Item { active = true, kind = kind, serial = ++_serial, pos = screen, life = VisorHits.Lifetime(kind), width = 1f };
            item.rot = Random.value * 360f;
            switch (kind)
            {
                case VisorItemKind.GlassShard: item.size = 0.05f * h; item.vel = new Vector2(0f, -0.10f * h); break;
                case VisorItemKind.Scratch: item.size = 0.09f * h; break;
                case VisorItemKind.Chip: item.size = 0.04f * h; item.vel = new Vector2(Random.Range(-0.2f, 0.2f) * h, 0.4f * h); item.acc = new Vector2(0f, -3f * h); break;
                case VisorItemKind.DustSmudge: item.size = 0.14f * h; break;
                case VisorItemKind.Splinter: item.size = 0.07f * h; item.width = 0.25f; item.vel = new Vector2(0f, -0.06f * h); break;
                case VisorItemKind.Juice: item.size = 0.11f * h; item.vel = new Vector2(0f, -0.06f * h); break;
                case VisorItemKind.Seed: item.size = 0.03f * h; item.width = 0.6f; item.vel = new Vector2(0f, -0.04f * h); break;
                case VisorItemKind.Powder: item.size = 0.22f * h; break;
                case VisorItemKind.WaterDrop: item.size = 0.06f * h; item.vel = new Vector2(Random.Range(-0.01f, 0.01f) * h, -0.07f * h); break;
                case VisorItemKind.Candy: item.size = 0.05f * h; item.vel = new Vector2(Random.Range(-0.3f, 0.3f) * h, 0.2f * h); item.acc = new Vector2(0f, -3f * h); break;
                case VisorItemKind.Stuffing: item.size = 0.12f * h; item.width = 0.8f; break;
                default: item.size = 0.08f * h; break; // Spark
            }
            item.spin = kind == VisorItemKind.Chip ? Random.Range(-360f, 360f) : 0f;
            _items[slot] = item;
            ApplyShape(slot, VisorHits.ShapeOf(kind));
            if (_quads[slot] != null) _quads[slot].gameObject.SetActive(true);
            ActiveCount = CountActive();
            ApplyQuad(slot, 0f);
            return slot;
        }

        int CountActive()
        {
            int n = 0;
            for (int i = 0; i < MaxItems; i++) if (_items[i].active) n++;
            return n;
        }

        void ClearAll()
        {
            for (int i = 0; i < MaxItems; i++)
            {
                _items[i].active = false;
                if (_quads[i] != null) _quads[i].gameObject.SetActive(false);
            }
            _pending.Clear();
            ActiveCount = 0;
        }

        void Update()
        {
            if (!FeelSettings.VisorEffectsEnabled)
            {
                if (ActiveCount > 0 || _pending.Count > 0) ClearAll();
                return;
            }
            float dt = Time.deltaTime;
            bool bend = refractionMaterial != null && refractionMaterial.shader != null && refractionMaterial.shader.isSupported && LevelBudgets.VisorRefraction;
            if (bend != Refracting) RefreshMaterials(); // the graphics level changed
            ArrivePieces();
            Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float clearSpeed = Screen.height * VisorHits.CentreRadiusFraction / CentreClearSeconds;
            for (int i = 0; i < MaxItems; i++)
            {
                if (!_items[i].active) continue;
                ref Item it = ref _items[i];
                it.age += dt;
                if (it.age >= it.life)
                {
                    it.active = false;
                    if (_quads[i] != null) _quads[i].gameObject.SetActive(false);
                    continue;
                }
                if (it.kind == VisorItemKind.Stuffing && it.life - it.age <= VisorHits.StuffingDrift && it.vel == Vector2.zero)
                {
                    Vector2 away = it.pos - centre; // its cling gave way: it slides off toward the nearest edge
                    it.vel = (away.magnitude < 1f ? Vector2.down : away.normalized) * 0.35f * Screen.height;
                }
                it.vel += it.acc * dt;
                it.pos += it.vel * dt;
                it.rot += it.spin * dt;
                if (VisorHits.InCentre(it.pos)) // the crosshair stays clear: slide out of the way
                {
                    Vector2 out0 = it.pos - centre;
                    Vector2 dir = out0.magnitude < 1f ? Vector2.down : out0.normalized;
                    it.pos += dir * clearSpeed * dt;
                }
                ApplyQuad(i, dt);
            }
            ActiveCount = CountActive();
        }

        void ArrivePieces()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Pending p = _pending[i];
                if (p.due > Time.time) continue;
                _pending.RemoveAt(i);
                Strike(p.rule, p.screen);
                if (p.group != null && p.group.Owner != null && DebrisManager.Instance != null)
                    DebrisManager.Instance.RetireNow(p.group); // it stopped at the visor
            }
        }

        static readonly Color[] s_colors =
        {
            new Color(0.80f, 0.92f, 1.00f, 0.80f), // GlassShard
            new Color(1.00f, 1.00f, 1.00f, 0.55f), // Scratch
            new Color(0.78f, 0.72f, 0.66f, 0.95f), // Chip
            new Color(0.72f, 0.70f, 0.66f, 0.50f), // DustSmudge
            new Color(0.62f, 0.45f, 0.28f, 0.95f), // Splinter
            new Color(0.90f, 0.28f, 0.22f, 0.70f), // Juice
            new Color(0.95f, 0.90f, 0.70f, 0.95f), // Seed
            new Color(0.96f, 0.96f, 0.96f, 0.60f), // Powder
            new Color(0.85f, 0.93f, 1.00f, 0.50f), // WaterDrop
            new Color(1.00f, 0.85f, 0.50f, 1.00f), // Spark
            new Color(1.00f, 0.45f, 0.75f, 0.95f), // Candy
            new Color(0.97f, 0.97f, 0.94f, 0.85f), // Stuffing
        };

        void ApplyQuad(int i, float dt)
        {
            Transform quad = _quads[i];
            if (quad == null || viewCamera == null) return;
            Item it = _items[i];
            float halfH = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = (float)Screen.width / Screen.height;
            float nx = it.pos.x / Screen.width * 2f - 1f, ny = it.pos.y / Screen.height * 2f - 1f;
            float scale = it.size / Screen.height * 2f * halfH * QuadDepth;
            quad.localPosition = new Vector3(nx * halfH * aspect * QuadDepth, ny * halfH * QuadDepth, QuadDepth);
            quad.localRotation = Quaternion.Euler(0f, 0f, it.rot);
            quad.localScale = new Vector3(scale * it.width, scale, 1f);
            float fadeIn = Mathf.Clamp01(it.age / 0.03f);
            float fadeOut = Mathf.Clamp01((it.life - it.age) / Mathf.Min(0.4f, it.life * 0.4f));
            Color c = s_colors[(int)it.kind];
            c.a *= fadeIn * fadeOut;
            if (_materials[i] != null) _materials[i].SetColor(Refracting ? "_Tint" : "_BaseColor", c);
        }
    }
}
