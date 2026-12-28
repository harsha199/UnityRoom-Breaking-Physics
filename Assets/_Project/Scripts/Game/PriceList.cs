using System;
using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What each item costs, in dollars, for the damage bill (Data/Worlds/prices.json: a plausible shop price for each room item).</summary>
    public sealed class PriceList
    {
        [Serializable]
        sealed class Entry { public string id = ""; public float price; }

        [Serializable]
        sealed class Document { public Entry[] prices = new Entry[0]; }

        readonly Dictionary<string, float> _prices = new Dictionary<string, float>();

        public int Count => _prices.Count;

        /// <summary>The price of an item, or 0 when it is not listed (or the id is empty).</summary>
        public float PriceOf(string itemId) => !string.IsNullOrEmpty(itemId) && _prices.TryGetValue(itemId, out float p) ? p : 0f;

        public bool Has(string itemId) => !string.IsNullOrEmpty(itemId) && _prices.ContainsKey(itemId);

        /// <summary>A damaged or empty file gives an empty list, never an exception; a negative price counts as 0.</summary>
        public static PriceList Parse(string json)
        {
            var list = new PriceList();
            if (string.IsNullOrEmpty(json)) return list;
            Document document;
            try { document = JsonUtility.FromJson<Document>(json); }
            catch (ArgumentException) { return list; }
            if (document == null || document.prices == null) return list;
            foreach (Entry e in document.prices)
                if (e != null && !string.IsNullOrEmpty(e.id)) list._prices[e.id] = Mathf.Max(0f, e.price);
            return list;
        }

        public static PriceList Load(TextAsset asset) => asset == null ? new PriceList() : Parse(asset.text);
    }
}
