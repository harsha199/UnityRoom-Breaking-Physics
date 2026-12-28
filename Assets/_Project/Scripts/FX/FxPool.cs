using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Pools particle effects (dust, glints, splinters) and caps how many copies of each run at once.
    /// Effects are played once and return to the pool by themselves when they finish (looping is switched off).
    /// One is created automatically if the scene has none.
    /// </summary>
    [AddComponentMenu("Rage Room/FX Pool")]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class FxPool : MonoBehaviour
    {
        [Tooltip("Most copies of one effect playing at once. Extra requests are skipped: the air is already full of dust.")]
        [Range(1, 32)] public int maxPerEffect = 6;

        static FxPool s_instance;

        /// <summary>The scene's effect pool, created on first use. Null in edit mode or while quitting.</summary>
        public static FxPool Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[FX Pool]").AddComponent<FxPool>(); // Awake registers it
                return s_instance;
            }
        }

        sealed class Pool
        {
            public readonly Stack<PooledFx> free = new Stack<PooledFx>();
            public int created;
        }

        /// <summary>Copies of each effect made while the level loads, so the first smash makes none.</summary>
        public const int Prewarmed = 2;

        readonly Dictionary<ParticleSystem, Pool> _pools = new Dictionary<ParticleSystem, Pool>();
        Transform _parked; // inactive holder: parked effects can't play and cost nothing

        /// <summary>Play an effect prefab at a position (does nothing if prefab is null).</summary>
        public static void Play(ParticleSystem prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return;
            FxPool pool = Instance;
            if (pool != null) pool.PlayInternal(prefab, position, rotation);
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;

            var parked = new GameObject("Parked");
            parked.SetActive(false);
            parked.transform.SetParent(transform, false);
            _parked = parked.transform;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        /// <summary>Make an effect's first copies now (does nothing if prefab is null or it has them).</summary>
        public static void Warm(ParticleSystem prefab)
        {
            if (prefab == null) return;
            FxPool pool = Instance;
            if (pool == null) return;
            Pool p = pool.PoolOf(prefab);
            while (p.created < Mathf.Min(Prewarmed, pool.maxPerEffect))
            {
                p.free.Push(pool.Create(prefab));
                p.created++;
            }
        }

        Pool PoolOf(ParticleSystem prefab)
        {
            if (!_pools.TryGetValue(prefab, out Pool pool))
            {
                pool = new Pool();
                _pools.Add(prefab, pool);
            }
            return pool;
        }

        void PlayInternal(ParticleSystem prefab, Vector3 position, Quaternion rotation)
        {
            Pool pool = PoolOf(prefab);

            PooledFx fx = null;
            while (fx == null && pool.free.Count > 0) fx = pool.free.Pop();
            if (fx == null)
            {
                if (pool.created >= maxPerEffect) return;
                fx = Create(prefab);
                pool.created++;
            }

            fx.transform.SetParent(transform, false);
            fx.transform.SetPositionAndRotation(position, rotation);
            fx.Particles.Play(true);
        }

        PooledFx Create(ParticleSystem prefab)
        {
            // Created under the inactive holder so it can't auto-play in the wrong place.
            ParticleSystem system = Instantiate(prefab, _parked);
            foreach (ParticleSystem part in system.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule partMain = part.main;
                partMain.playOnAwake = false;
                partMain.loop = false; // a looping burst would never finish, so it would never come back to the pool
            }
            ParticleSystem.MainModule main = system.main;
            main.stopAction = ParticleSystemStopAction.Callback; // tells PooledFx when it's finished
            var fx = system.gameObject.AddComponent<PooledFx>();
            fx.Init(this, prefab, system);
            return fx;
        }

        internal void Return(PooledFx fx)
        {
            if (fx == null) return;
            fx.transform.SetParent(_parked, false);
            if (_pools.TryGetValue(fx.Prefab, out Pool pool)) pool.free.Push(fx);
        }
    }
}
