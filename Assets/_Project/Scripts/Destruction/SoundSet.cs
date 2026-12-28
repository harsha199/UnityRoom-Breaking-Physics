using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A group of interchangeable clips (for example five different glass smashes).
    /// Picking a random clip at a slightly random pitch keeps repeated hits from sounding robotic.
    /// </summary>
    [System.Serializable]
    public class SoundSet
    {
        public AudioClip[] clips = new AudioClip[0];

        [Range(0f, 1f)] public float volume = 1f;

        [Tooltip("Random pitch range. Stay within about +/-10% or it starts to sound unnatural.")]
        public Vector2 pitchRange = new Vector2(0.94f, 1.06f);

        [System.NonSerialized] int _lastIndex = -1;

        public bool HasClips => clips != null && clips.Length > 0;

        /// <summary>A random clip, never the same one twice in a row when there is a choice.</summary>
        public AudioClip Pick()
        {
            if (!HasClips) return null;
            int count = clips.Length;
            if (count == 1) return clips[0];

            int index;
            if (_lastIndex < 0 || _lastIndex >= count)
            {
                index = Random.Range(0, count);
            }
            else
            {
                index = Random.Range(0, count - 1);
                if (index >= _lastIndex) index++; // skip the clip we just played
            }
            _lastIndex = index;
            return clips[index];
        }

        public float PickPitch() => Random.Range(pitchRange.x, pitchRange.y);
    }
}
