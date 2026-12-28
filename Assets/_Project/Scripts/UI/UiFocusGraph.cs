using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    public enum UiDir { Up, Down, Left, Right }

    /// <summary>
    /// Which button is next to which, for keyboard and controller navigation. Plain C# (no scene needed) so the
    /// navigation can be tested on its own. Rects are in screen space with y pointing up, as Unity's UI does.
    /// </summary>
    public sealed class UiFocusGraph
    {
        const float PerpendicularWeight = 2f; // a button straight along the arrow beats one nearer but off to the side

        readonly List<Rect> _rects = new List<Rect>();
        readonly List<bool> _enabled = new List<bool>();
        readonly List<int> _queue = new List<int>();
        readonly List<bool> _seen = new List<bool>();

        public int Count => _rects.Count;

        /// <summary>Adds a node and returns its id (ids are 0, 1, 2 in the order added).</summary>
        public int Add(Rect rect, bool enabled = true)
        {
            _rects.Add(rect);
            _enabled.Add(enabled);
            return _rects.Count - 1;
        }

        public void SetRect(int id, Rect rect)
        {
            if (id >= 0 && id < _rects.Count) _rects[id] = rect;
        }

        public void SetEnabled(int id, bool enabled)
        {
            if (id >= 0 && id < _enabled.Count) _enabled[id] = enabled;
        }

        public bool IsEnabled(int id) => id >= 0 && id < _enabled.Count && _enabled[id];

        public void Clear()
        {
            _rects.Clear();
            _enabled.Clear();
        }

        /// <summary>The top-left enabled node (highest first, then leftmost), or -1 if there is none.</summary>
        public int First()
        {
            int best = -1;
            for (int i = 0; i < _rects.Count; i++)
            {
                if (!_enabled[i]) continue;
                if (best < 0) { best = i; continue; }
                Vector2 a = _rects[i].center, b = _rects[best].center;
                if (a.y > b.y + 0.01f || (Mathf.Abs(a.y - b.y) <= 0.01f && a.x < b.x)) best = i;
            }
            return best;
        }

        /// <summary>
        /// The enabled node nearest in the arrow's direction: its centre must lie in that direction's half-plane from
        /// 'from'; among those the smallest (distance along the arrow + twice the sideways offset) wins, and exact ties
        /// go to the smaller sideways offset. Returns -1 at an edge. From -1 it returns <see cref="First"/>.
        /// </summary>
        public int Move(int from, UiDir dir)
        {
            if (from < 0 || from >= _rects.Count) return First();
            Vector2 origin = _rects[from].center;
            int best = -1;
            float bestCost = float.MaxValue, bestSide = float.MaxValue;
            for (int i = 0; i < _rects.Count; i++)
            {
                if (i == from || !_enabled[i]) continue;
                Vector2 d = _rects[i].center - origin;
                float along, side;
                switch (dir)
                {
                    case UiDir.Up: along = d.y; side = Mathf.Abs(d.x); break;
                    case UiDir.Down: along = -d.y; side = Mathf.Abs(d.x); break;
                    case UiDir.Left: along = -d.x; side = Mathf.Abs(d.y); break;
                    default: along = d.x; side = Mathf.Abs(d.y); break;
                }
                if (along <= 0.01f) continue;
                float cost = along + PerpendicularWeight * side;
                if (cost < bestCost - 1e-4f || (Mathf.Abs(cost - bestCost) <= 1e-4f && side < bestSide))
                {
                    best = i; bestCost = cost; bestSide = side;
                }
            }
            return best;
        }

        /// <summary>True if every enabled node can be reached from <see cref="First"/> by arrow moves. 'unreachable' is the first one that cannot (or -1).</summary>
        public bool AllReachable(out int unreachable)
        {
            unreachable = -1;
            int start = First();
            if (start < 0) return true;
            while (_seen.Count < _rects.Count) _seen.Add(false);
            for (int i = 0; i < _rects.Count; i++) _seen[i] = false;
            _queue.Clear();
            _queue.Add(start);
            _seen[start] = true;
            for (int head = 0; head < _queue.Count; head++)
            {
                for (int d = 0; d < 4; d++)
                {
                    int next = Move(_queue[head], (UiDir)d);
                    if (next >= 0 && !_seen[next]) { _seen[next] = true; _queue.Add(next); }
                }
            }
            for (int i = 0; i < _rects.Count; i++)
                if (_enabled[i] && !_seen[i]) { unreachable = i; return false; }
            return true;
        }
    }
}
