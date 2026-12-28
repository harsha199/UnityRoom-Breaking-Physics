using UnityEngine;

namespace RageRoom
{
    /// <summary>Keeps a looping background sound (the room tone) at its own level times the ambience bus, live. It makes way for the calm sound.</summary>
    [AddComponentMenu("Rage Room/Ambience Source")]
    [RequireComponent(typeof(AudioSource))]
    public sealed class AmbienceSource : MonoBehaviour
    {
        [Tooltip("The volume with the master and ambience sliders at 1.")]
        [Range(0f, 1f)] public float baseVolume = 0.25f;

        AudioSource _source;

        void Awake() => _source = GetComponent<AudioSource>();

        void OnEnable() => OutputWatcher.Changed += GoOn;
        void OnDisable() => OutputWatcher.Changed -= GoOn;

        // Unity restarted its audio (headphones in or out) and stopped the loop.
        void GoOn()
        {
            if (_source != null && _source.loop && !_source.isPlaying) _source.Play();
        }

        void Update()
        {
            if (_source != null) _source.volume = baseVolume * VolumeBus.Gain(VolumeKind.Ambience) * CalmSound.RoomGain;
        }
    }
}
