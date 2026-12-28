using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// How one weapon sounds: the air it cuts, its own knock on what it hits, its edge going through something, and for a
    /// thrown thing its release, flight and landing. Setup Project makes one for each weapon from the recordings in
    /// Audio/Weapons (AudioContent.EnsureWeaponVoices) and puts it on the <see cref="WeaponDef"/>. A weapon without one uses
    /// the shared sounds.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Weapon Voice", fileName = "Voice")]
    public class WeaponVoice : ScriptableObject
    {
        [Header("The air of a swing (loops, mixed live by SwingVoice)")]
        public SoundSet airBody = new SoundSet();
        public SoundSet airBright = new SoundSet();
        [Tooltip("How fast its tip goes in a full swing (m/s): loudness and pitch are measured against it.")]
        [Min(0.1f)] public float fullSpeed = 20f;
        [Tooltip("How much of a full swing is the bright loop, 0 to 1.")]
        [Range(0f, 1f)] public float brightShare = 0.4f;

        [Header("What it does to things")]
        [Tooltip("Its own knock, by how hard: 1 is a loud blow of this weapon.")]
        public LayeredSound hit = new LayeredSound { mediumAt = 0.25f, heavyAt = 1f };
        [Tooltip("Its edge going through something.")]
        public SoundSet slice = new SoundSet();
        [Tooltip("Its edge biting into wood.")]
        public SoundSet chop = new SoundSet();

        [Header("Thrown")]
        public SoundSet release = new SoundSet();
        [Tooltip("The air round it as it flies (a loop).")]
        public SoundSet flight = new SoundSet();
        [Tooltip("How fast a full throw leaves the hand (m/s).")]
        [Min(0.1f)] public float flightSpeed = 20f;
        public SoundSet land = new SoundSet();
        [Tooltip("Rolling along the floor (a loop), and the thump at each turn. Only for a thing that rolls.")]
        public SoundSet roll = new SoundSet();
        public SoundSet rollThump = new SoundSet();

        [Header("Sprayed")]
        public SoundSet valveOn = new SoundSet();
        [Tooltip("The spray (a loop): weaker as it empties.")]
        public SoundSet hiss = new SoundSet();
        [Tooltip("The last of it coming out.")]
        public SoundSet sputter = new SoundSet();
        public SoundSet valveOff = new SoundSet();

        /// <summary>The share of full speed at which the air is half as loud as it can get.</summary>
        public const float HalfLoud = 0.55f;

        public bool Swings => airBody != null && airBody.HasClips && airBright != null && airBright.HasClips;
        public bool Hits => hit != null && hit.HasClips;
        public bool Slices => slice != null && slice.HasClips;
        public bool Chops => chop != null && chop.HasClips;

        /// <summary>Loudness 0..1 at a share of full speed: always louder when faster, so the loudest moment is the fastest one.</summary>
        public static float Loudness(float ofFull) => ofFull * ofFull / (ofFull * ofFull + HalfLoud * HalfLoud);

        /// <summary>The pitch of a swing at a share of full speed: as recorded at full speed.</summary>
        public static float SwingPitch(float ofFull) => 0.55f + 0.45f * Mathf.Min(ofFull, 1.15f);

        /// <summary>The bright loop's part of the mix, 0..1. 'led' is 1 for a blunt tool or a blade moving edge first, less for a blade's flat.</summary>
        public float Brightness(float ofFull, float led) => Mathf.Clamp01(brightShare * led * (0.7f + 0.3f * Mathf.Min(ofFull, 1f)));

        /// <summary>How much a blade is led by its edge, as the ear should hear it (0 = flat first).</summary>
        public static float Led(float edgeLed) => 0.3f + 0.7f * edgeLed;

        public static float FlightPitch(float ofFull) => 0.6f + 0.4f * Mathf.Min(ofFull, 1.5f);

        /// <summary>The spray's volume and pitch by how much is left (1 = full, 0 = empty).</summary>
        public static float SprayVolume(float left) => 0.35f + 0.65f * Mathf.Clamp01(left);
        public static float SprayPitch(float left) => 0.75f + 0.25f * Mathf.Clamp01(left);
    }
}
