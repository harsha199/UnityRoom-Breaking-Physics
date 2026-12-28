using UnityEngine;

namespace RageRoom
{
    /// <summary>Added automatically to pooled effects so they return themselves to the FxPool when finished.</summary>
    [AddComponentMenu("")] // hidden from the Add Component menu
    [DisallowMultipleComponent]
    public class PooledFx : MonoBehaviour
    {
        public ParticleSystem Particles { get; private set; }
        internal ParticleSystem Prefab { get; private set; }

        FxPool _pool;

        internal void Init(FxPool pool, ParticleSystem prefab, ParticleSystem particles)
        {
            _pool = pool;
            Prefab = prefab;
            Particles = particles;
        }

        // Called by Unity because the effect's Stop Action is set to Callback.
        void OnParticleSystemStopped()
        {
            if (_pool != null) _pool.Return(this);
        }
    }
}
