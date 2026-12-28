using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The scene's stuffing (spec §6.4): owns a <see cref="StuffingSim"/>, steps it every FixedUpdate, feeds the open slits'
    /// streams into it, puts a tuft that drifts into the camera on the visor, and draws every tuft of a kind with one
    /// instanced call a frame. Made on first use, like the cloth world; one per scene.
    /// </summary>
    [AddComponentMenu("Rage Room/Stuffing Pool")]
    [DisallowMultipleComponent]
    public class StuffingPool : MonoBehaviour
    {
        [Tooltip("The floor's height (m): tufts settle here.")]
        public float floorY;

        [Tooltip("One emit of this many tufts or more plays a puff.")]
        [Min(1)] public int puffAt = 10;

        [Header("Looks (FxContent makes these)")]
        public Mesh tuftMesh;
        public Mesh featherMesh;
        public Mesh grainMesh;
        public Material tuftMaterial;
        public Material featherMaterial;
        public Material grainMaterial;

        /// <summary>The most instances one draw call takes.</summary>
        public const int MaxPerCall = 1023;

        static StuffingPool s_instance;

        /// <summary>The scene's stuffing pool, made on first use while playing.</summary>
        public static StuffingPool Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Stuffing Pool]").AddComponent<StuffingPool>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>The scene's stuffing pool if there is one; never creates it.</summary>
        public static StuffingPool Existing => s_instance;

        public StuffingSim Sim { get; private set; }

        /// <summary>Instanced draw calls made last frame (one per kind that has tufts out).</summary>
        public int LastDrawCalls { get; private set; }

        struct Flow { public StuffingKind kind; public Vector3 at, velocity; public float rate, carry; }
        readonly Dictionary<object, Flow> _streams = new Dictionary<object, Flow>();
        readonly List<object> _streamKeys = new List<object>();
        Matrix4x4[] _matrices = new Matrix4x4[0];

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Debug.LogWarning("More than one StuffingPool in the scene; removing the extra one.", this);
                Destroy(this);
                return;
            }
            s_instance = this;
            Sim = new StuffingSim(LevelBudgets.Stuffing);
            _matrices = new Matrix4x4[Mathf.Min(MaxPerCall, Sim.Capacity)];
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        /// <summary>Puts 'count' tufts out at once (a burst seam, a cut pillow); ten or more make a puff.</summary>
        public int Emit(StuffingKind kind, Vector3 at, Vector3 velocity, int count, float spread)
        {
            int n = Sim.Emit(kind, at, velocity, count, spread);
            if (n >= puffAt) SoftSounds.Puff(at, Mathf.Clamp01(n / 40f));
            return n;
        }

        /// <summary>
        /// A steady flow from 'source' (an open slit): 'tuftsPerSecond' (see <see cref="StuffingSim.EmitRate"/>) from 'at'
        /// with 'velocity', emitted step by step from the next FixedUpdate. Call again to move it or change the rate; 0 stops it.
        /// </summary>
        public void Stream(object source, StuffingKind kind, Vector3 at, Vector3 velocity, float tuftsPerSecond)
        {
            if (source == null) return;
            if (tuftsPerSecond <= 0f || kind == StuffingKind.None)
            {
                _streams.Remove(source);
                return;
            }
            _streams.TryGetValue(source, out Flow s);
            s.kind = kind;
            s.at = at;
            s.velocity = velocity;
            s.rate = tuftsPerSecond;
            _streams[source] = s;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (_streams.Count > 0)
            {
                _streamKeys.Clear();
                foreach (KeyValuePair<object, Flow> kv in _streams) _streamKeys.Add(kv.Key);
                for (int k = 0; k < _streamKeys.Count; k++)
                {
                    Flow s = _streams[_streamKeys[k]];
                    s.carry += s.rate * dt;
                    int whole = (int)s.carry;
                    if (whole > 0)
                    {
                        s.carry -= whole;
                        Sim.Emit(s.kind, s.at, s.velocity, whole, 0.15f);
                    }
                    _streams[_streamKeys[k]] = s;
                }
            }
            Sim.Step(dt, floorY);
            TouchVisor();
        }

        /// <summary>A tuft that drifts within reach of the camera sticks to the visor and leaves the air (§6.14).</summary>
        void TouchVisor()
        {
            Visor visor = Visor.Main;
            if (visor == null || visor.viewCamera == null || Sim.Alive == 0) return;
            Vector3 eye = visor.viewCamera.transform.position;
            float reach = VisorHits.StuffingReach * VisorHits.StuffingReach;
            for (int i = 0; i < Sim.Capacity; i++)
            {
                if (!Sim.IsAlive(i) || Sim.IsSettled(i) || Sim.KindOf(i) == StuffingKind.Sand) continue;
                if ((Sim.Position[i] - eye).sqrMagnitude > reach) continue;
                if (visor.TouchedByStuffing(Sim.Position[i])) Sim.Kill(i);
            }
        }

        void LateUpdate()
        {
            LastDrawCalls = 0;
            if (Sim == null || Sim.Alive == 0) return;
            Draw(StuffingKind.Cotton, tuftMesh, tuftMaterial, 0.035f);
            Draw(StuffingKind.Feathers, featherMesh, featherMaterial, 0.05f);
            Draw(StuffingKind.Sand, grainMesh, grainMaterial, 0.004f);
        }

        void Draw(StuffingKind kind, Mesh mesh, Material material, float size)
        {
            if (mesh == null || material == null) return;
            int n = 0;
            for (int i = 0; i < Sim.Capacity && n < _matrices.Length; i++)
            {
                if (!Sim.IsAlive(i) || Sim.KindOf(i) != kind) continue;
                float spin = Sim.SpinOf(i) * 360f;
                Vector3 v = Sim.Velocity[i];
                // a falling feather rocks; a tuft turns slowly as it drifts
                Quaternion turn = Quaternion.Euler(spin * 0.5f + v.x * 40f, spin, spin * 0.25f + v.z * 40f);
                _matrices[n++] = Matrix4x4.TRS(Sim.Position[i], turn, new Vector3(size, size, size) * (0.7f + 0.6f * Sim.SpinOf(i)));
            }
            if (n == 0) return;
            var rp = new RenderParams(material);
            Graphics.RenderMeshInstanced(rp, mesh, 0, _matrices, n);
            LastDrawCalls++;
        }
    }
}
