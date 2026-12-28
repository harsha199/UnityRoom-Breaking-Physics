using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>One sheet or towel pegged to a clothesline (spec §6.4).</summary>
    [Serializable]
    public class HungCloth
    {
        [Tooltip("Metres along the line from the left post to the cloth's left edge.")]
        public float from = 0.1f;
        public float width = 1.4f;
        public float height = 1.1f;
        public Material fabric;
        [Tooltip("kg per square metre: sheets 0.15, towels 0.4.")]
        public float kgPerSquareMetre = 0.15f;
        [Tooltip("Metres in front of the line (negative: behind), so cloths that overlap along the line hang in layers.")]
        public float depth;
        [Tooltip("Where the pegs bite, as fractions 0–1 across its width.")]
        public float[] pegs = { 0.05f, 0.5f, 0.95f };
    }

    /// <summary>What a <see cref="ClothShapeKind.ClothesLine"/> is: the line between two posts and everything pegged on it.</summary>
    [Serializable]
    public class ClothesLineSpec
    {
        [Tooltip("Metres between the two posts.")]
        public float postDistance = 2.2f;
        [Tooltip("Metres from the floor; the builder puts the cloth's transform this high.")]
        public float lineHeight = 1.8f;
        [Tooltip("How much longer the line is than the gap between the posts (0.03 = 3%).")]
        public float slack = 0.03f;
        [Tooltip("Everything pegged on the line, left to right.")]
        public HungCloth[] hung = new HungCloth[0];
    }
}
