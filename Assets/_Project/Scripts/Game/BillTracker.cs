using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The damage bill: the price of everything you have broken. Each item is added once, the first time it breaks (a glass breaking
    /// into shards counts once; a cut counts as broken). Reset room clears it.
    /// </summary>
    [AddComponentMenu("Rage Room/Bill Tracker")]
    public sealed class BillTracker : MonoBehaviour
    {
        public TextAsset pricesJson;

        /// <summary>Raised by Reset room: whoever keeps a running total starts again from zero.</summary>
        public static event Action ResetRequested;

        internal static void RequestReset() => ResetRequested?.Invoke();

        readonly HashSet<UnityEngine.Object> _counted = new HashSet<UnityEngine.Object>();
        PriceList _prices;

        public float Total { get; private set; }
        public int ItemCount => _counted.Count;
        public PriceList Prices => _prices ?? (_prices = PriceList.Load(pricesJson));

        /// <summary>The total changed (an item was added, or the bill was cleared).</summary>
        public event Action Changed;

        /// <summary>An item broke or was cut for the first time: what, its price, and where. The streak counts these.</summary>
        public event Action<Breakable, float, Vector3> Added;

        /// <summary>The price-list name of the item 'Added' is about: a log is on the bill too, and it isn't a Breakable (that argument is null then).</summary>
        public string AddedId { get; private set; } = "";

        void OnEnable()
        {
            Breakable.AnyBroken += OnBroken;
            Breakable.AnyCut += OnCut;
            WoodLog.AnyFellApart += OnLog;
            ResetRequested += Clear;
        }

        void OnDisable()
        {
            Breakable.AnyBroken -= OnBroken;
            Breakable.AnyCut -= OnCut;
            WoodLog.AnyFellApart -= OnLog;
            ResetRequested -= Clear;
        }

        void OnBroken(Breakable b, ImpactInfo info) => Add(b, info.point);

        void OnCut(Breakable b, CutResult result) => Add(b, b != null ? b.transform.position : Vector3.zero);

        void Add(Breakable b, Vector3 at)
        {
            if (b != null) Add(b, b, b.itemId, at);
        }

        void OnLog(WoodLog log, Vector3 at) => Add(log, null, log.itemId, at);

        void Add(UnityEngine.Object item, Breakable b, string id, Vector3 at)
        {
            if (!_counted.Add(item)) return;
            float price = Prices.PriceOf(id);
            AddedId = id;
            if (price > 0f) Total += price;
            Added?.Invoke(b, price, at);
            if (price > 0f) Changed?.Invoke();
        }

        public void Clear()
        {
            _counted.Clear();
            Total = 0f;
            Changed?.Invoke();
        }
    }
}
