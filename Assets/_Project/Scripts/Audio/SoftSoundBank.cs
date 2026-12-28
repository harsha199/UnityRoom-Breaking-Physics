using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The recordings of the soft things (Part 2): tearing cloth, padded blows, stuffing, swishes, creaking rope,
    /// chains, candy, pouring sand and cracking papier-mâché; and the air a swung weapon cuts. Tools > Rage Room > 1. Setup Project fills one from the
    /// recordings and saves it in a Resources folder, so <see cref="SoftSounds"/> finds it in every room.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Soft Sound Bank", fileName = "SoftSounds")]
    public class SoftSoundBank : ScriptableObject
    {
        [Header("Tearing cloth (by the length of the tear)")]
        public SoundSet ripShort = new SoundSet();
        public SoundSet ripMedium = new SoundSet();
        public SoundSet ripLong = new SoundSet();

        [Header("One-shots")]
        public SoundSet thump = new SoundSet();
        public SoundSet puff = new SoundSet();
        public SoundSet swish = new SoundSet();
        public SoundSet clank = new SoundSet();
        public SoundSet rattle = new SoundSet();
        public SoundSet crack = new SoundSet();

        [Header("Loops")]
        public SoundSet creak = new SoundSet();
        public SoundSet pour = new SoundSet();

        [Header("The air a swung weapon cuts (loops; SwingVoice sets their loudness and pitch)")]
        public SoundSet swingLow = new SoundSet();
        public SoundSet swingEdge = new SoundSet();
    }
}
