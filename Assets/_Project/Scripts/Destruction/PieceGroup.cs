using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A rigid body carrying pieces that are still glued together after a break (spec §6.2: "the others become new
    /// bodies"). The pieces are re-parented under it, so their colliders form one compound collider. Pooled by the
    /// <see cref="DebrisManager"/>: nothing is created or destroyed while you smash.
    /// </summary>
    [AddComponentMenu("")]
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public class PieceGroup : MonoBehaviour
    {
        /// <summary>The object these pieces came from. Null while pooled.</summary>
        public Breakable Owner { get; private set; }

        /// <summary>The owner's solver group id when it was spawned (ids are reassigned at every break).</summary>
        public int GroupId { get; internal set; }

        public Rigidbody Body { get; private set; }

        /// <summary>Set on the few pooled bodies kept for parts that roll or flutter by themselves; null on every other.</summary>
        internal RealBody Part { get; private set; }

        public bool IsFrozen { get; private set; }

        /// <summary>The pieces riding on this body.</summary>
        public IReadOnlyList<Fragment> Pieces => _pieces;

        internal enum State { Pooled, Live, Shrinking }

        // Book-keeping owned by the DebrisManager.
        internal State state = State.Pooled;
        internal int liveIndex = -1;
        internal int stamp;
        internal bool isFresh;
        internal float activatedAt;
        internal float sleepingSince = -1f;
        internal float shrinkStartedAt;
        internal float shrinkDuration;
        internal int layer;

        /// <summary>One of the biggest pieces of its break, not down yet: its first landing is always heard (<see cref="BigPieces"/>).</summary>
        internal bool landingPromised;
        internal int landingBreak; // which break it is from

        readonly List<Fragment> _pieces = new List<Fragment>(16);
        float _lastClinkTime = -10f;

        internal BreakableMaterialProfile Profile => Owner != null ? Owner.profile : null;

        void Awake() => Init();

        internal void Init()
        {
            if (Body == null) Body = GetComponent<Rigidbody>();
        }

        /// <summary>Made for parts that move by themselves: it feels the air and rolling resistance. Once, while the pool is filled.</summary>
        internal void MakePart()
        {
            Part = gameObject.AddComponent<RealBody>();
            Part.rolls = true; // so that it gets its rolling contact now, and never on a hit
            Part.comesAndGoes = true;
            gameObject.SetActive(true);
            gameObject.SetActive(false);
        }

        /// <summary>Take on a group: its owner, id and mass properties (item frame), as a body of the given class.</summary>
        internal void Assign(Breakable owner, int groupId, MassProperties props, BodyClass cls)
        {
            Init();
            Owner = owner;
            GroupId = groupId;
            transform.localScale = Vector3.one;
            IsFrozen = false;
            landingPromised = false;
            sleepingSince = -1f;
            gameObject.SetActive(true); // first: Unity forgets a body's limits when it is switched on
            Body.isKinematic = false;
            Body.linearDamping = 0f;
            Body.angularDamping = 0.05f;
            BodyAccuracy.Apply(Body, cls);
            // A shard leaving a bat moves 30+ cm per physics step, more than a wall is thick: speculative continuous
            // detection keeps fast pieces from passing through things. Pieces that start touching slide apart gently.
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.maxDepenetrationVelocity = 1.5f;
            Body.maxLinearVelocity = BodyAccuracy.MaxSpeed;
            props.ApplyTo(Body);
        }

        /// <summary>Put a piece on this body, keeping where it is in the world.</summary>
        internal void AddPiece(Fragment piece)
        {
            piece.transform.SetParent(transform, true);
            piece.Group = this;
            piece.gameObject.layer = gameObject.layer;
            if (piece.PieceCollider != null) piece.PieceCollider.enabled = true;
            piece.gameObject.SetActive(true);
            _pieces.Add(piece);
            _landingSize = 0f;
        }

        /// <summary>Take a piece off this body (it is moving to another one).</summary>
        internal void RemovePiece(Fragment piece)
        {
            _pieces.Remove(piece);
            _landingSize = 0f;
            if (piece != null && piece.Group == this) piece.Group = null;
        }

        internal void SetLayer(int value)
        {
            gameObject.layer = value;
            for (int i = 0; i < _pieces.Count; i++)
                if (_pieces[i] != null) _pieces[i].gameObject.layer = value;
        }

        internal void SetCollidersEnabled(bool value)
        {
            for (int i = 0; i < _pieces.Count; i++)
                if (_pieces[i] != null && _pieces[i].PieceCollider != null) _pieces[i].PieceCollider.enabled = value;
        }

        /// <summary>World bounds of the pieces' colliders (or a small box at the body if it has none).</summary>
        internal Bounds Bounds()
        {
            var bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            for (int i = 0; i < _pieces.Count; i++)
            {
                Collider c = _pieces[i] != null ? _pieces[i].PieceCollider : null;
                if (c == null) continue;
                if (!any) { bounds = c.bounds; any = true; }
                else bounds.Encapsulate(c.bounds);
            }
            if (!any) bounds.size = Vector3.one * 0.05f;
            return bounds;
        }

        /// <summary>Give it physics back (something hit it, or what it rested on disappeared).</summary>
        public void Thaw()
        {
            if (Body == null) return;
            if (IsFrozen)
            {
                Body.isKinematic = false;
                IsFrozen = false;
            }
            sleepingSince = -1f;
            Body.WakeUp();
        }

        internal void Freeze()
        {
            if (IsFrozen || Body == null) return;
            Body.isKinematic = true;
            IsFrozen = true;
        }

        /// <summary>Hand the pieces back to their set (parked, inactive) and go back to the pool.</summary>
        internal void Release()
        {
            for (int i = 0; i < _pieces.Count; i++)
            {
                Fragment piece = _pieces[i];
                if (piece == null) continue;
                piece.Group = null;
                FragmentSet set = piece.Set;
                piece.gameObject.SetActive(false);
                if (set != null) piece.transform.SetParent(set.transform, false);
                piece.RestoreAuthoredPose();
            }
            _pieces.Clear();
            _landingSize = 0f;
            if (landingPromised) BigPieces.Gone(landingBreak);
            landingPromised = false;
            Owner = null;
            GroupId = -1;
            IsFrozen = false;
            state = State.Pooled;
            liveIndex = -1;
            isFresh = false;
            transform.localScale = Vector3.one;
            if (Body != null) Body.isKinematic = false;
            gameObject.SetActive(false);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (state != State.Live) return;
            BreakableMaterialProfile profile = Profile;
            FamilySounds real = Owner != null ? Owner.SoundsOf(MainPiece) : null;
            // One contact, one sound of ours: a landing is heard here, a thing thrown at us as a hit on the item.
            bool lands = !IsBlow(collision) && MaterialSounds.CanLand(profile, real);
            if (Owner != null && !IsFrozen) Owner.OnPartCollision(collision, Body, lands);

            if (IsFrozen)
            {
                // Something that can move bumped into this settled group: back into the simulation, so it gets
                // pushed aside like real debris instead of acting like a rock glued to the floor.
                Rigidbody other = collision.rigidbody;
                if (other != null && !other.isKinematic) Thaw();
            }
            if (!lands || Owner == null) return; // the blow may have been the end of us

            bool touches = collision.contactCount > 0;
            ContactPoint contact = touches ? collision.GetContact(0) : default;
            float speed = touches ? Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)) : 0f;
            bool promised = landingPromised && speed >= BigPieces.FallSpeed && Breakable.Of(collision.collider) != Owner;
            float now = Time.time;
            if (!promised && now - _lastClinkTime < MinLandingGap) return;
            var landing = new MaterialSounds.Landing
            {
                profile = profile, real = real, on = collision.collider,
                point = touches ? contact.point : transform.position,
                // A corner touching first spreads the push over several steps: mass times speed is what it brings down.
                blow = Mathf.Max(collision.impulse.magnitude, promised ? Body.mass * speed : 0f),
                size = LandingSize(), mass = Body.mass, part = transform, promised = promised,
            };
            if (!promised && landing.blow < profile.debrisLoudImpulse * MaterialSounds.Quietest) return;
            _lastClinkTime = now;
            SoundLog.AboutPiece(Owner, MainPiece, collision.collider, landing.point);
            bool heard = MaterialSounds.Land(landing);
            if (!promised) return;
            landingPromised = false;
            BigPieces.Landed(landingBreak, heard, landing.point);
        }

        // Something loose that isn't an item (a ball, a stone) hit us, rather than we came down on something.
        static bool IsBlow(Collision collision)
        {
            Rigidbody other = collision.rigidbody;
            return other != null && !other.isKinematic && Breakable.Of(collision.collider) == null;
        }

        /// <summary>At most 8 landings a second for each group (spec §6.9).</summary>
        const float MinLandingGap = 1f / 8f;

        float _landingSize;

        // The group's size, found once for the pieces it carries now: smaller pieces ring higher.
        float LandingSize()
        {
            if (_landingSize <= 0f)
            {
                Bounds bounds = Bounds(); // over the pieces: no array made on a landing
                _landingSize = Mathf.Max(0.005f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            }
            return _landingSize;
        }

        // The biggest piece on it: what the group sounds like.
        int MainPiece
        {
            get
            {
                if (_landingSize > 0f) return _mainPiece;
                Fragment most = null;
                for (int i = 0; i < _pieces.Count; i++)
                    if (_pieces[i] != null && (most == null || _pieces[i].VolumeFraction > most.VolumeFraction)) most = _pieces[i];
                return _mainPiece = most != null ? most.PieceIndex : -1;
            }
        }

        int _mainPiece;
    }
}
