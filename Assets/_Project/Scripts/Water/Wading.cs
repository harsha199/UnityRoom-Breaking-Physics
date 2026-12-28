using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Walking through the pool: you slow to 60 %, every stride (0.45 m) splashes and ripples the water, and for a few
    /// strides after you step out you leave wet footprints that dry in four seconds. Sits on the player.
    /// </summary>
    public sealed class Wading : MonoBehaviour
    {
        public const float Slowdown = 0.6f;
        public const float Stride = 0.45f;
        public const float DryTime = 4f;
        public const int WetStrides = 6;
        const int MaxPrints = 12;

        public WaterBody water;
        public PlayerController player;
        public SoundSet stepSounds;
        [Tooltip("A dark, glossy, see-through material for the footprints. Optional: without it you leave none.")]
        public Material printMaterial;

        public int Steps { get; private set; }
        public bool InWater { get; private set; }
        public int WetPrints
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _printCount; i++) if (_printBorn[i] >= 0f) n++;
                return n;
            }
        }

        Vector3 _last;
        float _walked;
        int _wetStridesLeft;
        bool _leftFoot;
        readonly Transform[] _prints = new Transform[MaxPrints];
        readonly Material[] _printMaterials = new Material[MaxPrints];
        readonly float[] _printBorn = new float[MaxPrints];
        int _printCount, _nextPrint;
        Color _printColour;

        void Awake()
        {
            if (player == null) player = GetComponent<PlayerController>();
            _last = transform.position;
            if (printMaterial == null) return;
            _printColour = printMaterial.color;
            Mesh quad = PrintMesh();
            for (int i = 0; i < MaxPrints; i++)
            {
                var print = new GameObject("Wet footprint");
                print.AddComponent<MeshFilter>().sharedMesh = quad;
                var renderer = print.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _printMaterials[i] = new Material(printMaterial);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                print.SetActive(false);
                _prints[i] = print.transform;
                _printBorn[i] = -1f;
            }
            _printCount = MaxPrints;
        }

        void Update()
        {
            Vector3 here = transform.position;
            Vector3 step = here - _last;
            step.y = 0f;
            float moved = step.magnitude;
            _last = here;
            if (moved > 1f) moved = 0f; // a teleport (a respawn, the start point), not a stride

            InWater = water != null && water.Contains(here + Vector3.up * 0.02f);
            if (player != null) player.speedMultiplier = InWater ? Slowdown : 1f;
            if (InWater) _wetStridesLeft = WetStrides;

            _walked += moved;
            if (_walked >= Stride)
            {
                _walked -= Stride * Mathf.Floor(_walked / Stride);
                _leftFoot = !_leftFoot;
                if (InWater)
                {
                    Steps++;
                    water.Ripple(here, 0.18f, 0.04f);
                    if (stepSounds != null) ImpactAudio.Play(stepSounds, here + Vector3.up * 0.1f, 0.55f);
                }
                else if (_wetStridesLeft > 0)
                {
                    _wetStridesLeft--;
                    LeavePrint(here, moved > 1e-5f ? step / moved : transform.forward);
                }
            }
            FadePrints();
        }

        void LeavePrint(Vector3 at, Vector3 heading)
        {
            if (_printCount == 0) return;
            int i = _nextPrint;
            _nextPrint = (_nextPrint + 1) % _printCount;
            Vector3 side = Vector3.Cross(Vector3.up, heading) * (_leftFoot ? -0.1f : 0.1f);
            Transform print = _prints[i];
            print.SetPositionAndRotation(new Vector3(at.x, 0.004f, at.z) + side, Quaternion.LookRotation(heading, Vector3.up));
            print.gameObject.SetActive(true);
            _printBorn[i] = Time.time;
        }

        void FadePrints()
        {
            float now = Time.time;
            for (int i = 0; i < _printCount; i++)
            {
                if (_printBorn[i] < 0f) continue;
                float age = (now - _printBorn[i]) / DryTime;
                if (age >= 1f)
                {
                    _printBorn[i] = -1f;
                    _prints[i].gameObject.SetActive(false);
                    continue;
                }
                Color c = _printColour;
                c.a *= 1f - age * age;
                _printMaterials[i].color = c;
            }
        }

        void OnDisable()
        {
            if (player != null) player.speedMultiplier = 1f;
        }

        /// <summary>A flat foot-shaped quad, 26 x 11 cm, lying on the floor (built once).</summary>
        static Mesh PrintMesh()
        {
            var mesh = new Mesh { name = "Wet footprint" };
            mesh.vertices = new[]
            {
                new Vector3(-0.05f, 0f, -0.13f), new Vector3(0.05f, 0f, -0.13f),
                new Vector3(-0.055f, 0f, 0.13f), new Vector3(0.055f, 0f, 0.13f),
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
