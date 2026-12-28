using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Every tuning number for how a hit feels: the freeze, the camera jolt, the flash, the vibration, the "punch"
    /// sound and slow motion. Tools > Rage Room > 1. Setup Project creates one (Assets/_Project/ScriptableObjects/Feel);
    /// tweak it while playing: changes apply immediately.
    ///
    /// Every hit gets a weight from 0 to 1, and everything else follows from it:
    ///   weight = sqrt(impulse / referenceImpulse) x (1 - resistanceShare + resistanceShare x resistance) (+ breakBonus)
    /// where resistance is how much of the tool's speed the hit took away (1 = stopped dead). So a hard blow that is
    /// stopped dead (bat on a toilet) weighs the most, and a fast swing through glass weighs little: the bat barely
    /// notices the glass, and the satisfaction comes from the burst, the sound and the shards instead.
    /// </summary>
    [CreateAssetMenu(fileName = "Feel", menuName = "Rage Room/Feel Profile", order = 1)]
    public class FeelProfile : ScriptableObject
    {
        [Header("Hit weight")]
        [Tooltip("Impulse (Ns) of the heaviest hit you expect: a full sledgehammer blow is about 55 (a bat on porcelain is about 15).")]
        [Min(0.1f)] public float referenceImpulse = 45f;

        [Tooltip("How much stopping the tool matters next to raw force. 0 = only force; 1 = a hit that doesn't slow the tool weighs nothing.")]
        [Range(0f, 1f)] public float resistanceShare = 0.65f;

        [Tooltip("Extra weight when the hit breaks something.")]
        [Range(0f, 0.5f)] public float breakBonus = 0.1f;

        [Header("Hit-stop (the freeze frame)")]
        [Tooltip("Hits lighter than this weight don't freeze anything (a tap should never feel like lag).")]
        [Range(0f, 1f)] public float hitStopThreshold = 0.12f;

        [Tooltip("Freeze (seconds) for a hit just over the threshold.")]
        [Range(0f, 0.2f)] public float minHitStop = 0.02f;

        [Tooltip("Freeze (seconds) for the heaviest hit. Fighting games use about 4-8 frames at 60 fps (0.07-0.13 s).")]
        [Range(0f, 0.3f)] public float maxHitStop = 0.11f;

        [Tooltip("Extra freeze (seconds) when the hit breaks something: the 'crunch'.")]
        [Range(0f, 0.1f)] public float breakCrunch = 0.015f;

        [Tooltip("A later hit in the same swing only freezes again if it is this many times heavier than the one that already did.")]
        [Min(1f)] public float upgradeRatio = 1.5f;

        [Tooltip("Shortest gap (seconds) between two freezes, so a flurry of hits never stutters.")]
        [Range(0f, 0.5f)] public float minGapBetweenStops = 0.05f;

        [Header("Camera")]
        [Tooltip("Trauma (0..1) the hardest hit of a frame adds, times its weight. The shake grows with trauma squared.")]
        [Range(0f, 1f)] public float traumaPerHit = 0.8f;

        [Tooltip("Trauma each other hit in the same frame adds, times its weight.")]
        [Range(0f, 1f)] public float traumaPerExtraHit = 0.25f;

        [Tooltip("How far (degrees) the view is knocked by the heaviest hit. It snaps there and springs back.")]
        [Range(0f, 10f)] public float kickDegrees = 2.2f;

        [Tooltip("How much the view zooms in (degrees of field of view) on the heaviest hit.")]
        [Range(0f, 10f)] public float fovPunch = 3f;

        [Header("Flash")]
        [Tooltip("Hits at least this heavy light up the room for an instant. Breaks always do.")]
        [Range(0f, 1f)] public float flashMinWeight = 0.15f;

        [Tooltip("Flash colour for metal on metal (sparks).")]
        public Color sparkColor = new Color(1f, 0.62f, 0.28f);

        [Tooltip("Flash colour for anything else that isn't a breakable with its own colour.")]
        public Color neutralFlashColor = new Color(1f, 0.92f, 0.82f);

        [Tooltip("Sparks thrown when a steel tool hits something as hard: metal, stone (the steel wall, a statue, a trash can). They keep flying through the freeze.")]
        public ParticleSystem sparkEffect;

        [Header("Haptics (phone vibration, gamepad rumble)")]
        [Tooltip("Strength of the weakest pulse sent for a hit (0..1). The heaviest hits send 1.")]
        [Range(0f, 1f)] public float hapticMin = 0.6f;

        [Header("Punch (a low thump layered under heavy hits)")]
        public SoundSet punchSounds = new SoundSet();

        [Tooltip("Hits at least this heavy get the thump.")]
        [Range(0f, 1f)] public float punchThreshold = 0.35f;

        [Header("Slow motion (rare: the 'knockout replay' moment)")]
        public bool slowMotion = true;

        [Tooltip("Game speed during slow motion.")]
        [Range(0.05f, 1f)] public float slowMoScale = 0.25f;

        [Tooltip("Seconds of real time at that speed (after the freeze).")]
        [Range(0f, 2f)] public float slowMoHold = 0.35f;

        [Tooltip("Seconds of real time to ease back to full speed.")]
        [Range(0f, 2f)] public float slowMoEaseOut = 0.3f;

        [Tooltip("Breaking something at least this heavy (kg) in one swing qualifies.")]
        [Min(0f)] public float slowMoMinMass = 5f;

        [Tooltip("...or breaking at least this many things in one swing.")]
        [Min(1)] public int slowMoMinBreaks = 3;

        [Tooltip("...with a hit at least this heavy.")]
        [Range(0f, 1f)] public float slowMoMinWeight = 0.45f;

        [Tooltip("Seconds (real time) before slow motion can happen again, so it stays special.")]
        [Min(0f)] public float slowMoCooldown = 8f;

        /// <summary>Which round of kit content (punch sounds, sparks) Setup has applied, so it's never re-applied over your edits.</summary>
        [SerializeField, HideInInspector] internal int contentVersion;
    }
}
