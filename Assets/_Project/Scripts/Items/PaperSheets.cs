using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The room's loose paper: one pool of sheets that every desk, book and drawer throws from. They are made while the
    /// room loads, <see cref="LevelBudgets.PaperSheets"/> of them; with all of them out, the one that has been out longest
    /// is thrown again. Reset room picks them all up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PaperSheets : MonoBehaviour
    {
        const int MadePerFrame = 4;

        [Tooltip("The paper sheet item (a throwable that flutters). Set when the room is built.")]
        public GameObject sheetPrefab;

        readonly List<Rigidbody> _sheets = new List<Rigidbody>(64);
        readonly List<int> _thrown = new List<int>(64); // which throw each sheet went out in
        int _throws;

        /// <summary>The room's paper, or null in a room that has none.</summary>
        public static PaperSheets Current { get; private set; }

        /// <summary>Sheets made so far.</summary>
        public int Count => _sheets.Count;

        /// <summary>Sheets that are out in the room now.</summary>
        public int Out
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sheets.Count; i++) if (_sheets[i] != null && _sheets[i].gameObject.activeSelf) n++;
                return n;
            }
        }

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void Update()
        {
            for (int k = 0; k < MadePerFrame && sheetPrefab != null && _sheets.Count < LevelBudgets.PaperSheets; k++)
            {
                GameObject sheet = Instantiate(sheetPrefab, transform);
                sheet.name = "Paper Sheet";
                if (sheet.TryGetComponent(out RealBody real)) real.comesAndGoes = true;
                sheet.SetActive(false);
                _sheets.Add(sheet.GetComponent<Rigidbody>());
                _thrown.Add(0);
            }
        }

        /// <summary>
        /// Sends a sheet flying from <paramref name="position"/>. Its face is the plane of <paramref name="rotation"/>'s
        /// x and z. Null if the room hasn't made its paper yet.
        /// </summary>
        public Rigidbody Throw(Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spin)
        {
            int pick = -1;
            for (int i = 0; i < _sheets.Count; i++)
            {
                if (!_sheets[i].gameObject.activeSelf) { pick = i; break; }
                if (pick < 0 || _thrown[i] < _thrown[pick]) pick = i;
            }
            if (pick < 0) return null;
            Rigidbody sheet = _sheets[pick];
            _thrown[pick] = ++_throws;
            sheet.gameObject.SetActive(false); // off first, so it isn't drawn sweeping across the room from where it lay
            sheet.transform.SetPositionAndRotation(position, rotation);
            sheet.gameObject.SetActive(true);
            sheet.linearVelocity = velocity;
            sheet.angularVelocity = spin;
            sheet.WakeUp();
            return sheet;
        }

        /// <summary>Picks up every sheet (Reset room).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _sheets.Count; i++) if (_sheets[i] != null) _sheets[i].gameObject.SetActive(false);
        }
    }
}
