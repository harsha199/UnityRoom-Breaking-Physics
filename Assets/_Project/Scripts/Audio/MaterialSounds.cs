using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What each real material sounds like, struck, broken or landing. An item's preset keeps its own sounds as long as they
    /// are of the right family; where the thing is really made of something else (the glass screen of a television, the brass
    /// foot of a lamp, a melon on the Food preset) the sounds come from the <see cref="MaterialSoundBank"/> in Resources, as
    /// loud as the preset's would be. Nothing here changes how anything moves or breaks.
    /// </summary>
    public static class MaterialSounds
    {
        /// <summary>The bank's name in a Resources folder.</summary>
        public const string ResourceName = "MaterialSounds";

        /// <summary>A piece landing with this much (N·s) lands with a knock, not a clink.</summary>
        public const float KnockFrom = 1.5f;

        /// <summary>A landing softer than this share of loud is not heard.</summary>
        public const float Quietest = 0.08f;

        /// <summary>One of the biggest pieces of a break is never quieter than this at its first landing.</summary>
        public const float BigPieceLoudness = 0.35f;

        /// <summary>The size (m) a small landing's recording is for: a shard about 5 cm across.</summary>
        const float ShardSize = 0.05f;

        /// <summary>From this blow (N·s) the floor is heard under a piece; a lighter one only clinks.</summary>
        const float FloorFrom = 0.25f;

        static MaterialSoundBank s_bank;
        static bool s_looked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Restart() // a new game looks again, also when the editor keeps the scripts loaded
        {
            s_bank = null;
            s_looked = false;
            SoundSurface.Forget();
            BigPieces.ResetCounts();
        }

        /// <summary>The recordings: the bank in Resources unless one was set here.</summary>
        public static MaterialSoundBank Bank
        {
            get
            {
                if (s_bank == null && !s_looked)
                {
                    s_looked = true;
                    s_bank = Resources.Load<MaterialSoundBank>(ResourceName);
                }
                return s_bank;
            }
            set { s_bank = value; s_looked = true; }
        }

        /// <summary>The one table of all materials. A new RealMaterial needs a line here (a test counts them).</summary>
        public static SoundFamily FamilyOf(RealMaterial material)
        {
            switch (material)
            {
                case RealMaterial.Glass: return SoundFamily.Glass;
                case RealMaterial.Porcelain: case RealMaterial.Terracotta: case RealMaterial.Tile: return SoundFamily.Ceramic;
                case RealMaterial.Plywood: case RealMaterial.Pine: case RealMaterial.Oak: return SoundFamily.Wood;
                case RealMaterial.Steel: case RealMaterial.CastIron: case RealMaterial.Brass: case RealMaterial.Aluminium: return SoundFamily.Metal;
                case RealMaterial.Concrete: case RealMaterial.Marble: case RealMaterial.Sandstone: return SoundFamily.Stone;
                case RealMaterial.Electronics: return SoundFamily.Electronics;
                case RealMaterial.ABS: case RealMaterial.HDPE: case RealMaterial.Polycarbonate: case RealMaterial.BowlingResin: return SoundFamily.Plastic;
                case RealMaterial.PapierMache: case RealMaterial.Cardboard: case RealMaterial.Paper: return SoundFamily.Paper;
                case RealMaterial.Football: case RealMaterial.Baseball: case RealMaterial.Leather: case RealMaterial.Cake: return SoundFamily.Soft;
                case RealMaterial.Fruit: case RealMaterial.Watermelon: case RealMaterial.Pumpkin: return SoundFamily.Wet;
                case RealMaterial.Sand: return SoundFamily.Sand;
                case RealMaterial.Fabric: case RealMaterial.Foam: return SoundFamily.Cloth;
                case RealMaterial.Candy: return SoundFamily.Candy;
                default: throw new System.ArgumentOutOfRangeException(nameof(material), material, "no sound family for this material");
            }
        }

        /// <summary>The sounds of a material, or null without a bank.</summary>
        public static FamilySounds Of(RealMaterial material)
        {
            MaterialSoundBank bank = Bank;
            return bank != null ? bank.Of(FamilyOf(material)) : null;
        }

        /// <summary>
        /// The bank's sounds for something of this material when its preset sounds like something else; null when the preset's
        /// own are right: they are of this family already, or they are yours and not the kit's.
        /// </summary>
        public static FamilySounds Instead(BreakableMaterialProfile profile, RealMaterial material)
        {
            MaterialSoundBank bank = Bank;
            if (bank == null || profile == null) return null;
            FamilySounds real = bank.Of(FamilyOf(material));
            if (real == null) return null;
            if (!profile.HasRecordedHit) return real;
            FamilySounds preset = bank.Owning(profile.hitLayers);
            return preset == null || preset == real ? null : real;
        }

        /// <summary>An electrical thing is a case full of parts: struck as a whole it keeps that sound, whatever the case is made of.</summary>
        internal static bool IsAssembled(BreakableMaterialProfile profile)
        {
            FamilySounds preset = Bank != null && profile != null ? Bank.Owning(profile.hitLayers) : null;
            return preset != null && preset.family == SoundFamily.Electronics;
        }

        /// <summary>A blow on this preset in the terms of another sound, so both are loud at the same blow.</summary>
        internal static float Scaled(float impulse, BreakableMaterialProfile profile, LayeredSound sound)
        {
            float loudAt = profile.HasRecordedHit ? profile.hitLayers.heavyAt : profile.loudImpulse;
            return impulse * sound.heavyAt / Mathf.Max(1e-3f, loudAt);
        }

        /// <summary>
        /// The recorded hit of whatever was touched here: a room surface's own, another item's, or its material's. Null for
        /// things that sound by themselves (cushions, thrown things with a voice) and where nothing is known.
        /// </summary>
        internal static LayeredSound Touched(Collider collider, Vector3 point)
        {
            if (collider == null) return null;
            SoundSurface.Found found = SoundSurface.Of(collider);
            if (found.surface != null && found.surface.hitLayers != null && found.surface.hitLayers.HasClips) return found.surface.hitLayers;
            Breakable breakable = Breakable.Of(collider);
            if (breakable != null)
            {
                FamilySounds real = breakable.SoundsAt(point);
                if (real != null) return real.hit;
                return breakable.profile != null && breakable.profile.HasRecordedHit ? breakable.profile.hitLayers : null;
            }
            if (Bank == null || SoftSurface.Of(collider) != null) return null;
            Rigidbody body = collider.attachedRigidbody;
            if (body != null && body.TryGetComponent(out ThrownSound thrown) && thrown.Voice != null) return null;
            return found.TryMaterial(point, out RealMaterial material) ? Of(material)?.hit : null;
        }

        /// <summary>How hard the thing touched is to the ear. Not what breaks things: that is ImpactSurface.HardnessOf.</summary>
        internal static float HardnessTouched(Collider collider, Vector3 point)
        {
            SoundSurface.Found found = SoundSurface.Of(collider);
            if (found.sound != null) return MaterialTable.Hardness(found.sound.At(point));
            return found.surface != null && collider.attachedRigidbody == null ? found.surface.hardness : ImpactSurface.HardnessOf(collider);
        }

        /// <summary>A part of a broken item coming down.</summary>
        internal struct Landing
        {
            public BreakableMaterialProfile profile;
            public FamilySounds real;   // instead of the preset's; null = the preset's
            public Collider on;
            public Vector3 point;
            public float blow;          // N·s: its mass and speed
            public float size, mass;    // m, kg
            public Transform part;
            public bool promised;       // one of the biggest pieces of its break, for the first time: always heard
        }

        /// <summary>True if this material has anything to play when a piece of it lands.</summary>
        internal static bool CanLand(BreakableMaterialProfile profile, FamilySounds real)
            => real != null || (profile != null && profile.DebrisSet != null && profile.DebrisSet.HasClips);

        /// <summary>
        /// A piece lands: its own material (a clink, or a knock when there is weight in it), and under it what it landed on.
        /// Louder with the blow, lower with the size, duller on a soft floor. Returns true if the piece was heard.
        /// </summary>
        internal static bool Land(in Landing l)
        {
            LayeredSound knock = l.real != null ? l.real.hit : l.profile.hitLayers;
            SoundSet clink = l.real != null && l.real.landing.HasClips ? l.real.landing : l.profile.DebrisSet;
            bool knocks = l.blow >= KnockFrom && knock != null && knock.HasClips;
            SoundSet set;
            float loudness, pitch;
            if (knocks)
            {
                float blow = Scaled(l.blow, l.profile, knock);
                set = knock.Pick(blow, Random.value);
                loudness = SoundChoice.Volume(blow, knock.heavyAt);
                pitch = SoundChoice.SizePitch(l.size, knock.referenceSize, Random.value);
            }
            else
            {
                set = clink;
                loudness = l.profile.DebrisLoudness(l.blow);
                pitch = SoundChoice.SizePitch(l.size, ShardSize, Random.value);
            }
            float hardness = l.on != null ? HardnessTouched(l.on, l.point) : 1f;
            loudness *= Mathf.Lerp(0.45f, 1f, hardness);
            if (l.promised) loudness = Mathf.Max(loudness, BigPieceLoudness);
            if (loudness < Quietest) return false;
            bool heard = ImpactAudio.PlayLanding(set, l.point, loudness, pitch, l.part, l.promised);

            LayeredSound thud = l.profile.hitLayers;
            if (knocks && SoundChoice.HeavyThud(l.mass) && thud.thud != null && thud.thud.HasClips) ImpactAudio.PlayLanding(thud.thud, l.point, loudness, 1f, l.part, false);

            if (l.on == null || l.blow < FloorFrom || Breakable.Of(l.on) != null) return heard; // another item sounds by itself
            LayeredSound floor = Touched(l.on, l.point);
            if (floor == null) return heard;
            SoundChoice.SurfaceMix(l.profile.hardness, hardness, out _, out float share);
            float under = SoundChoice.Volume(l.blow, floor.heavyAt) * share;
            if (under >= Quietest) ImpactAudio.PlayLanding(floor.Pick(l.blow, Random.value), l.point, under, SoundChoice.SizePitch(l.size, floor.referenceSize, Random.value), null, false);
            return heard;
        }
    }
}
