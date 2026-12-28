using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One piece of a pre-fractured object (added by the breakable builder). On the glue path it has no body of its
    /// own: it rides on its group's Rigidbody (a <see cref="PieceGroup"/>, or the Breakable's own body), so its
    /// collider is part of that body's compound collider. The DebrisManager decides how long it lives.
    /// </summary>
    [DisallowMultipleComponent]
    public class Fragment : MonoBehaviour
    {
        [SerializeField, HideInInspector] float volumeFraction = 0.05f;
        [SerializeField, HideInInspector] int pieceIndex = -1;
        [Tooltip("The piece's own mass properties, in its local frame, at its material's density.")]
        [SerializeField] MassProperties localMass;

        /// <summary>Index of this piece in its set's BreakGraph (-1 = not in a graph).</summary>
        public int PieceIndex
        {
            get => pieceIndex;
            internal set => pieceIndex = value;
        }

        /// <summary>Mass properties in the piece's own frame (centre of mass and principal axes in local space).</summary>
        public MassProperties LocalMass
        {
            get => localMass;
            internal set => localMass = value;
        }

        /// <summary>This piece's share of the whole object's volume, and therefore of its mass.</summary>
        public float VolumeFraction
        {
            get => volumeFraction;
            internal set => volumeFraction = Mathf.Clamp01(value);
        }

        /// <summary>The body this piece moves with: its group's, or (still part of the whole) its object's.</summary>
        public Rigidbody Body
        {
            get
            {
                if (Group != null) return Group.Body;
                return PieceCollider != null ? PieceCollider.attachedRigidbody : null;
            }
        }
        public Collider PieceCollider { get; private set; }

        /// <summary>The pooled group body it rides on, if any.</summary>
        public PieceGroup Group { get; internal set; }
        public FragmentSet Set { get; internal set; }
        public BreakableMaterialProfile Profile => Set != null ? Set.Profile : null;

        /// <summary>Its group has settled and had its physics frozen.</summary>
        public bool IsFrozen => Group != null && Group.IsFrozen;

        bool _initialized;
        MeshFilter _filter;
        Vector3 _localPosition;
        Quaternion _localRotation;
        Vector3 _localScale;
        int _authoredLayer;

        internal Vector3 AuthoredScale => _localScale;
        internal Vector3 AuthoredPosition { get { Init(); return _localPosition; } }
        internal Quaternion AuthoredRotation { get { Init(); return _localRotation; } }

        // A machine's part moves while the whole still stands, so it comes off from where it is by then.
        Vector3 _movedPosition;
        Quaternion _movedRotation;
        bool _moved;

        /// <summary>Where it sits in the item's frame: as modelled, or where its machine has moved it to.</summary>
        internal Vector3 CurrentPosition => _moved ? _movedPosition : AuthoredPosition;
        internal Quaternion CurrentRotation => _moved ? _movedRotation : AuthoredRotation;

        /// <summary>Its machine has moved it to here (the item's frame), while it rides on the item's own body.</summary>
        internal void MoveTo(Vector3 position, Quaternion rotation)
        {
            _moved = true;
            _movedPosition = position;
            _movedRotation = rotation;
            transform.localPosition = position;
            transform.localRotation = rotation;
        }

        /// <summary>A blade has cut it: it no longer has the shape it was modelled with.</summary>
        internal bool IsCut => _cut;

        void Awake() => Init();

        /// <summary>Caches components and the authored pose. Safe to call more than once.</summary>
        internal void Init()
        {
            if (_initialized) return;
            _initialized = true;
            PieceCollider = GetComponent<Collider>();
            _filter = GetComponent<MeshFilter>();
            _localPosition = transform.localPosition;
            _localRotation = transform.localRotation;
            _localScale = transform.localScale;
            _authoredLayer = gameObject.layer;
        }

        /// <summary>Give its group physics back (when something hits it, or what it rests on disappears).</summary>
        public void Thaw()
        {
            if (Group != null) Group.Thaw();
        }

        internal void RestoreAuthoredPose()
        {
            _moved = false;
            transform.localPosition = _localPosition;
            transform.localRotation = _localRotation;
            transform.localScale = _localScale;
        }

        internal void ResetForPool()
        {
            Group = null;
            RestoreBuiltShape();
            if (PieceCollider != null) PieceCollider.enabled = true;
            gameObject.layer = _authoredLayer;
            RestoreAuthoredPose();
        }
    
        // ---------------- Blade cuts (spec §6.3) ----------------
        // A cut piece wears pooled meshes; its built ones come back when its set goes back to the pool.

        Mesh _builtMesh, _builtColliderMesh;
        MassProperties _builtMass;
        float _builtVolumeFraction;
        bool _cut;

        /// <summary>The mesh it's drawn with (null if it has none).</summary>
        internal Mesh RenderMesh
        {
            get
            {
                Init();
                return _filter != null ? _filter.sharedMesh : null;
            }
        }

        /// <summary>The mesh its collider uses (null if its collider isn't a mesh).</summary>
        internal Mesh ColliderMesh
        {
            get
            {
                Init();
                var mesh = PieceCollider as MeshCollider;
                return mesh != null ? mesh.sharedMesh : null;
            }
        }

        /// <summary>A new piece made by a cut: piece <paramref name="index"/>, posed and layered like <paramref name="source"/>.</summary>
        internal void InitAsCut(Fragment source, int index)
        {
            source.Init();
            _initialized = true;
            PieceCollider = GetComponent<Collider>();
            _filter = GetComponent<MeshFilter>();
            _localPosition = source._localPosition;
            _localRotation = source._localRotation;
            _localScale = source._localScale;
            _moved = source._moved;
            _movedPosition = source._movedPosition;
            _movedRotation = source._movedRotation;
            _authoredLayer = source._authoredLayer;
            gameObject.layer = source.gameObject.layer;
            pieceIndex = index;
            Set = source.Set;
            Group = null;
        }

        /// <summary>Gives the piece the shape of a cut half: its meshes (pooled), mass properties and volume share.</summary>
        internal void SetCutShape(Mesh render, Mesh collider, MassProperties local, float share)
        {
            Init();
            var meshCollider = PieceCollider as MeshCollider;
            if (!_cut)
            {
                _builtMesh = _filter != null ? _filter.sharedMesh : null;
                _builtColliderMesh = meshCollider != null ? meshCollider.sharedMesh : null;
                _builtMass = localMass;
                _builtVolumeFraction = volumeFraction;
                _cut = true;
            }
            else
            {
                ReturnCutMeshes(meshCollider);
            }
            if (_filter != null) _filter.sharedMesh = render;
            if (meshCollider != null) meshCollider.sharedMesh = collider;
            localMass = local;
            VolumeFraction = share;
        }

        /// <summary>Back to the shape it was built with (no-op for a piece no cut has touched).</summary>
        internal void RestoreBuiltShape()
        {
            if (!_cut) return;
            var meshCollider = PieceCollider as MeshCollider;
            ReturnCutMeshes(meshCollider);
            if (_filter != null) _filter.sharedMesh = _builtMesh;
            if (meshCollider != null) meshCollider.sharedMesh = _builtColliderMesh;
            localMass = _builtMass;
            volumeFraction = _builtVolumeFraction;
            _cut = false;
        }

        void ReturnCutMeshes(MeshCollider meshCollider)
        {
            Mesh render = _filter != null ? _filter.sharedMesh : null;
            Mesh collider = meshCollider != null ? meshCollider.sharedMesh : null;
            if (render != null && render != _builtMesh) MeshPool.Return(render);
            if (collider != null && collider != render && collider != _builtColliderMesh) MeshPool.Return(collider);
        }
}
}
