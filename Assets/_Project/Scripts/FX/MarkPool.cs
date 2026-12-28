using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Pools the marks hits leave on things (cracks, dents, splinters): a fixed number per prefab, made once, so a hit
    /// instantiates nothing. When all are in use the oldest moves to the new hit. Created automatically when needed.
    /// </summary>
    [AddComponentMenu("Rage Room/Mark Pool")]
    [DisallowMultipleComponent]
    public class MarkPool : MonoBehaviour
    {
        /// <summary>Marks of one kind showing at once across the whole room.</summary>
        internal const int PerPrefab = 48;

        static MarkPool s_instance;

        /// <summary>The scene's mark pool, created on first use. Null in edit mode or while quitting.</summary>
        public static MarkPool Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Mark Pool]").AddComponent<MarkPool>(); // Awake registers it
                return s_instance;
            }
        }

        sealed class Pool
        {
            public readonly GameObject[] marks = new GameObject[PerPrefab];
            public readonly Breakable[] owners = new Breakable[PerPrefab];
            public int next;
        }

        /// <summary>Marks instantiated so far (they are made once per kind).</summary>
        internal int Made { get; private set; }

        GameObject Make(GameObject prefab)
        {
            Made++;
            return Instantiate(prefab, _parked);
        }

        readonly Dictionary<GameObject, Pool> _pools = new Dictionary<GameObject, Pool>();
        Transform _parked; // inactive holder: parked marks aren't drawn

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

        /// <summary>Make this prefab's marks now, so the first hit doesn't.</summary>
        public void Warm(GameObject prefab) => PoolOf(prefab);

        Pool PoolOf(GameObject prefab)
        {
            if (_pools.TryGetValue(prefab, out Pool pool)) return pool;
            pool = new Pool();
            for (int i = 0; i < PerPrefab; i++) pool.marks[i] = Make(prefab);
            _pools.Add(prefab, pool);
            return pool;
        }

        /// <summary>A mark for <paramref name="owner"/> to place: a free one, else the oldest.</summary>
        internal GameObject Take(GameObject prefab, Breakable owner)
        {
            Pool pool = PoolOf(prefab);
            int slot = pool.next;
            for (int k = 0; k < PerPrefab; k++)
            {
                int i = (pool.next + k) % PerPrefab;
                if (pool.owners[i] == null) { slot = i; break; }
            }
            pool.next = (slot + 1) % PerPrefab;

            // A mark goes with its item if that is destroyed (never in play): make it again.
            if (pool.marks[slot] == null) pool.marks[slot] = Make(prefab);
            else if (pool.owners[slot] != null) pool.owners[slot].ForgetMark(pool.marks[slot]);
            pool.owners[slot] = owner;
            return pool.marks[slot];
        }

        /// <summary>Put a mark away (its item was reset, or broke apart).</summary>
        internal void Release(GameObject mark)
        {
            if (mark == null) return;
            foreach (KeyValuePair<GameObject, Pool> entry in _pools)
            {
                Pool pool = entry.Value;
                for (int i = 0; i < PerPrefab; i++)
                {
                    if (pool.marks[i] != mark) continue;
                    pool.owners[i] = null;
                    mark.transform.SetParent(_parked, false);
                    return;
                }
            }
        }
    }
}
