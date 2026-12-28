using UnityEngine;

namespace RageRoom
{
    /// <summary>Which of a cloth's pinned particles a <see cref="ClothAttachment"/> holds when it names none.</summary>
    public enum ClothAttachEnd
    {
        /// <summary>Every particle the cloth pinned itself.</summary>
        AllPinned,
        /// <summary>Only the first pinned particle: a rope's top end.</summary>
        RopeTop,
        /// <summary>Only the last pinned particle: a rope's bottom end.</summary>
        RopeBottom,
    }

    /// <summary>
    /// Holds particles of a <see cref="SoftCloth"/> to this transform (spec §6.4): curtain rings on a rod, pegs on a line,
    /// the end of a rope on a hanging item. The particles are bound where they are when the cloth is built and follow
    /// this transform every cloth tick, so moving or swinging it carries the cloth.
    /// </summary>
    public class ClothAttachment : MonoBehaviour
    {
        public SoftCloth cloth;
        [Tooltip("Particle indices to hold. Empty: the pinned particles 'end' picks.")]
        public int[] particles = new int[0];
        [Tooltip("With no particles named: all the cloth's pins, or only a rope's top or bottom one.")]
        public ClothAttachEnd end = ClothAttachEnd.AllPinned;

        ClothSim _bound;
        int[] _indices = new int[0];
        Vector3[] _local = new Vector3[0];

        void OnEnable()
        {
            ClothWorld world = ClothWorld.Instance;
            if (world != null) world.Register(this);
        }

        void OnDisable()
        {
            ClothWorld world = ClothWorld.Existing;
            if (world != null) world.Unregister(this);
        }

        /// <summary>Moves the held particles' pin targets to this transform (called by <see cref="ClothWorld"/> each tick).</summary>
        internal void Apply()
        {
            if (cloth == null) return;
            ClothSim sim = cloth.Sim;
            if (sim == null) return;
            if (sim != _bound) Bind(sim);
            Transform t = transform;
            for (int k = 0; k < _indices.Length; k++)
            {
                int i = _indices[k];
                if (sim.IsRemoved(i) || !sim.IsPinned(i)) continue; // cut loose or unpinned since
                sim.SetPinTarget(i, t.TransformPoint(_local[k]));
            }
        }

        // a rope's top or bottom end: its first or last pinned particle (null: all of them)
        int[] EndOf(ClothSim sim)
        {
            if (end == ClothAttachEnd.AllPinned) return null;
            int first = -1, last = -1;
            for (int i = 0; i < sim.ParticleCount; i++)
                if (sim.IsPinned(i)) { if (first < 0) first = i; last = i; }
            if (first < 0) return new int[0];
            return new[] { end == ClothAttachEnd.RopeTop ? first : last };
        }

        void Bind(ClothSim sim)
        {
            _bound = sim;
            int count = 0;
            int[] wanted = particles != null && particles.Length > 0 ? particles : EndOf(sim);
            if (wanted == null) { for (int i = 0; i < sim.ParticleCount; i++) if (sim.IsPinned(i)) count++; }
            else foreach (int i in wanted) if (i >= 0 && i < sim.ParticleCount) count++;
            _indices = new int[count];
            _local = new Vector3[count];
            Transform t = transform;
            int k = 0;
            for (int i = 0; i < sim.ParticleCount && wanted == null; i++)
                if (sim.IsPinned(i)) _indices[k++] = i;
            if (wanted != null)
                foreach (int i in wanted)
                    if (i >= 0 && i < sim.ParticleCount) _indices[k++] = i;
            for (k = 0; k < count; k++)
            {
                int i = _indices[k];
                if (!sim.IsPinned(i)) sim.Pin(i, sim.Position[i]);
                _local[k] = t.InverseTransformPoint(sim.Position[i]);
            }
        }
    }
}
