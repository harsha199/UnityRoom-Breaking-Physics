using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>The kinds of material that sound alike. <see cref="MaterialSounds.FamilyOf"/> puts every real material in one.</summary>
    public enum SoundFamily { Glass, Ceramic, Wood, Metal, Stone, Electronics, Plastic, Paper, Soft, Wet, Sand, Cloth, Candy }

    /// <summary>What one family sounds like when it is struck, when it breaks and when a small piece of it lands.</summary>
    [Serializable]
    public sealed class FamilySounds
    {
        public SoundFamily family;
        public LayeredSound hit = new LayeredSound();
        [Tooltip("Empty where nothing in the game breaks like this (sand, cloth): then the item's own break plays.")]
        public LayeredSound breaks = new LayeredSound();
        [Tooltip("A small piece landing. Big ones land with the hit sound.")]
        public SoundSet landing = new SoundSet();
    }

    /// <summary>
    /// A sound for each family of materials. Tools > Rage Room > 1. Setup Project fills one from the recordings and saves it
    /// in a Resources folder, so <see cref="MaterialSounds"/> finds it in every room.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Material Sound Bank", fileName = "MaterialSounds")]
    public sealed class MaterialSoundBank : ScriptableObject
    {
        public FamilySounds[] families = new FamilySounds[0];

        /// <summary>The sounds of a family, or null if it has none.</summary>
        public FamilySounds Of(SoundFamily family)
        {
            for (int i = 0; i < families.Length; i++)
                if (families[i] != null && families[i].family == family) return families[i].hit.HasClips ? families[i] : null;
            return null;
        }

        /// <summary>The family whose recordings these are, or null: they are somebody's own.</summary>
        public FamilySounds Owning(LayeredSound hit)
        {
            AudioClip first = First(hit);
            if (first == null) return null;
            for (int i = 0; i < families.Length; i++)
                if (families[i] != null && ReferenceEquals(First(families[i].hit), first)) return families[i];
            return null;
        }

        static AudioClip First(LayeredSound sound)
            => sound != null && sound.light != null && sound.light.HasClips ? sound.light.clips[0] : null;
    }
}
