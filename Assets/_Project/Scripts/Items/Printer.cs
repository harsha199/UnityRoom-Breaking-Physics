using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The laser printer (spec §6.10): a hard hit, 30% of what is loud for it or more, throws 2 to 5 sheets of paper out of
    /// its tray, going up and forward at 1 m/s. They flutter down like paper (<see cref="RealBody.flutters"/>).
    /// </summary>
    /// <remarks>
    /// A printer owns a pool of six sheets, made once when the room starts. When all six are in the air the oldest is
    /// thrown again, so a printer that is hit a hundred times never makes a seventh sheet.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Breakable))]
    public sealed class Printer : MonoBehaviour
    {
        public const int PoolSize = 6, MinSheets = 2, MaxSheets = 5;

        /// <summary>The share of its loud impulse that sets the paper flying.</summary>
        public const float Threshold = 0.3f;

        [Tooltip("The paper sheet item (a throwable with fluttering physics). Set when the room is built.")]
        public GameObject sheetPrefab;

        [Tooltip("Where the sheets leave the tray, in the printer's own space.")]
        public Vector3 trayPosition = new Vector3(0f, 0.255f, 0.02f);

        [Tooltip("How fast they leave, m/s, up and out of the front.")]
        [Min(0f)] public float ejectSpeed = 1f;

        Breakable _breakable;
        Rigidbody[] _sheets = new Rigidbody[0];
        float[] _thrownAt = new float[0];
        bool _made;

        /// <summary>Sheets in the pool (six once the room has started).</summary>
        public int SheetCount => _sheets.Length;

        /// <summary>Sheets that are out of the tray now.</summary>
        public int InFlight
        {
            get
            {
                int n = 0;
                foreach (Rigidbody sheet in _sheets) if (sheet != null && sheet.gameObject.activeSelf) n++;
                return n;
            }
        }

        public IEnumerable<Rigidbody> ActiveSheets
        {
            get { foreach (Rigidbody sheet in _sheets) if (sheet != null && sheet.gameObject.activeSelf) yield return sheet; }
        }

        void Awake() => _breakable = GetComponent<Breakable>();

        void OnEnable()
        {
            if (_breakable == null) _breakable = GetComponent<Breakable>();
            _breakable.Damaged += OnDamaged;
        }

        void OnDisable()
        {
            if (_breakable != null) _breakable.Damaged -= OnDamaged;
        }

        void Start() => MakeSheets();

        void MakeSheets()
        {
            if (_made || sheetPrefab == null) return;
            _made = true;
            _sheets = new Rigidbody[PoolSize];
            _thrownAt = new float[PoolSize];
            var holder = new GameObject(name + " paper").transform;
            for (int i = 0; i < PoolSize; i++)
            {
                GameObject sheet = Instantiate(sheetPrefab, holder);
                sheet.name = "Paper Sheet";
                sheet.SetActive(false);
                _sheets[i] = sheet.GetComponent<Rigidbody>();
            }
        }

        void OnDamaged(Breakable breakable, ImpactInfo info)
        {
            if (breakable.profile == null || info.damageImpulse < Threshold * breakable.profile.loudImpulse) return;
            MakeSheets();
            if (_sheets.Length == 0) return;
            int count = Random.Range(MinSheets, MaxSheets + 1);
            for (int i = 0; i < count; i++) Throw();
        }

        void Throw()
        {
            // An empty slot, or else the sheet that has been out the longest.
            int pick = 0;
            for (int i = 0; i < _sheets.Length; i++)
            {
                if (!_sheets[i].gameObject.activeSelf) { pick = i; break; }
                if (_thrownAt[i] < _thrownAt[pick]) pick = i;
            }
            Rigidbody sheet = _sheets[pick];
            _thrownAt[pick] = Time.time;
            Vector3 jitter = new Vector3(Random.Range(-0.05f, 0.05f), 0f, Random.Range(-0.03f, 0.03f));
            sheet.gameObject.SetActive(true);
            sheet.transform.SetPositionAndRotation(transform.TransformPoint(trayPosition + jitter),
                transform.rotation * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            sheet.linearVelocity = transform.up * ejectSpeed + transform.forward * ejectSpeed * Random.Range(0.6f, 1f);
            sheet.angularVelocity = Random.insideUnitSphere * 2f;
            sheet.WakeUp();
        }
    }
}
