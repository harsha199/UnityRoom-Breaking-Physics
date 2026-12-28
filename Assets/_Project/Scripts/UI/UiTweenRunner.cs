using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Plays UI tweens on real (unscaled) time, so menus stay smooth while the game is slowed or paused. One hidden
    /// object, a fixed table of entries and no allocation per play: a handle is a slot number plus a generation, so a
    /// stale handle can never cancel somebody else's tween. If the table is full, the extra tween finishes at once
    /// (a screen must never wait on a tween that cannot run).
    /// </summary>
    public sealed class UiTweenRunner : MonoBehaviour
    {
        const int Slots = 128;
        const int SlotBits = 8;
        const int SlotMask = (1 << SlotBits) - 1;

        struct Entry
        {
            public bool active;
            public int generation;
            public float elapsed, seconds;
            public UiEase ease;
            public Action<float> onValue;
            public Action onDone;
        }

        static UiTweenRunner s_instance;
        readonly Entry[] _entries = new Entry[Slots];
        int _active;

        /// <summary>The runner, created on first use. Null in edit mode or while quitting.</summary>
        public static UiTweenRunner Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Ui Tweens]").AddComponent<UiTweenRunner>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>The runner if there is one. For stopping a tween: closing a scene must not make a new object.</summary>
        public static UiTweenRunner Existing => s_instance;

        /// <summary>How many tweens are running.</summary>
        public int ActiveCount => _active;

        /// <summary>
        /// Runs 'onValue' with the eased 0..1 value every frame for 'seconds' of real time; the last call is exactly 1,
        /// then 'onDone'. Returns a handle for Cancel, or -1 if the table was full (the tween then finished at once).
        /// </summary>
        public int Play(float seconds, UiEase ease, Action<float> onValue, Action onDone = null)
        {
            if (float.IsNaN(seconds) || seconds < 0f) seconds = 0f;
            for (int i = 0; i < Slots; i++)
            {
                if (_entries[i].active) continue;
                _entries[i].active = true;
                _entries[i].generation++;
                _entries[i].elapsed = 0f;
                _entries[i].seconds = seconds;
                _entries[i].ease = ease;
                _entries[i].onValue = onValue;
                _entries[i].onDone = onDone;
                _active++;
                return (_entries[i].generation << SlotBits) | i;
            }
            onValue?.Invoke(1f);
            onDone?.Invoke();
            return -1;
        }

        /// <summary>Stops a tween without calling anything. A finished, stale or bad handle does nothing.</summary>
        public void Cancel(int handle)
        {
            if (handle < 0) return;
            int slot = handle & SlotMask;
            if (slot >= Slots) return;
            if (!_entries[slot].active || _entries[slot].generation != (handle >> SlotBits)) return;
            Free(slot);
        }

        void Free(int slot)
        {
            _entries[slot].active = false;
            _entries[slot].onValue = null;
            _entries[slot].onDone = null;
            _active--;
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < Slots && _active > 0; i++)
            {
                if (!_entries[i].active) continue;
                _entries[i].elapsed += dt;
                bool finished = _entries[i].elapsed >= _entries[i].seconds;
                Action<float> onValue = _entries[i].onValue;
                Action onDone = _entries[i].onDone;
                float value = finished ? 1f : UiTween.Ease(_entries[i].ease, _entries[i].elapsed / _entries[i].seconds);
                if (finished) Free(i);
                onValue?.Invoke(value);
                if (finished) onDone?.Invoke();
            }
        }
    }
}
