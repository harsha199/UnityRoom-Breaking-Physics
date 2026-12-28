using UnityEngine;

namespace RageRoom
{
    public enum BreakMode
    {
        /// <summary>Swap to the pre-fractured version and let physics take over (bottles, plates, crates...).</summary>
        Shatter,

        /// <summary>
        /// Never falls apart; each hard hit adds a crack. Real laminated car windshields work like this:
        /// a plastic layer inside holds the glass together, so they spiderweb instead of shattering.
        /// </summary>
        CrackOnly
    }

    /// <summary>
    /// How one real-world material behaves when it's hit. All units are SI: kg, metres, seconds,
    /// and impulse in newton-seconds (Ns). For scale: a 0.5 kg bottle dropped 1 m onto concrete
    /// lands with about 2 Ns; a full baseball-bat swing on that bottle delivers about 4 to 7 Ns (the most when it lands squarely).
    /// Create with Assets > Create > Rage Room > Breakable Material, or run
    /// Tools > Rage Room > 1. Setup Project, which makes tuned presets for every item category.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBreakableMaterial", menuName = "Rage Room/Breakable Material", order = 0)]
    public class BreakableMaterialProfile : ScriptableObject
    {
        [Header("Strength")]
        [Tooltip("Impact impulse (Ns) below which a hit does no damage at all.")]
        [Min(0f)] public float damageThreshold = 1.5f;

        [Tooltip("Damage needed to break it: impulse above the threshold, added up over hits. Small = one good hit; large = several heavy blows.")]
        [Min(0.01f)] public float integrity = 0.5f;

        [Tooltip("How rigid the surface is: 1 = steel or porcelain, 0.6 = wood, 0.3 = rubber. Hitting something softer than you does less damage, because the impact is spread over a longer time.")]
        [Range(0.05f, 1f)] public float hardness = 0.9f;

        [Tooltip("Bounciness of a strike (coefficient of restitution). Glass and porcelain are low; plastic and wood a little higher.")]
        [Range(0f, 1f)] public float restitution = 0.1f;

        public BreakMode breakMode = BreakMode.Shatter;

        [Header("Glue")]
        [Tooltip("Strength of the glue between pre-cut pieces: the impulse (N·s) one square metre of shared face can take. Glass and porcelain are low; wood and plastic higher.")]
        [Min(0f)] public float bondStrength = 1e4f;

        [Tooltip("How quickly a hit's load fades with distance from where it lands (metres to fall to about a third). Short = a clean local hole; long = the whole item feels it.")]
        [Min(0.001f)] public float loadFalloff = 0.04f;

        [Tooltip("Share of a bond's overload that runs on into its neighbours as a crack. Glass is high (cracks run); wood low.")]
        [Range(0f, 1f)] public float crackShare = 0.3f;

        [Tooltip("Crack arrest (Griffith): 0, a crack runs right through once started; 1, breaking a bond spends the energy it took, so a small blow leaves a few big pieces and a hard one many. Brittle ceramics and glass sit near 1. An item's own Breakable.crackArrest can raise it.")]
        [Range(0f, 1f)] public float crackArrest;

        [Tooltip("Strength of bonds between chunks, relative to bonds inside a chunk. Chunks are the item's natural parts (a bottle's neck and body).")]
        [Range(0.05f, 1f)] public float betweenChunkFactor = 0.6f;

        [Tooltip("Loads below this share of a bond's capacity do no damage at all.")]
        [Range(0f, 0.9f)] public float noEffectFraction = 0.1f;

        [Tooltip("A piece group smaller than this (m³) turns to dust (particles) instead of getting a body of its own.")]
        [Min(0f)] public float dustVolume = 2e-6f;

        [Tooltip("Strength of glass bonds inside an item made of something else (a TV screen in a plastic case), relative to the item's own bonds.")]
        [Range(0.05f, 1f)] public float glassBondFactor = 0.3f;

        [Header("Heavy blows")]
        [Tooltip("A swung blow at least this hard (N·s of damage impulse) wears the struck piece's joints, however the glue's stress falls off. Set it above a light tap. Thrown and falling things never wear.")]
        [Min(0f)] public float wearImpulse = 6f;

        [Tooltip("Heavy blows adding up to this much impulse (N·s) on one piece knock it free: a bat blow is about 12, a sledgehammer about 43. 0: no wear (glass and ceramics break by stress alone).")]
        [Min(0f)] public float wearBreakImpulse;

        [Tooltip("Share of the wear that bonds inside a part take, against 1 for the joints between parts. Under 1, joints give first.")]
        [Range(0f, 1f)] public float wearInner = 0.75f;

        /// <summary>The share of a joint's health one blow wears away; 0 when it is too light, or this material doesn't wear.
        /// A toughness over 1 (Breakable.strengthMultiplier) slows the wear; a calibration under 1 doesn't speed it up.</summary>
        public float WearFrom(float damageImpulse, float toughness)
            => wearBreakImpulse > 0f && damageImpulse >= wearImpulse ? damageImpulse / (wearBreakImpulse * Mathf.Max(1f, toughness)) : 0f;

        [Header("Car glass")]
        [Tooltip("Tempered glass: its stored stress bursts the whole pane on any blow at least this hard (N·s), wherever it lands. 0: not tempered.")]
        [Min(0f)] public float burstImpulse;

        [Tooltip("Laminated glass (CrackOnly): after this many blows of at least Wear Impulse (a heavy one counts twice) a hole gives way, and every such blow after it knocks out more. 0: it only ever cracks. The item needs its fractured pieces.")]
        [Min(0)] public int givesWayAfter;

        [Tooltip("A blow at least this hard (N·s; a sledgehammer) counts twice towards giving way.")]
        [Min(0f)] public float heavyBlow = 25f;

        [Tooltip("Pieces within this distance (m) of the blow come loose when laminated glass gives way.")]
        [Min(0f)] public float holeRadius = 0.2f;

        /// <summary>Laminated glass that gives way in the end: it keeps its pieces for then.</summary>
        public bool GivesWay => breakMode == BreakMode.CrackOnly && givesWayAfter > 0;

        [Header("Blades")]
        [Tooltip("Energy (J) a blade needs to cut through one square metre of this material. Infinity = blades can't cut it (they chop or bounce instead).")]
        [Min(0f)] public float cutResistance = float.PositiveInfinity;

        [Tooltip("Played along the cut when a blade cuts it: juice, wood chips, paper shreds... (an item can override it).")]
        public ParticleSystem cutEffect;

        [Header("Fragments (Shatter mode)")]
        [Tooltip("Share of the hit's momentum handed to the fragments. The rest is 'spent' breaking the material.")]
        [Range(0f, 1f)] public float impulseTransfer = 0.7f;

        [Tooltip("How far through the object the push spreads, relative to its size. Low = only pieces near the hit fly off (realistic for glass); high = the whole thing moves together.")]
        [Range(0.05f, 2f)] public float impulseSpread = 0.35f;

        [Tooltip("Extra outward speed (m/s) for fragments on a hard hit. Real shards mostly follow the swing, so keep this modest.")]
        [Min(0f)] public float scatterSpeed = 1.5f;

        [Tooltip("Random spin (radians per second) added to fragments.")]
        [Min(0f)] public float tumble = 10f;

        [Tooltip("Falls and throws: share of the impact speed that becomes sideways spray along the surface it hit. A glass dropped on concrete sprays wide (~0.45); a wooden crate barely (~0.1).")]
        [Range(0f, 1f)] public float impactSplash = 0.3f;

        [Tooltip("How much breaking it slows the weapon. Glass ~0.15 (the bat goes straight through); porcelain ~0.7.")]
        [Range(0f, 1f)] public float breakMomentumAbsorption = 0.3f;

        [Tooltip("Fragments smaller than this share of the object's volume become particles instead of physics bodies (only if Small Debris Effect is set). Keeps the physics cost down.")]
        [Range(0f, 0.2f)] public float smallFragmentFraction = 0.004f;

        [Tooltip("Friction and bounce for the fragments. Leave empty to keep each collider's own material.")]
        public PhysicsMaterial fragmentPhysicsMaterial;

        [Min(0f)] public float fragmentLinearDamping = 0.05f;
        [Min(0f)] public float fragmentAngularDamping = 0.2f;

        [Tooltip("Lightest a fragment may be (kg). Extremely light pieces touching heavy ones make the physics solver jittery, but set this too high and the pieces together weigh more than the object did.")]
        [Min(0.0005f)] public float minFragmentMass = 0.002f;

        [Header("Debris lifetime")]
        [Tooltip("Seconds a fragment lying on solid ground must stay still before its physics is frozen to save CPU. It wakes up again if anything hits it.")]
        [Min(0.1f)] public float freezeAfterSleep = 2f;

        [Tooltip("0 = debris stays until the global debris budget needs room (the most satisfying). Above 0 = it shrinks away after this many seconds.")]
        [Min(0f)] public float maxLifetime = 0f;

        [Header("Audio")]
        public SoundSet breakSounds = new SoundSet();

        [Tooltip("Hits that don't break it (thunk, clonk).")]
        public SoundSet hitSounds = new SoundSet();

        [Tooltip("Fragments landing and clinking together. This is the 'tinkle' that sells breaking glass.")]
        public SoundSet debrisSounds = new SoundSet();

        [Header("Recorded sounds (spec §6.9)")]
        [Tooltip("The recorded hit: a light tap, a medium knock or a heavy blow, by how hard it was struck. Empty = the generic sounds above.")]
        public LayeredSound hitLayers = new LayeredSound();

        [Tooltip("The recorded break: its light layer is the crack, its medium layer the body of a split, its heavy layer the body of a shatter. Empty = the generic sounds above.")]
        public LayeredSound breakLayers = new LayeredSound();

        [Tooltip("The recorded landing of a fragment (a clink). Empty = the generic debris sounds above.")]
        public SoundSet landingSounds = new SoundSet();

        [Tooltip("The recorded sound of a blade cutting this material. Empty = silent cut.")]
        public SoundSet cutSounds = new SoundSet();

        [Tooltip("Impulse (Ns) that plays break and hit sounds at full volume.")]
        [Min(0.01f)] public float loudImpulse = 10f;

        [Tooltip("Impulse (Ns) at which one fragment's clink plays at full volume.")]
        [Min(0.001f)] public float debrisLoudImpulse = 0.3f;

        [Header("Visual effects")]
        [Tooltip("Burst at the break point: glass glints, terracotta dust, wood splinters...")]
        public ParticleSystem breakEffect;

        [Tooltip("Small puff on hits that don't break it.")]
        public ParticleSystem hitEffect;

        [Tooltip("Mesh-particle shards standing in for tiny fragments (cheap). See Small Fragment Fraction.")]
        public ParticleSystem smallDebrisEffect;

        [Tooltip("CrackOnly mode: prefab spawned at each damaging hit, e.g. a URP Decal Projector with a spiderweb crack texture.")]
        public GameObject crackDecalPrefab;

        [Min(0)] public int maxCracks = 12;

        [Tooltip("The mark a damaging hit leaves when nothing comes off (a dent, splintered wood, a scuff), for a material without a crack prefab. Pooled (MarkPool).")]
        public GameObject markPrefab;

        [Tooltip("Colour of the split-second light when this material is hit hard or breaks (cool white for glass, amber for wood, electric blue for electronics). Alpha 0 = use the Feel Profile's neutral colour.")]
        public Color impactFlashColor = new Color(1f, 1f, 1f, 0f);

        /// <summary>Which round of kit content Setup has applied to this asset, so it's never re-applied over your edits.</summary>
        [SerializeField, HideInInspector] internal int contentVersion;

        /// <summary>Which round of recorded sounds (spec §6.9) Setup has given this preset; 0 = none yet.</summary>
        [SerializeField, HideInInspector] internal int soundVersion;

        /// <summary>Which round of glue values (spec §6.2) Setup has given this preset; 0 = made before 4.0.</summary>
        [SerializeField, HideInInspector] internal int glueVersion;

        /// <summary>True if the preset has the recorded break layers (otherwise the generic break sounds are used).</summary>
        public bool HasRecordedBreak => breakLayers != null && breakLayers.HasClips;

        /// <summary>True if the preset has the recorded hit layers.</summary>
        public bool HasRecordedHit => hitLayers != null && hitLayers.HasClips;

        /// <summary>The sounds of fragments landing: the recordings if there are any, otherwise the generic ones.</summary>
        public SoundSet DebrisSet => landingSounds != null && landingSounds.HasClips ? landingSounds : debrisSounds;

        /// <summary>
        /// The sound of an item coming apart (spec §6.9): the crack at the point, and for a split the medium body, for a
        /// shatter the big one; a chip is only the crack. With no recordings: a split or shatter plays the generic break sound.
        /// A crack in the glue that breaks nothing off makes no sound here (the hit sound covers it).
        /// </summary>
        public void PlayBreak(BreakKind kind, Vector3 point, float damageImpulse, LayeredSound instead = null)
        {
            if (kind == BreakKind.None || kind == BreakKind.Crack) return;
            float loudness = Mathf.Max(0.35f, Loudness(damageImpulse));
            LayeredSound breakLayers = instead != null && instead.HasClips ? instead : this.breakLayers;
            if (breakLayers == null || !breakLayers.HasClips)
            {
                if (kind != BreakKind.Chip) ImpactAudio.Play(breakSounds, point, loudness);
                return;
            }
            ImpactAudio.PlayLayer(breakLayers, SoundChoice.Layer.Light, point, loudness, breakLayers.referenceSize, null);
            if (kind == BreakKind.Split) ImpactAudio.PlayLayer(breakLayers, SoundChoice.Layer.Medium, point, loudness, breakLayers.referenceSize, null);
            else if (kind == BreakKind.Shatter) ImpactAudio.PlayLayer(breakLayers, SoundChoice.Layer.Heavy, point, loudness, breakLayers.referenceSize, null);
        }

        /// <summary>A crack that stays together (a windshield): the crack of the recordings, or the generic break sound.</summary>
        public void PlayCrack(Vector3 point, float damageImpulse)
        {
            float loudness = Mathf.Max(0.3f, Loudness(damageImpulse));
            if (HasRecordedBreak) ImpactAudio.PlayLayer(breakLayers, SoundChoice.Layer.Light, point, loudness, breakLayers.referenceSize, null);
            else ImpactAudio.Play(breakSounds, point, loudness);
        }

        /// <summary>0..1 loudness for a hit or break impulse.</summary>
        public float Loudness(float impulse) => Mathf.Clamp01(impulse / loudImpulse);

        /// <summary>0..1 loudness for one fragment's collision impulse.</summary>
        public float DebrisLoudness(float impulse) => Mathf.Clamp01(impulse / debrisLoudImpulse);
    }
}
