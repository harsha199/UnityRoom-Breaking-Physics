using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
#if RAGEROOM_URP
using UnityEditor.Rendering.Universal.ShaderGUI;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The kit's particle effects and effect materials, built from the textures in Assets/_Project/Art/FX (drawn by
    /// Tools/ContentGen/make_textures.py) into Assets/_Project/Generated/FX. Anything that already exists is left
    /// alone: edit the prefabs freely, or delete one to have it rebuilt by Tools > Rage Room > 1. Setup Project.
    ///
    /// Every effect is a single short burst made of a few layers (glints, shards, chips, dust...), described in one
    /// table below, so a new material's effects are a few lines of data. Only the extinguisher's powder is a stream that runs
    /// for as long as you spray. Budget: no particle collisions and about 40 particles at most per effect, so a dozen can play
    /// at once on a phone. Chips and dust use URP's
    /// Simple Lit particle shader so the neon and the impact flash light them, as they would real debris; glints and
    /// sparks glow by themselves (additive).
    /// </summary>
    internal static class FxContent
    {
        internal const string Folder = RageRoomSetup.Root + "/Generated/FX";
        internal const string TextureFolder = RageRoomSetup.Root + "/Art/FX";

        // ---- Effects (prefabs in Folder) ---------------------------------------------------------------
        internal const string GlassShatter = "FX_GlassShatter";
        internal const string GlassTick = "FX_GlassTick";
        internal const string GlassCrack = "FX_GlassCrack";
        internal const string GlassCrumbs = "FX_GlassCrumbs";
        internal const string CeramicShatter = "FX_CeramicShatter";
        internal const string PorcelainShatter = "FX_PorcelainShatter";
        internal const string CeramicPuff = "FX_CeramicPuff";
        internal const string CeramicCrumbs = "FX_CeramicCrumbs";
        internal const string TerracottaShatter = "FX_TerracottaShatter";
        internal const string ClayPuff = "FX_ClayPuff";
        internal const string ClayCrumbs = "FX_ClayCrumbs";
        internal const string WoodSplinters = "FX_WoodSplinters";
        internal const string WoodPuff = "FX_WoodPuff";
        internal const string WoodCrumbs = "FX_WoodCrumbs";
        internal const string ElectronicsBreak = "FX_ElectronicsBreak";
        internal const string PlasticPuff = "FX_PlasticPuff";
        internal const string PlasticCrumbs = "FX_PlasticCrumbs";
        internal const string Sparks = "FX_Sparks";
        // 4.0 (spec §6.2, §6.3): the new materials, blade cuts, the cooler's leak and the extinguisher.
        internal const string StoneChips = "FX_StoneChips";
        internal const string StoneDust = "FX_StoneDust";
        internal const string JuiceBurst = "FX_JuiceBurst";
        internal const string JuiceSpray = "FX_JuiceSpray";
        internal const string CakeCrumbs = "FX_CakeCrumbs";
        internal const string PaperShreds = "FX_PaperShreds";
        internal const string WaterSplash = "FX_WaterSplash";
        internal const string Powder = "FX_Powder";

        enum Kind { Glints, Shards, Chips, Splinters, Dust, Sawdust, Sparks, Smoke, Droplets, Shreds, Stream }

        /// <summary>Burst: every direction (breaks). Spray: a cone out of the surface along the hit normal (hits).</summary>
        enum Spread { Burst, Spray }

        sealed class Layer
        {
            public readonly Kind kind;
            public readonly int count;
            public readonly Color color, color2;
            public Layer(Kind kind, int count, Color color) : this(kind, count, color, color) { }
            public Layer(Kind kind, int count, Color color, Color color2) { this.kind = kind; this.count = count; this.color = color; this.color2 = color2; }
        }

        sealed class Spec
        {
            public string name;
            public Spread spread;
            public float scale = 1f;          // size and spread of the whole effect
            public bool stream;               // runs until it is stopped: each layer's count is what it gives a second
            public bool unscaledTime;         // keeps moving through hit-stop (sparks: the energy of the blow)
            public Layer[] layers;
        }

        static readonly Color GlassGlint = new Color(0.85f, 0.95f, 1f);
        static readonly Color GlassShard = new Color(0.8f, 0.92f, 1f, 0.6f);
        static readonly Color GlassPowder = new Color(0.95f, 0.97f, 1f, 0.8f);
        static readonly Color CeramicLight = new Color(0.95f, 0.94f, 0.9f), CeramicShade = new Color(0.82f, 0.8f, 0.76f);
        static readonly Color CeramicDust = new Color(0.92f, 0.9f, 0.86f, 0.35f);
        static readonly Color PorcelainDust = new Color(0.95f, 0.95f, 0.93f, 0.45f);
        static readonly Color ClayLight = new Color(0.8f, 0.4f, 0.22f), ClayDark = new Color(0.6f, 0.29f, 0.15f);
        static readonly Color ClayDust = new Color(0.72f, 0.46f, 0.33f, 0.45f);
        static readonly Color PineLight = new Color(0.84f, 0.68f, 0.46f), PineDark = new Color(0.58f, 0.43f, 0.27f);
        static readonly Color Sawdust = new Color(0.86f, 0.72f, 0.52f);
        static readonly Color WoodDust = new Color(0.75f, 0.62f, 0.45f, 0.25f);
        static readonly Color PlasticBeige = new Color(0.82f, 0.78f, 0.68f), PlasticDark = new Color(0.13f, 0.13f, 0.14f);
        static readonly Color PlasticDust = new Color(0.55f, 0.55f, 0.55f, 0.2f);
        static readonly Color BurntSmoke = new Color(0.18f, 0.18f, 0.2f, 0.5f);
        static readonly Color StoneLight = new Color(0.72f, 0.71f, 0.68f), StoneDark = new Color(0.45f, 0.44f, 0.42f);
        static readonly Color StonePowder = new Color(0.7f, 0.69f, 0.66f, 0.45f);
        static readonly Color JuiceRed = new Color(0.78f, 0.12f, 0.18f, 0.9f), JuiceOrange = new Color(0.95f, 0.55f, 0.15f, 0.9f);
        static readonly Color PulpLight = new Color(0.95f, 0.5f, 0.45f), PulpDark = new Color(0.55f, 0.75f, 0.3f);
        static readonly Color Sponge = new Color(0.9f, 0.78f, 0.55f), Cream = new Color(0.98f, 0.95f, 0.88f), Chocolate = new Color(0.35f, 0.2f, 0.12f);
        static readonly Color CardLight = new Color(0.78f, 0.62f, 0.42f), CardDark = new Color(0.6f, 0.45f, 0.28f);
        static readonly Color PaperDust = new Color(0.85f, 0.78f, 0.65f, 0.25f);
        static readonly Color Water = new Color(0.75f, 0.87f, 0.98f, 0.7f);
        static readonly Color WaterMist = new Color(0.85f, 0.92f, 1f, 0.2f);
        static readonly Color ExtinguisherPowder = new Color(1f, 1f, 1f, 0.28f); // its grey is the material's

        static readonly Spec[] Specs =
        {
            new Spec { name = GlassShatter, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Glints, 14, GlassGlint), new Layer(Kind.Shards, 16, GlassShard) } },
            new Spec { name = GlassTick, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Glints, 5, GlassGlint), new Layer(Kind.Shards, 3, GlassShard) } },
            new Spec { name = GlassCrack, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Glints, 8, GlassGlint), new Layer(Kind.Sawdust, 10, GlassPowder) } },
            new Spec { name = GlassCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Shards, 14, GlassShard), new Layer(Kind.Glints, 6, GlassGlint) } },

            new Spec { name = CeramicShatter, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Chips, 18, CeramicLight, CeramicShade), new Layer(Kind.Dust, 5, CeramicDust) } },
            new Spec { name = PorcelainShatter, spread = Spread.Burst, scale = 1.4f, layers = new[] {
                new Layer(Kind.Chips, 24, CeramicLight, CeramicShade), new Layer(Kind.Dust, 8, PorcelainDust) } },
            new Spec { name = CeramicPuff, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Dust, 3, CeramicDust), new Layer(Kind.Chips, 3, CeramicLight, CeramicShade) } },
            new Spec { name = CeramicCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Chips, 14, CeramicLight, CeramicShade) } },

            new Spec { name = TerracottaShatter, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Chips, 18, ClayLight, ClayDark), new Layer(Kind.Dust, 7, ClayDust) } },
            new Spec { name = ClayPuff, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Dust, 4, ClayDust), new Layer(Kind.Chips, 3, ClayLight, ClayDark) } },
            new Spec { name = ClayCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Chips, 14, ClayLight, ClayDark) } },

            new Spec { name = WoodSplinters, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Splinters, 14, PineLight, PineDark), new Layer(Kind.Sawdust, 20, Sawdust), new Layer(Kind.Dust, 3, WoodDust) } },
            new Spec { name = WoodPuff, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Sawdust, 8, Sawdust), new Layer(Kind.Dust, 2, WoodDust) } },
            new Spec { name = WoodCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Splinters, 12, PineLight, PineDark) } },

            new Spec { name = ElectronicsBreak, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Chips, 16, PlasticBeige, PlasticDark), new Layer(Kind.Sparks, 10, Color.white), new Layer(Kind.Smoke, 3, BurntSmoke) } },
            new Spec { name = PlasticPuff, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Chips, 4, PlasticBeige, PlasticDark), new Layer(Kind.Dust, 2, PlasticDust) } },
            new Spec { name = PlasticCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Chips, 12, PlasticBeige, PlasticDark) } },

            new Spec { name = Sparks, spread = Spread.Spray, unscaledTime = true, layers = new[] {
                new Layer(Kind.Sparks, 14, Color.white) } },

            new Spec { name = StoneChips, spread = Spread.Burst, scale = 1.2f, layers = new[] {
                new Layer(Kind.Chips, 20, StoneLight, StoneDark), new Layer(Kind.Dust, 8, StonePowder) } },
            new Spec { name = StoneDust, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Dust, 4, StonePowder), new Layer(Kind.Chips, 4, StoneLight, StoneDark) } },

            new Spec { name = JuiceBurst, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Droplets, 24, JuiceRed, JuiceOrange), new Layer(Kind.Chips, 8, PulpLight, PulpDark) } },
            new Spec { name = JuiceSpray, spread = Spread.Spray, scale = 0.8f, layers = new[] {
                new Layer(Kind.Droplets, 14, JuiceRed, JuiceOrange) } },
            new Spec { name = CakeCrumbs, spread = Spread.Burst, scale = 0.8f, layers = new[] {
                new Layer(Kind.Sawdust, 16, Sponge, Cream), new Layer(Kind.Chips, 6, Sponge, Chocolate) } },

            new Spec { name = PaperShreds, spread = Spread.Burst, layers = new[] {
                new Layer(Kind.Shreds, 18, CardLight, CardDark), new Layer(Kind.Dust, 3, PaperDust) } },

            new Spec { name = WaterSplash, spread = Spread.Spray, layers = new[] {
                new Layer(Kind.Droplets, 20, Water), new Layer(Kind.Dust, 3, WaterMist) } },
            new Spec { name = Powder, spread = Spread.Spray, stream = true, layers = new[] {
                new Layer(Kind.Stream, 44, ExtinguisherPowder) } },
        };

        /// <summary>Names of every effect the kit generates.</summary>
        internal static IEnumerable<string> EffectNames
        {
            get { foreach (Spec spec in Specs) yield return spec.name; }
        }

        /// <summary>Builds any missing effect prefabs and materials. Returns how many prefabs were created.</summary>
        internal static int EnsureEffects()
        {
            int created = 0;
            foreach (Spec spec in Specs)
                if (Effect(spec.name, out bool made) != null && made) created++;
            return created;
        }

        /// <summary>The named effect prefab, built if it doesn't exist yet. Null if the name is unknown.</summary>
        internal static ParticleSystem Effect(string name) => Effect(name, out _);

        static ParticleSystem Effect(string name, out bool created)
        {
            created = false;
            string path = $"{Folder}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<ParticleSystem>(path);
            if (existing != null) return existing;

            Spec spec = null;
            foreach (Spec s in Specs)
                if (s.name == name) spec = s;
            if (spec == null) return null;

            RageRoomSetup.EnsureFolder(Folder);
            var root = new GameObject(name);
            float longest = 0f;
            for (int i = 0; i < spec.layers.Length; i++)
            {
                GameObject host = root;
                if (i > 0)
                {
                    host = new GameObject(spec.layers[i].kind.ToString());
                    host.transform.SetParent(root.transform, false);
                }
                longest = Mathf.Max(longest, BuildLayer(host.AddComponent<ParticleSystem>(), spec, spec.layers[i]));
            }

            // The pool takes an effect back when the root system stops, so the root must outlast every layer's particles.
            ParticleSystem.MainModule rootMain = root.GetComponent<ParticleSystem>().main;
            rootMain.duration = longest + 0.05f;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            created = prefab != null;
            return prefab != null ? prefab.GetComponent<ParticleSystem>() : null;
        }

        /// <summary>Sets up one layer of an effect. Returns its longest particle lifetime (seconds).</summary>
        static float BuildLayer(ParticleSystem system, Spec spec, Layer layer)
        {
            float s = spec.scale;
            Vector2 life, speed, size;
            float gravity = 1f, drag = 0f, spin = 0f;
            Material material;
            var render = ParticleSystemRenderMode.Billboard;
            float lengthScale = 2f, velocityScale = 0f;
            AnimationCurve sizeCurve = null;
            Gradient fade = Fade(layer.color.a, 0.75f);
            bool randomRoll = true;

            switch (layer.kind)
            {
                case Kind.Glints: // sharp twinkles of light off flying glass
                    life = new Vector2(0.18f, 0.45f); speed = new Vector2(1.2f, 3.5f); size = new Vector2(0.03f, 0.07f);
                    gravity = 0.5f; spin = 90f; material = GlintMaterial();
                    sizeCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.1f, 1f), new Keyframe(0.5f, 0.6f), new Keyframe(1f, 0f));
                    break;
                case Kind.Shards: // thin glass slivers, tumbling
                    life = new Vector2(0.35f, 0.7f); speed = new Vector2(1f, 3f); size = new Vector2(0.008f, 0.022f);
                    spin = 720f; material = ChipMaterial();
                    break;
                case Kind.Chips: // ceramic, clay and plastic fragments
                    life = new Vector2(0.4f, 0.8f); speed = new Vector2(1f, 3f); size = new Vector2(0.012f, 0.03f);
                    spin = 540f; material = ChipMaterial();
                    break;
                case Kind.Splinters: // long thin wood, stretched along their flight
                    life = new Vector2(0.4f, 0.8f); speed = new Vector2(1.5f, 4f); size = new Vector2(0.008f, 0.02f);
                    material = ChipMaterial(); render = ParticleSystemRenderMode.Stretch; lengthScale = 3f; randomRoll = false;
                    break;
                case Kind.Dust: // a puff that billows out, slows fast and hangs
                    life = new Vector2(0.6f, 1.1f); speed = new Vector2(0.3f, 1f); size = new Vector2(0.12f, 0.22f);
                    gravity = -0.02f; drag = 3f; spin = 20f; material = DustMaterial();
                    sizeCurve = AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f);
                    fade = Puff(layer.color.a);
                    break;
                case Kind.Sawdust: // fine crumbs and powder
                    life = new Vector2(0.5f, 1f); speed = new Vector2(0.4f, 1.5f); size = new Vector2(0.006f, 0.014f);
                    gravity = 0.35f; drag = 2f; material = CrumbMaterial(); randomRoll = false;
                    break;
                case Kind.Sparks: // white-hot streaks cooling to red
                    life = new Vector2(0.12f, 0.35f); speed = new Vector2(2.5f, 6f); size = new Vector2(0.012f, 0.022f);
                    gravity = 1.2f; material = SparkMaterial(); randomRoll = false;
                    render = ParticleSystemRenderMode.Stretch; lengthScale = 1.2f; velocityScale = 0.025f;
                    sizeCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.3f);
                    fade = Hot();
                    break;
                case Kind.Droplets: // juice and water: wet, glossy, stretched along their flight, falling fast
                    life = new Vector2(0.3f, 0.65f); speed = new Vector2(1.2f, 3.5f); size = new Vector2(0.006f, 0.016f);
                    gravity = 1f; material = ChipMaterial(); randomRoll = false;
                    render = ParticleSystemRenderMode.Stretch; lengthScale = 1.5f; velocityScale = 0.02f;
                    sizeCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.6f);
                    break;
                case Kind.Shreds: // flat scraps of paper and cardboard that flutter down
                    life = new Vector2(0.7f, 1.3f); speed = new Vector2(0.8f, 2.5f); size = new Vector2(0.014f, 0.034f);
                    gravity = 0.3f; drag = 2.5f; spin = 360f; material = ChipMaterial();
                    break;
                case Kind.Stream: // powder under pressure: narrow and fast from the nozzle, a cloud where it slows down
                    life = new Vector2(0.6f, 0.9f); speed = new Vector2(5.5f, 8f); size = new Vector2(0.65f, 1.1f);
                    gravity = 0.02f; drag = 1.5f; spin = 40f; material = PowderMaterial();
                    sizeCurve = new AnimationCurve(new Keyframe(0f, 0.16f), new Keyframe(0.4f, 0.62f), new Keyframe(1f, 1.35f));
                    fade = Puff(layer.color.a);
                    break;
                default: // Kind.Smoke: slow, dark, rising
                    life = new Vector2(1f, 1.6f); speed = new Vector2(0.15f, 0.5f); size = new Vector2(0.15f, 0.3f);
                    gravity = -0.08f; drag = 1.5f; spin = 15f; material = DustMaterial();
                    sizeCurve = AnimationCurve.EaseInOut(0f, 0.6f, 1f, 2.2f);
                    fade = Puff(layer.color.a);
                    break;
            }

            ParticleSystem.MainModule main = system.main;
            main.duration = life.y;
            main.loop = spec.stream;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x * Mathf.Sqrt(s), speed.y * Mathf.Sqrt(s));
            main.startSize = new ParticleSystem.MinMaxCurve(size.x * s, size.y * s);
            main.startRotation = randomRoll ? new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI) : new ParticleSystem.MinMaxCurve(0f);
            Color opaque = layer.color, opaque2 = layer.color2;
            opaque.a = opaque2.a = 1f; // opacity comes from the fade over the particle's life
            main.startColor = opaque == opaque2 ? new ParticleSystem.MinMaxGradient(opaque) : new ParticleSystem.MinMaxGradient(opaque, opaque2);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // particles stay where they were thrown
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;     // scale the prefab to scale the whole effect
            main.maxParticles = spec.stream ? Mathf.CeilToInt(layer.count * life.y) : layer.count;
            main.useUnscaledTime = spec.unscaledTime;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = spec.stream ? layer.count : 0f;
            emission.SetBursts(spec.stream ? new ParticleSystem.Burst[0]
                : new[] { new ParticleSystem.Burst(0f, (short)Mathf.CeilToInt(layer.count * 0.75f), (short)layer.count) });

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            if (spec.spread == Spread.Burst)
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.04f * s;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Cone; // opens along +Z: effects are played facing out of the surface
                shape.angle = layer.kind == Kind.Stream ? 11f : layer.kind == Kind.Sparks ? 40f : 35f;
                shape.radius = 0.015f * s;
            }

            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            if (sizeCurve != null)
            {
                ParticleSystem.SizeOverLifetimeModule sizeOverLife = system.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
            }

            if (spin > 0f)
            {
                ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
                rotation.enabled = true;
                rotation.z = new ParticleSystem.MinMaxCurve(-spin * Mathf.Deg2Rad, spin * Mathf.Deg2Rad);
            }

            if (drag > 0f)
            {
                ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.drag = drag;
                limit.multiplyDragByParticleSize = false;
                limit.multiplyDragByParticleVelocity = false;
            }

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = render;
            renderer.lengthScale = lengthScale;
            renderer.velocityScale = velocityScale;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return life.y;
        }

        /// <summary>Full opacity (times alpha), fading out over the last part of the particle's life.</summary>
        static Gradient Fade(float alpha, float holdUntil)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha, holdUntil), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        /// <summary>Dust and smoke: quick fade in (no popping), long fade out.</summary>
        static Gradient Puff(float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.1f), new GradientAlphaKey(alpha * 0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        /// <summary>Sparks: white-hot, through yellow and orange, to a dying red.</summary>
        static Gradient Hot()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.97f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.78f, 0.3f), 0.25f),
                    new GradientColorKey(new Color(1f, 0.42f, 0.1f), 0.6f), new GradientColorKey(new Color(0.7f, 0.12f, 0.04f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        // ---- Materials ---------------------------------------------------------------------------------

        /// <summary>Soft additive streak for weapon swing trails.</summary>
        internal static Material TrailMaterial() => UnlitMaterial("FX_SwingTrail", true, "FX_Trail");

        /// <summary>Additive four-point star: glass glints, and the hit star of the impact flash.</summary>
        internal static Material GlintMaterial() => UnlitMaterial("FX_Glint", true, "FX_Glint");

        const string VisorFolder = "Assets/_Project/Art/Visor";

        /// <summary>
        /// The material that bends the view behind each visor item: RageRoom/VisorDrop. Null if its shader isn't in the project
        /// (it is in the kit), in which case the visor uses its plain sprites.
        /// </summary>
        internal static Material VisorDropMaterial()
        {
            string path = $"{Folder}/FX_VisorDrop.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Shader shader = Shader.Find("RageRoom/VisorDrop");
            if (shader == null) return null;
            RageRoomSetup.EnsureFolder(Folder);
            var material = new Material(shader) { name = "FX_VisorDrop" };
            material.SetFloat("_Refraction", 0.02f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// One of the visor's shape textures ("Drop", "Shard", ...): its alpha mask, or its normal map, with the import settings
        /// each needs. Null if it is missing (the visor then draws plain squares, and the first miss is warned about).
        /// </summary>
        internal static Texture2D VisorTexture(string shape, bool normal)
        {
            string path = $"{VisorFolder}/Visor_{shape}_{(normal ? "Normal" : "Mask")}.png";
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                bool wrong = importer.wrapMode != TextureWrapMode.Clamp
                    || (normal ? importer.textureType != TextureImporterType.NormalMap : !importer.alphaIsTransparency);
                if (wrong)
                {
                    if (normal) importer.textureType = TextureImporterType.NormalMap;
                    else importer.alphaIsTransparency = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.SaveAndReimport();
                }
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) WarnOnce(path);
            return texture;
        }

        /// <summary>Alpha-blended unlit sprite for the things that stick to the safety visor (spec §6.14).</summary>
        internal static Material VisorMaterial() => UnlitMaterial("FX_Visor", false, "FX_SoftDot");

        static Material SparkMaterial() => UnlitMaterial("FX_Spark", true, "FX_SoftDot");
        static Material ChipMaterial() => LitMaterial("FX_Chip", "FX_Chip", 0.6f, true);
        static Material DustMaterial() => LitMaterial("FX_Dust", "FX_Smoke", 0f, false);
        static Material CrumbMaterial() => LitMaterial("FX_Crumb", "FX_SoftDot", 0.2f, false);

        /// <summary>
        /// The extinguisher's powder. A thick white cloud lit like the dust is blinding in the wooden room's sun and nearly black
        /// between the neon's baked lights, so it is unlit: a pale grey that shows in both and never blooms.
        /// </summary>
        static Material PowderMaterial() => UnlitMaterial("FX_Powder", false, "FX_Smoke", new Color(0.58f, 0.58f, 0.6f));

        /// <summary>
        /// Dust hanging in the air of the room: lit by the room's lights and added on top of what's behind, so a mote
        /// shows only where light falls on it (a glint in the neon, nothing in the dark).
        /// </summary>
        internal static Material MoteMaterial() => LitMaterial("FX_Mote", "FX_SoftDot", 0f, false, additive: true);

        /// <summary>
        /// A URP "Particles/Unlit" material, transparent: additive (glows, sparks, trails) or alpha-blended. Keywords and
        /// blend states are set up exactly as the material Inspector would.
        /// </summary>
        static Material UnlitMaterial(string name, bool additive, string texture, Color? tint = null)
            => ParticleMaterial(name, "Universal Render Pipeline/Particles/Unlit", additive, texture, material =>
            {
                if (tint.HasValue) material.SetColor("_BaseColor", tint.Value);
#if RAGEROOM_URP
                BaseShaderGUI.SetMaterialKeywords(material, null, ParticleGUI.SetMaterialKeywords);
#endif
            });

        /// <summary>
        /// A URP "Particles/Simple Lit" material: debris that the room's lights (and the flash) light up. Alpha-blended,
        /// or additive for things that are only seen where light catches them.
        /// </summary>
        static Material LitMaterial(string name, string texture, float smoothness, bool highlights, bool additive = false)
            => ParticleMaterial(name, "Universal Render Pipeline/Particles/Simple Lit", additive, texture, material =>
            {
                material.SetFloat("_Smoothness", smoothness);
                material.SetFloat("_SpecularHighlights", highlights ? 1f : 0f);
                material.SetColor("_SpecColor", new Color(0.5f, 0.5f, 0.5f));
#if RAGEROOM_URP
                BaseShaderGUI.SetMaterialKeywords(material, SimpleLitGUI.SetMaterialKeywords, ParticleGUI.SetMaterialKeywords);
#endif
            });

        static Material ParticleMaterial(string name, string shaderName, bool additive, string textureName, System.Action<Material> setUp)
        {
            string path = $"{Folder}/{name}.mat";
            Texture2D texture = Texture(textureName);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                // Created before the textures were in the project: give it its texture now (and nothing else).
                if (texture != null && existing.HasProperty("_BaseMap") && existing.GetTexture("_BaseMap") == null)
                {
                    existing.SetTexture("_BaseMap", texture);
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            Shader shader = Shader.Find(shaderName);
            bool urp = shader != null;
            if (!urp) shader = Shader.Find("Sprites/Default"); // not a URP project: plain alpha blending
            if (shader == null) return null;

            RageRoomSetup.EnsureFolder(Folder);
            var material = new Material(shader) { name = name };
            if (urp)
            {
                material.SetFloat("_Surface", 1f);                  // Transparent
                material.SetFloat("_Blend", additive ? 2f : 0f);    // BaseShaderGUI.BlendMode: Additive or Alpha
                material.SetColor("_BaseColor", Color.white);       // particles bring their own colour
                if (texture != null) material.SetTexture("_BaseMap", texture);
                setUp(material);
            }
            else
            {
                material.mainTexture = texture;
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// One of the kit's particle textures, with the import settings particles need: Alpha Is Transparency (no dark
        /// fringes where the shape fades out) and Clamp (no edge of the next tile bleeding in). Null if it's missing.
        /// </summary>
        internal static Texture2D Texture(string name)
        {
            string path = $"{TextureFolder}/{name}.png";
            if (AssetImporter.GetAtPath(path) is TextureImporter importer
                && (!importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp))
            {
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) WarnOnce(path);
            return texture;
        }

        static readonly HashSet<string> s_warned = new HashSet<string>();

        static void WarnOnce(string path)
        {
            if (s_warned.Add(path))
                Debug.LogWarning($"Rage Room: the effect texture {path} is missing, so effects using it will draw as plain squares. " +
                                 "Copy the kit's Assets/_Project/Art folder into your project, or run Tools/ContentGen/make_textures.py.");
        }
    }
}
