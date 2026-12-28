using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A sound recorded at three strengths (spec §6.9): the light tap, the medium knock and the heavy blow, each a
    /// <see cref="SoundSet"/> of several takes. <see cref="Pick"/> chooses the strength that fits how hard the blow was.
    /// A layer left empty falls back to the nearest one that has clips.
    /// </summary>
    [Serializable]
    public class LayeredSound
    {
        public SoundSet light = new SoundSet();
        public SoundSet medium = new SoundSet();
        public SoundSet heavy = new SoundSet();

        [Tooltip("From this impulse (N·s) the medium recording plays (overlapping the light one by 15% either side).")]
        [Min(0.001f)] public float mediumAt = 3f;

        [Tooltip("From this impulse (N·s) the heavy recording plays (overlapping the medium one by 15% either side).")]
        [Min(0.001f)] public float heavyAt = 12f;

        [Tooltip("The size (m) of the piece the recordings were made with: smaller pieces play higher, bigger lower.")]
        [Min(0.001f)] public float referenceSize = 0.3f;

        [Tooltip("Added to a landing of 5 kg or more: the weight hitting the ground.")]
        public SoundSet thud = new SoundSet();

        public bool HasClips => (light != null && light.HasClips) || (medium != null && medium.HasClips) || (heavy != null && heavy.HasClips);

        /// <summary>The layer's set for a blow of this impulse. 'random01' (0 to 1) decides inside an overlap. Null if no layer has clips.</summary>
        public SoundSet Pick(float impulse, float random01)
        {
            if (!HasClips) return null;
            SoundChoice.Layer layer = SoundChoice.PickLayer(impulse, mediumAt, Mathf.Max(heavyAt, mediumAt), random01);
            SoundSet want = Of(layer);
            if (want != null && want.HasClips) return want;
            // The nearest layer that has clips: the medium one is next to both others, and the medium one's own stand-in is the light.
            if (medium != null && medium.HasClips) return medium;
            return light != null && light.HasClips ? light : heavy;
        }

        /// <summary>The set for one layer, or null.</summary>
        public SoundSet Of(SoundChoice.Layer layer)
            => layer == SoundChoice.Layer.Light ? light : layer == SoundChoice.Layer.Medium ? medium : heavy;
    }
}
