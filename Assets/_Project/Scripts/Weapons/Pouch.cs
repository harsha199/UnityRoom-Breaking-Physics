using UnityEngine;

namespace RageRoom
{
    /// <summary>What you carry of one throwable (spec §6.7): 12 stones, 3 balls or the 1 bowling ball.</summary>
    public sealed class Pouch
    {
        /// <summary>An empty pouch gives you one item back after this long (s).</summary>
        public const float RefillSeconds = 3f;

        float _waited;

        public Pouch(int capacity)
        {
            Capacity = Mathf.Max(1, capacity);
            Count = Capacity;
        }

        public int Capacity { get; }
        public int Count { get; private set; }

        /// <summary>Take one to throw. False if the pouch is empty.</summary>
        public bool TryTake()
        {
            if (Count <= 0) return false;
            Count--;
            return true;
        }

        /// <summary>Put one back (picked up, or taken back by the world). A full pouch takes nothing more.</summary>
        public void Return()
        {
            if (Count < Capacity) Count++;
            _waited = 0f;
        }

        /// <summary>Only an empty pouch refills, one item every 3 s; with something in it you collect the rest yourself.</summary>
        public void Tick(float dt)
        {
            if (Count > 0) { _waited = 0f; return; }
            _waited += dt;
            if (_waited >= RefillSeconds)
            {
                Count = 1;
                _waited = 0f;
            }
        }
    }
}
