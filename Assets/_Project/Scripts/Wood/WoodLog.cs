using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A log to chop up. It owns every piece it can ever fall into (made while the level loads, so breaking one creates
    /// nothing), puts them to use as it breaks, and puts itself back together for Reset room.
    /// </summary>
    [AddComponentMenu("Rage Room/Wood Log")]
    [DefaultExecutionOrder(-150)] // the pieces' colliders must have shapes before their bodies wake
    [DisallowMultipleComponent]
    public sealed class WoodLog : MonoBehaviour
    {
        /// <summary>
        /// Points round a log: 128, and up to 192 on one too thick for that (about 17 mm apart then), so a chip keeps its shape
        /// there. More would not fit a phone: every piece has its own mesh.
        /// </summary>
        public static int AnglesFor(float radius) => 16 * Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * radius / (16f * 0.0165f)), 8, 9);

        [Tooltip("What it is called on the damage bill (Data/Worlds prices).")]
        public string itemId = "wd_big_log";
        public WoodProfile profile;
        [Min(0.02f)] public float radius = 0.17f;
        [Min(0.05f)] public float length = 1.2f;
        [Tooltip("The shape of its bark. Another number is another log.")]
        public int seed = 1;
        [Tooltip("It lies down: its underside is flattened a little so it stays put.")]
        public bool lies = true;
        [Tooltip("0 = an ordinary log. 1 and 2 = old, weathered ones: their colours and patches are the material's Old 1 and Old 2.")]
        [Range(0, WoodVertex.Looks - 1)] public int look;
        [Tooltip("Branch stubs and twigs on it. Only to look at: they go when the wood under them does. Change it before the pieces are made.")]
        [Range(0, WoodTwigs.Most)] public int twigs;
        [Tooltip("How much of a blow's energy goes into cutting: above 1 the chips are deeper. The giant old logs are punky.")]
        [Min(0.1f)] public float soft = 1f;
        [Tooltip("It breaks across when this much of its section is left. 0 = the wood profile's.")]
        [Range(0f, 0.97f)] public float givesAt;
        public float BreakAt => givesAt > 0f ? givesAt : profile.breakAt;
        [Tooltip("The bodies it can fall into, the whole log first (Tools > Rage Room makes them).")]
        public WoodPiece[] pieces = new WoodPiece[0];

        /// <summary>Every log in the scene (Reset room walks it).</summary>
        internal static readonly List<WoodLog> s_all = new List<WoodLog>();

        /// <summary>A log fell in two for the first time since it was whole, and where. The bill counts it.</summary>
        public static event System.Action<WoodLog, Vector3> AnyFellApart;

        public WoodBark Bark { get; private set; }
        internal WoodCutter Cutter { get; private set; }
        internal WoodVertex[] Scratch { get; private set; }
        /// <summary>Null on a log without any.</summary>
        public WoodTwigs Twigs { get; private set; }
        internal ushort[] TwigScratch { get; private set; }
        internal WoodDebris Chips { get; private set; }
        /// <summary>Pieces lying about now.</summary>
        public int PiecesInUse
        {
            get
            {
                int n = 0;
                for (int i = 0; i < pieces.Length; i++) if (pieces[i].InUse) n++;
                return n;
            }
        }

        Vector3 _startPosition;
        Quaternion _startRotation;
        bool _counted;
        int _seed;

        /// <summary>Rings that make the surface's cells about square.</summary>
        public static int RowsFor(float length) => Mathf.Clamp(Mathf.RoundToInt(length / 0.0075f), 12, 160);

        public WoodBark MakeBark() => new WoodBark(radius, length, AnglesFor(radius), RowsFor(length), seed, lies, look);

        /// <summary>
        /// Makes the bodies (the scene builder calls this once; the scene keeps them): the whole log and the spare ones, each
        /// with a collider block for every 10 cm of the whole log.
        /// </summary>
        public void MakePieces()
        {
            pieces = new WoodPiece[Mathf.Max(1, profile.mostPieces)];
            int blocks = WoodPiece.BlocksFor(length);
            for (int i = 0; i < pieces.Length; i++)
            {
                var go = new GameObject(i == 0 ? "Whole" : "Part " + i);
                go.SetActive(i == 0);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>().sharedMaterial = profile.material;
                go.AddComponent<Rigidbody>().mass = profile.density * Mathf.PI * radius * radius * length;
                for (int k = 0; k < blocks; k++) go.AddComponent<MeshCollider>().convex = true;
                var real = go.AddComponent<RealBody>();
                real.material = RealMaterial.Pine;
                real.rolls = true;
                real.rollRadius = radius;
                real.startAsleep = i == 0;
                pieces[i] = go.AddComponent<WoodPiece>();
                if (twigs == 0) continue;
                var sticks = new GameObject("Twigs");
                sticks.transform.SetParent(go.transform, false);
                pieces[i].twigs = sticks.AddComponent<MeshFilter>();
                sticks.AddComponent<MeshRenderer>().sharedMaterial = profile.material;
            }
        }

        void Awake()
        {
            if (profile == null || pieces.Length == 0)
            {
                Debug.LogWarning($"Smash kit: {name} has no wood profile or pieces, so it can't be chopped.", this);
                enabled = false;
                return;
            }
            Bark = MakeBark();
            Cutter = new WoodCutter(Bark.Angles, Bark.Rows);
            Scratch = new WoodVertex[WoodField.VertexCount(Bark.Angles, Bark.Rows)];
            ushort[] triangles = WoodField.Triangles(Bark.Angles, Bark.Rows);
            if (twigs > 0)
            {
                Twigs = new WoodTwigs(Bark, twigs, seed, lies);
                TwigScratch = new ushort[Twigs.Indices.Length];
            }
            for (int i = 0; i < pieces.Length; i++) pieces[i].Prepare(this, triangles, new Material(profile.material) { name = profile.material.name });
            _startPosition = pieces[0].transform.position;
            _startRotation = pieces[0].transform.rotation;
            pieces[0].Field.Fill();
            pieces[0].Show();
            pieces[0].gameObject.SetActive(true);
            Chips = WoodDebris.For(profile);
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        internal bool HasSpare
        {
            get
            {
                for (int i = 0; i < pieces.Length; i++) if (!pieces[i].InUse) return true;
                return false;
            }
        }

        /// <summary>A body for the other half.</summary>
        internal WoodPiece TakeSpare()
        {
            for (int i = 0; i < pieces.Length; i++) if (!pieces[i].InUse) return pieces[i];
            return null;
        }

        internal int NextSeed() => _seed = (_seed + 1) & 0xffff;

        internal void CameApart(Vector3 at)
        {
            if (_counted) return;
            _counted = true;
            AnyFellApart?.Invoke(this, at);
        }

        /// <summary>Whole again, bark on, back where it stood.</summary>
        public void ResetToStart()
        {
            if (Bark == null) return;
            _counted = false;
            for (int i = 1; i < pieces.Length; i++) if (pieces[i].InUse) pieces[i].Retire();
            WoodPiece first = pieces[0];
            first.gameObject.SetActive(false); // out of the physics while it is rebuilt: it comes back as a new body, here
            first.transform.SetPositionAndRotation(_startPosition, _startRotation);
            first.gameObject.SetActive(true);
            first.ClearCracks();
            first.Field.Fill();
            first.Show();
            first.Body.position = _startPosition;
            first.Body.rotation = _startRotation;
            first.Body.linearVelocity = Vector3.zero;
            first.Body.angularVelocity = Vector3.zero;
            first.Body.Sleep();
        }

        /// <summary>The weight of all of it that is still log (kg).</summary>
        public float Mass
        {
            get
            {
                float kg = 0f;
                for (int i = 0; i < pieces.Length; i++) if (pieces[i].InUse) kg += pieces[i].Mass;
                return kg;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            AnyFellApart = null;
            s_all.Clear();
        }
    }
}
