using UnityEngine;

namespace RageRoom
{
    public enum VolumeKind { Effects, Ambience, Interface }

    /// <summary>
    /// The four volume sliders as one number per kind of sound: master times that kind's volume, read live from
    /// <see cref="GameSettings"/> so a slider moved in the settings screen is heard at once, even on a loop that is
    /// already playing. Impacts, rolling and soft sounds are effects (they all go through <see cref="ImpactAudio"/>), the room
    /// tone is ambience, and clicks are interface.
    /// </summary>
    public static class VolumeBus
    {
        public static float Gain(VolumeKind kind)
        {
            float own;
            switch (kind)
            {
                case VolumeKind.Ambience: own = GameSettings.AmbienceVolume; break;
                case VolumeKind.Interface: own = GameSettings.InterfaceVolume; break;
                default: own = GameSettings.EffectsVolume; break;
            }
            return GameSettings.MasterVolume * own;
        }
    }
}
