using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Root of a pre-fractured prefab (made by the breakable builder).
    /// The DebrisManager pools these, so smashing never Instantiates or Destroys anything mid-game.
    /// </summary>
    [DisallowMultipleComponent]
    public class FragmentSet : MonoBehaviour
    {
        [SerializeField] Fragment[] fragments = new Fragment[0];

        [Tooltip("Size of the whole object in metres (measured by the builder). Used to spread a hit through the pieces.")]
        [SerializeField] Vector3 size = new Vector3(0.3f, 0.3f, 0.3f);

        [Tooltip("How the pieces are glued together (spec §6.2). Piece i of the graph is the fragment whose PieceIndex is i.")]
        [SerializeField] BreakGraph graph;

        [System.NonSerialized] List<Fragment> _byPiece;

        // Blade cuts (spec §6.3): the halves cuts have added while the set is out, and spares from earlier cuts, kept so
        // a cut after a reset doesn't make new objects.
        [System.NonSerialized] List<Fragment> _cutPieces;
        [System.NonSerialized] List<Fragment> _spareCutPieces;

        public IReadOnlyList<Fragment> Fragments => fragments;
        public int Count => fragments.Length;
        public BreakableMaterialProfile Profile { get; internal set; }

        internal FragmentSet SourcePrefab { get; set; }

        public BreakGraph Graph => graph;
        public Vector3 Size => size;

        // Glue-path book-keeping owned by the DebrisManager.
        /// <summary>The Breakable whose pieces these are, while the set is out of the pool.</summary>
        internal Breakable Owner { get; set; }
        internal bool InUse { get; set; }
        internal int takenOrder;
        internal bool recycling;
        /// <summary>Called when the DebrisManager takes the set back from its owner (pool ran dry, or room cleared).</summary>
        internal System.Action onReclaimed;

        /// <summary>Used by the editor builders.</summary>
        internal void EditorSetup(Fragment[] pieces, Vector3 objectSize)
        {
            fragments = pieces;
            size = objectSize;
        }

        /// <summary>Used by the editor builders: the glue graph (piece i = the fragment whose PieceIndex is i).</summary>
        internal void EditorSetGraph(BreakGraph value)
        {
            graph = value;
            _byPiece = null;
        }

        /// <summary>The fragment that is piece <paramref name="pieceIndex"/> of the graph, or null.</summary>
        public Fragment PieceAt(int pieceIndex)
        {
            if (_byPiece == null)
            {
                int n = GraphPieces;
                _byPiece = new List<Fragment>(n);
                for (int i = 0; i < n; i++) _byPiece.Add(null);
                for (int i = 0; i < fragments.Length; i++)
                {
                    Fragment f = fragments[i];
                    if (f != null && f.PieceIndex >= 0 && f.PieceIndex < n) _byPiece[f.PieceIndex] = f;
                }
            }
            return pieceIndex >= 0 && pieceIndex < _byPiece.Count ? _byPiece[pieceIndex] : null;
        }

        int GraphPieces => graph != null && graph.pieces != null ? graph.pieces.Length : 0;

        static readonly List<Fragment> s_none = new List<Fragment>(0);

        /// <summary>The pieces blade cuts have added (each the other half of a piece that was cut).</summary>
        internal IReadOnlyList<Fragment> CutPieces => _cutPieces != null ? _cutPieces : s_none;

        /// <summary>
        /// A new piece, number <paramref name="pieceIndex"/>, for the other half of <paramref name="source"/>: posed,
        /// layered, drawn and collided like it (its shape comes next, from the caller), inactive under this set.
        /// Reuses a spare from an earlier cut when there is one.
        /// </summary>
        internal Fragment AddCutPiece(Fragment source, int pieceIndex)
        {
            PieceAt(0);
            if (_cutPieces == null) { _cutPieces = new List<Fragment>(16); _spareCutPieces = new List<Fragment>(16); }
            Fragment f;
            if (_spareCutPieces.Count > 0)
            {
                f = _spareCutPieces[_spareCutPieces.Count - 1];
                _spareCutPieces.RemoveAt(_spareCutPieces.Count - 1);
            }
            else
            {
                var go = new GameObject(source.name + " (cut)");
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>();
                go.AddComponent<MeshCollider>().convex = true;
                f = go.AddComponent<Fragment>();
            }
            f.InitAsCut(source, pieceIndex);
            var from = source.GetComponent<MeshRenderer>();
            var to = f.GetComponent<MeshRenderer>();
            if (from != null && to != null) to.sharedMaterials = from.sharedMaterials;
            if (source.PieceCollider != null && f.PieceCollider != null) f.PieceCollider.sharedMaterial = source.PieceCollider.sharedMaterial;
            while (_byPiece.Count <= pieceIndex) _byPiece.Add(null);
            _byPiece[pieceIndex] = f;
            _cutPieces.Add(f);
            return f;
        }

        /// <summary>
        /// A piece's mass properties in the set's (= the intact object's) frame, scaled to <paramref name="mass"/> kg.
        /// Pieces are modelled at real size, so their local frames differ from the set's by position and rotation only.
        /// </summary>
        internal MassProperties PieceMassInSetFrame(Fragment piece, float mass)
        {
            MassProperties local = piece.LocalMass;
            Vector3 position = piece.CurrentPosition;
            Quaternion rotation = piece.CurrentRotation;
            MassProperties m = local;
            if (m.mass <= 0f)
            {
                // No stored shape: a point-ish mass at the piece's collider centre.
                m.mass = 1f;
                m.inertiaTensor = Vector3.one * 1e-6f;
                m.inertiaTensorRotation = Quaternion.identity;
                m.centerOfMass = Vector3.zero;
            }
            m.centerOfMass = position + rotation * local.centerOfMass;
            m.inertiaTensorRotation = rotation * (local.mass > 0f ? local.inertiaTensorRotation : Quaternion.identity);
            return mass > 0f ? m.WithMass(mass) : m;
        }

        /// <summary>
        /// Glue path: puts every piece exactly where it sits in the intact object (which is at
        /// <paramref name="source"/>), active, with no velocity of its own. The caller then hands the pieces to bodies.
        /// </summary>
        internal void ActivateAsPieces(Transform source)
        {
            LinkFragments();
            transform.SetPositionAndRotation(source.position, source.rotation);
            Vector3 wanted = source.lossyScale;
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(
                wanted.x / NonZero(parentScale.x),
                wanted.y / NonZero(parentScale.y),
                wanted.z / NonZero(parentScale.z));
            gameObject.SetActive(true);
            for (int i = 0; i < fragments.Length; i++)
            {
                Fragment f = fragments[i];
                if (f == null) continue;
                if (f.transform.parent != transform) f.transform.SetParent(transform, false);
                f.RestoreAuthoredPose();
                if (f.PieceCollider != null) f.PieceCollider.enabled = true;
                f.gameObject.SetActive(true);
            }
        }

        /// <summary>Glue path: every piece back under this set at its authored pose, the set parked and inactive.</summary>
        internal void ReturnPieces()
        {
            if (_cutPieces != null)
            {
                for (int i = 0; i < _cutPieces.Count; i++)
                {
                    Fragment f = _cutPieces[i];
                    if (f == null) continue;
                    f.Group = null;
                    f.RestoreBuiltShape();
                    f.gameObject.SetActive(false);
                    f.transform.SetParent(transform, false);
                    _spareCutPieces.Add(f);
                }
                _cutPieces.Clear();
                if (_byPiece != null && _byPiece.Count > GraphPieces) _byPiece.RemoveRange(GraphPieces, _byPiece.Count - GraphPieces);
            }
            for (int i = 0; i < fragments.Length; i++)
            {
                Fragment f = fragments[i];
                if (f == null) continue;
                f.Group = null;
                if (f.transform.parent != transform) f.transform.SetParent(transform, false);
                f.ResetForPool();
                f.gameObject.SetActive(true);
            }
            gameObject.SetActive(false);
            Owner = null;
            InUse = false;
            recycling = false;
            Profile = null;
        }

        void Awake() => LinkFragments();

        void LinkFragments()
        {
            for (int i = 0; i < fragments.Length; i++)
            {
                if (fragments[i] == null) continue;
                fragments[i].Set = this;
                fragments[i].Init();
            }
        }

        static float NonZero(float value) => Mathf.Abs(value) > 1e-6f ? value : 1e-6f;
    }
}
