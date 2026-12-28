using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Tuned starting presets for every item category in the rage room brief. The numbers are physically
    /// motivated (see Docs/DESTRUCTION_SYSTEM.md); tune them in the Inspector once you can feel them in play.
    /// Existing assets are never overwritten, so your tuning is safe if you run Setup again.
    /// </summary>
    internal static class DefaultContent
    {
        internal const string ProfilesFolder = RageRoomSetup.Root + "/ScriptableObjects/Materials";
        internal const string PhysicsFolder = RageRoomSetup.Root + "/ScriptableObjects/Physics";
        internal const string FeelFolder = RageRoomSetup.Root + "/ScriptableObjects/Feel";
        internal const string FeelProfilePath = FeelFolder + "/Feel.asset";

        internal const string Glass = "Glass";                     // bottles, jars, drinking glasses, vases, mirrors
        internal const string Ceramic = "Ceramic";                 // dinner plates, mugs, teacups, figurines, gnomes
        internal const string PorcelainHeavy = "Porcelain_Heavy";  // toilets and sinks: sledgehammer territory
        internal const string WoodLight = "Wood_Light";            // pine crates, pallets, acoustic guitars
        internal const string WoodHeavy = "Wood_Heavy";            // chairs, stools, desks, hollow-core doors
        internal const string Electronics = "Electronics";         // printers, keyboards, monitor shells, phones, clocks
        internal const string Terracotta = "Terracotta";           // unglazed clay flower pots
        internal const string LaminatedGlass = "Laminated_Glass";  // car windshields: spiderweb, never shatter
        internal const string SheetMetal = "Sheet_Metal";          // car panels: a blow spreads over the whole sheet and tears it off its mounts
        internal const string TemperedGlass = "Tempered_Glass";    // car side and rear windows: bursts all at once into small cubes
        internal const string Metal = "Metal";                     // trash cans: the lid and handles come off; clangs and sparks
        internal const string Stone = "Stone";                     // marble busts, concrete blocks, stone weapons
        internal const string Food = "Food";                       // fruit, watermelons, pumpkins, cakes
        internal const string Plastic = "Plastic";                 // ABS and HDPE: buckets, toys, crates, bottles
        internal const string Cardboard = "Cardboard";             // boxes, paper
        internal const string Polycarbonate = "Polycarbonate";     // the water cooler's bottle: cracks and leaks, never shatters
        internal const string PapierMache = "PapierMache";         // the piñata: tough, it cracks a little with each blow and a blade slits it

        internal const string RubberMat = "Rubber_Mat";
        internal const string Steel = "Steel";

        sealed class Preset
        {
            public string name;
            public BreakMode mode = BreakMode.Shatter;
            public float threshold;
            public float integrity;
            public float hardness;
            public float restitution;
            public float transfer = 0.7f;
            public float spread = 0.35f;
            public float scatter = 1.5f;
            public float tumble = 10f;
            public float splash = 0.3f;
            public float absorb = 0.3f;
            public float small = 0.004f;
            public float loud = 10f;
            public float debrisLoud = 0.3f;
            public float friction = 0.45f;
            public float bounce = 0.05f;

            // Glue (spec §6.2): bond strength (N·s per m² of shared face), load falloff λ (m), crack share.
            public float strength = 1e4f;
            public float falloff = 0.04f;
            public float crack = 0.3f;
            /// <summary>Crack arrest (BreakableMaterialProfile.crackArrest): brittle ceramics and glass near 1.</summary>
            public float arrest;
            public float noEffect = 0.1f; // loads under this share of a bond's capacity do nothing
            // Heavy blows (BreakableMaterialProfile.wearImpulse/wearBreakImpulse) and car glass.
            public float wearFrom = 6f, wearBreak, wearInner = 0.75f, burst, hole = 0.2f, heavy = 25f;
            public int givesWay;
            public float joint = 0.6f; // bonds between chunks (a chair's joints, a lid's seam) take this share of the strength
            public float cut = float.PositiveInfinity; // blade cut resistance (J/m², spec §6.3); infinity = blades can't cut it
            public RealMaterial material = RealMaterial.Porcelain;

            // Content, filled into empty slots (see FillPresetContent).
            public string breakSound, hitSound, debrisSound;
            public float breakPitch = 1f, hitPitch = 1f, debrisPitch = 1f;
            public string breakFx, hitFx, crumbsFx, cutFx; // cutFx: where a blade cuts through (spec §6.3); only for cuttable presets
            public Color flash;
        }

        /// <summary>
        /// Which round of kit content (sounds, effects, flash colours) Setup has given the presets and the feel profile.
        /// Each asset gets a round once: after that, a slot you emptied on purpose stays empty. A future kit version that
        /// adds content raises this number.
        /// </summary>
        internal const int ContentVersion = 2; // 2: 4.0's cut effects and the Stone, Food, Plastic, Cardboard and Polycarbonate presets

        /// <summary>Which round of glue values Setup gives the presets (see <see cref="FillGlue"/>).</summary>
        internal const int GlueVersion = 4; // 2: glue calibrated against the §6.13 cases in Bullet (Task 7.2, tests X03–X11); 3: crack arrest for glass and ceramics; 4: heavy blows wear, car glass gives way

        // threshold/integrity are impulses in Ns. Reference hits, measured by playing the test room in a simulator:
        // full bat swing on a 0.5 kg bottle ~4.4 Ns, a quick tap ~1.1 Ns (tips it over); on a 35 kg toilet (braced by the floor) a
        // bat delivers ~38 Ns, softened to ~30 by wood-on-porcelain (no damage); a sledgehammer ~70 Ns (2 blows).
        static readonly Preset[] Presets =
        {
            // Glue: X03-X09 against Bullet (window ~6,250-9,750 with C01, B01, J06; 7,800 near its geometric middle);
            // λ ≤ 0.3 so D06's near pieces fly faster.
            new Preset { name = Glass, falloff = 0.3f, crack = 0.8f, arrest = 1f, material = RealMaterial.Glass, strength = 7800f, noEffect = 0.8f, splash = 0.45f, threshold = 1.5f, integrity = 0.3f, hardness = 0.9f, restitution = 0.1f,
                transfer = 0.75f, spread = 0.3f, scatter = 2f, tumble = 14f, absorb = 0.15f, loud = 8f, debrisLoud = 0.25f,
                friction = 0.35f, bounce = 0.05f,
                breakSound = "Glass_Break", hitSound = "Glass_Hit", debrisSound = "Glass_Debris", debrisPitch = 1.04f,
                breakFx = FxContent.GlassShatter, hitFx = FxContent.GlassTick, crumbsFx = FxContent.GlassCrumbs, flash = new Color(0.75f, 0.9f, 1f) },
            // Tempered (toughened) glass: as Glass, but its stored stress runs every crack right through (no arrest): one
            // blow hard enough to break it bursts the whole pane into small cubes.
            new Preset { name = TemperedGlass, burst = 4f, falloff = 0.3f, crack = 0.8f, arrest = 0f, material = RealMaterial.Glass, strength = 7800f, noEffect = 0.8f, splash = 0.45f, threshold = 1.5f, integrity = 0.3f, hardness = 0.9f, restitution = 0.1f,
                transfer = 0.75f, spread = 0.3f, scatter = 2f, tumble = 14f, absorb = 0.15f, loud = 8f, debrisLoud = 0.25f,
                friction = 0.35f, bounce = 0.05f,
                breakSound = "Glass_Break", hitSound = "Glass_Hit", debrisSound = "Glass_Debris", debrisPitch = 1.04f,
                breakFx = FxContent.GlassShatter, hitFx = FxContent.GlassTick, crumbsFx = FxContent.GlassCrumbs, flash = new Color(0.75f, 0.9f, 1f) },
            // Glue: X05-X07 against Bullet with C03 (window ~2,150-5,500; 3,400 near its geometric middle), K07, C05.
            new Preset { name = Ceramic, falloff = 0.15f, crack = 0.5f, arrest = 1f, material = RealMaterial.Porcelain, strength = 3400f, noEffect = 0.7f, splash = 0.4f, threshold = 2.5f, integrity = 1f, hardness = 0.85f, restitution = 0.1f,
                transfer = 0.7f, spread = 0.35f, scatter = 1.6f, tumble = 12f, absorb = 0.3f, loud = 10f, debrisLoud = 0.4f,
                friction = 0.45f, bounce = 0.06f,
                breakSound = "Ceramic_Break", hitSound = "Ceramic_Hit", debrisSound = "Ceramic_Debris",
                breakFx = FxContent.CeramicShatter, hitFx = FxContent.CeramicPuff, crumbsFx = FxContent.CeramicCrumbs, flash = new Color(1f, 0.96f, 0.9f) },
            // Glue: B02 and J16 (a bat breaks no bond from 3,500 up; the sledgehammer takes 2-3 blows only near 6,000, as
            // the toilet slides away between blows: a narrow window, kept because Milestone 11 removes the stand-in toilet).
            new Preset { name = PorcelainHeavy, falloff = 0.3f, crack = 0.6f, material = RealMaterial.Porcelain, strength = 6000f, noEffect = 0.3f, splash = 0.2f, threshold = 36f, integrity = 45f, hardness = 0.95f, restitution = 0.05f,
                transfer = 0.6f, spread = 0.5f, scatter = 0.8f, tumble = 4f, absorb = 0.7f, small = 0.002f, loud = 60f, debrisLoud = 3f,
                friction = 0.45f, bounce = 0.04f,
                breakSound = "Porcelain_Break", hitSound = "Porcelain_Hit", debrisSound = "Ceramic_Debris", debrisPitch = 0.88f,
                breakFx = FxContent.PorcelainShatter, hitFx = FxContent.CeramicPuff, crumbsFx = FxContent.CeramicCrumbs, flash = new Color(0.92f, 0.96f, 1f) },
            // Glue: no X case of its own; follows heavy wood, keeping pine at three quarters of oak.
            new Preset { name = WoodLight, wearFrom = 5f, wearBreak = 22f, cut = 60000f, falloff = 0.03f, crack = 0.2f, material = RealMaterial.Pine, strength = 75000f, joint = 0.3f, noEffect = 0.3f, splash = 0.15f, threshold = 8f, integrity = 12f, hardness = 0.6f, restitution = 0.2f,
                transfer = 0.6f, spread = 0.5f, scatter = 0.9f, tumble = 6f, absorb = 0.6f, small = 0.003f, loud = 25f, debrisLoud = 1f,
                friction = 0.55f, bounce = 0.1f,
                breakSound = "Wood_Break", hitSound = "Wood_Hit", debrisSound = "Wood_Debris", breakPitch = 1.06f, hitPitch = 1.08f, debrisPitch = 1.08f,
                breakFx = FxContent.WoodSplinters, hitFx = FxContent.WoodPuff, crumbsFx = FxContent.WoodCrumbs, cutFx = FxContent.WoodCrumbs, flash = new Color(1f, 0.72f, 0.4f) },
            // Glue: X17 (dining chair), with joints at 0.3 of the strength: bat blows snap joints and no wood inside a part,
            // and a stone at 15 m/s breaks nothing, from 70,000 to 97,000 and again from 110,000 to 140,000 (at 98,000-108,000
            // the first swing falls just short and the second breaks a joint and an inner bond together); an axe cuts a leg and
            // a katana sticks in the seat. 85,000 is the middle of the lower window.
            new Preset { name = WoodHeavy, wearFrom = 7f, wearBreak = 36f, wearInner = 0.6f, cut = 100000f, falloff = 0.03f, crack = 0.2f, material = RealMaterial.Oak, strength = 85000f, joint = 0.3f, noEffect = 0.3f, splash = 0.1f, threshold = 14f, integrity = 30f, hardness = 0.65f, restitution = 0.2f,
                transfer = 0.55f, spread = 0.55f, scatter = 0.6f, tumble = 4f, absorb = 0.75f, small = 0.002f, loud = 35f, debrisLoud = 1.5f,
                friction = 0.6f, bounce = 0.08f,
                breakSound = "Wood_Break", hitSound = "Wood_Hit", debrisSound = "Wood_Debris", breakPitch = 0.9f, hitPitch = 0.9f, debrisPitch = 0.92f,
                breakFx = FxContent.WoodSplinters, hitFx = FxContent.WoodPuff, crumbsFx = FxContent.WoodCrumbs, cutFx = FxContent.WoodCrumbs, flash = new Color(1f, 0.65f, 0.35f) },
            // Glue: X19 (monitor, level swings): the bat breaks the screen (glass bonds at 0.3) and no casing bond, the katana
            // breaks the screen without cutting, and a stone cracks the screen, from about 3,000 to 7,000. B07: λ 0.1, so enough
            // of a bat's blow reaches a keyboard's keys for them to fly.
            new Preset { name = Electronics, wearFrom = 6f, wearBreak = 30f, falloff = 0.1f, crack = 0.3f, material = RealMaterial.Electronics, strength = 4500f, noEffect = 0.3f, splash = 0.2f, threshold = 6f, integrity = 25f, hardness = 0.7f, restitution = 0.25f,
                transfer = 0.65f, spread = 0.45f, scatter = 1.2f, tumble = 8f, absorb = 0.5f, small = 0.003f, loud = 25f, debrisLoud = 0.8f,
                friction = 0.45f, bounce = 0.15f,
                breakSound = "Plastic_Break", hitSound = "Plastic_Hit", debrisSound = "Plastic_Debris",
                breakFx = FxContent.ElectronicsBreak, hitFx = FxContent.PlasticPuff, crumbsFx = FxContent.PlasticCrumbs, flash = new Color(0.45f, 0.75f, 1f) },
            // Glue: the plan's starting values; the pot passes the C tests with them (7.2 retunes on real graphs).
            new Preset { name = Terracotta, falloff = 0.05f, crack = 0.35f, material = RealMaterial.Terracotta, strength = 3600f, noEffect = 0.6f, splash = 0.35f, threshold = 2f, integrity = 1f, hardness = 0.6f, restitution = 0.05f,
                transfer = 0.7f, spread = 0.35f, scatter = 1.2f, tumble = 9f, absorb = 0.25f, loud = 10f, debrisLoud = 0.4f,
                friction = 0.65f, bounce = 0.03f,
                breakSound = "Terracotta_Break", hitSound = "Terracotta_Hit", debrisSound = "Ceramic_Debris", debrisPitch = 0.86f,
                breakFx = FxContent.TerracottaShatter, hitFx = FxContent.ClayPuff, crumbsFx = FxContent.ClayCrumbs, flash = new Color(1f, 0.6f, 0.35f) },
            // Glue: as Glass; B04 (it spiderwebs and never shatters).
            new Preset { name = LaminatedGlass, wearFrom = 8f, givesWay = 8, falloff = 0.3f, crack = 0.8f, material = RealMaterial.Glass, strength = 7800f, noEffect = 0.8f, splash = 0.0f, mode = BreakMode.CrackOnly, threshold = 4f, integrity = 40f, hardness = 0.9f,
                restitution = 0.1f, transfer = 0f, scatter = 0f, tumble = 0f, absorb = 0.6f, small = 0f, loud = 20f, debrisLoud = 0.5f,
                friction = 0.4f, bounce = 0.05f,
                breakSound = "Laminated_Crack", hitSound = "Glass_Hit", debrisSound = "Glass_Debris", hitPitch = 0.82f,
                breakFx = FxContent.GlassCrack, hitFx = FxContent.GlassTick, flash = new Color(0.75f, 0.9f, 1f) },
            // Thin steel doesn't shatter: a hard enough blow knocks the lid and handles off. A tap does nothing. Estimated (not
            // measured): 2-3 full bat swings or one sledgehammer blow on a 5 kg bin. Same clang as the steel wall, lower when it gives.
            // Steel never crumbles, so even a small handle or rivet flies off as a solid piece (no cut-off, no crumbs).
            // Glue: X18 (trash can): a stone at 15 m/s breaks nothing from about 40,000 up; one sledgehammer blow knocks a
            // part off at least to 120,000. A wooden bat is much softer than steel (hardness factor 0.47) and only dents it.
            new Preset { name = Metal, wearFrom = 5f, wearBreak = 40f, falloff = 0.03f, crack = 0.1f, material = RealMaterial.Steel, strength = 80000f, noEffect = 0.3f, splash = 0.1f, threshold = 6f, integrity = 12f, hardness = 0.95f, restitution = 0.3f,
                transfer = 0.6f, spread = 0.6f, scatter = 0.8f, tumble = 5f, absorb = 0.5f, small = 0f, loud = 30f, debrisLoud = 1.5f,
                friction = 0.4f, bounce = 0.2f,
                breakSound = "Metal_Clang", hitSound = "Metal_Clang", debrisSound = "Metal_ToolHit", breakPitch = 0.8f, hitPitch = 1.05f, debrisPitch = 1.15f,
                breakFx = FxContent.Sparks, hitFx = FxContent.Sparks, flash = new Color(1f, 0.8f, 0.55f) },
            // Pressed steel sheet: the panel carries a blow to its edges (λ 0.45 m), where its spot welds and hinges give.
            new Preset { name = SheetMetal, wearFrom = 5f, wearBreak = 40f, falloff = 0.45f, crack = 0.1f, material = RealMaterial.Steel, strength = 80000f, noEffect = 0.1f, splash = 0.1f, threshold = 6f, integrity = 12f, hardness = 0.95f, restitution = 0.3f,
                transfer = 0.6f, spread = 0.6f, scatter = 0.8f, tumble = 5f, absorb = 0.5f, small = 0f, loud = 30f, debrisLoud = 1.5f,
                friction = 0.4f, bounce = 0.2f,
                breakSound = "Metal_Clang", hitSound = "Metal_Clang", debrisSound = "Metal_ToolHit", breakPitch = 0.8f, hitPitch = 1.05f, debrisPitch = 1.15f,
                breakFx = FxContent.Sparks, hitFx = FxContent.Sparks, flash = new Color(1f, 0.8f, 0.55f) },

            // 4.0's materials (spec §6.2). Glue: starting values in line with the presets above (crack shares from §6.2's
            // table; 7.2 retunes on real graphs). Sounds: the nearest 3.2 set, re-pitched, until Milestone 9 records real ones.
            // Stone: a marble bust or a concrete block needs the sledgehammer; it breaks into chips and dust, and no blade cuts it.
            // Glue: X16 (marble bust): the sledgehammer breaks it in 2-3 blows from about 2,850 to 4,850 with λ 0.3 m
            // (at 0.12 m there is no window: one blow shatters it, or blows only chip it).
            new Preset { name = Stone, falloff = 0.3f, crack = 0.3f, material = RealMaterial.Sandstone, strength = 3700f, noEffect = 0.5f, splash = 0.2f, threshold = 20f, integrity = 25f, hardness = 0.95f, restitution = 0.05f,
                transfer = 0.6f, spread = 0.5f, scatter = 0.9f, tumble = 5f, absorb = 0.65f, small = 0.003f, loud = 45f, debrisLoud = 2f,
                friction = 0.6f, bounce = 0.04f,
                breakSound = "Terracotta_Break", hitSound = "Porcelain_Hit", debrisSound = "Ceramic_Debris", breakPitch = 0.72f, hitPitch = 0.8f, debrisPitch = 0.75f,
                breakFx = FxContent.StoneChips, hitFx = FxContent.StoneDust, crumbsFx = FxContent.StoneDust, flash = new Color(0.88f, 0.88f, 0.92f) },
            // Food: soft and wet: splits easily, soaks up the blow, barely bounces. One cut value for all food (§6.3's fruit);
            // a cake's crumbs come from its manifest (ItemBuilder).
            // Glue: X10/X11 (the watermelon, rebuilt within the 2k-triangle cut budget): a 1 m drop cracks it, a 2 m drop
            // splits it and a bat cracks it open from 950 to 1,200 with λ 0.18 m (no window at 0.08 m on the rebuilt melon).
            new Preset { name = Food, cut = 1500f, falloff = 0.18f, crack = 0f, material = RealMaterial.Fruit, strength = 1070f, noEffect = 0.2f, splash = 0.5f, threshold = 3f, integrity = 2f, hardness = 0.2f, restitution = 0.02f,
                transfer = 0.7f, spread = 0.4f, scatter = 1.2f, tumble = 6f, absorb = 0.8f, small = 0.004f, loud = 12f, debrisLoud = 0.5f,
                friction = 0.7f, bounce = 0.02f,
                breakSound = "Plastic_Break", hitSound = "Wood_Hit", debrisSound = "Plastic_Debris", breakPitch = 0.55f, hitPitch = 0.6f, debrisPitch = 0.6f,
                breakFx = FxContent.JuiceBurst, hitFx = FxContent.JuiceSpray, crumbsFx = FxContent.JuiceSpray, cutFx = FxContent.JuiceSpray, flash = new Color(1f, 0.38f, 0.42f) },
            // Plastic: tough and springy; it cracks into a few big pieces (§6.2: 6-12) and a blade shaves through it.
            // Glue: X22 (gallon jug): the bat knocks it flying unbroken, a stone knocks it over unbroken and the katana cuts it
            // cleanly from 30,000 up (rarely breaks, spec §6.5).
            new Preset { name = Plastic, wearFrom = 5f, wearBreak = 30f, cut = 10000f, falloff = 0.08f, crack = 0.2f, material = RealMaterial.ABS, strength = 50000f, noEffect = 0.3f, splash = 0.2f, threshold = 5f, integrity = 10f, hardness = 0.5f, restitution = 0.35f,
                transfer = 0.65f, spread = 0.45f, scatter = 1.2f, tumble = 9f, absorb = 0.4f, small = 0.003f, loud = 18f, debrisLoud = 0.6f,
                friction = 0.4f, bounce = 0.3f,
                breakSound = "Plastic_Break", hitSound = "Plastic_Hit", debrisSound = "Plastic_Debris", breakPitch = 1.1f, hitPitch = 1.1f, debrisPitch = 1.1f,
                breakFx = FxContent.PlasticCrumbs, hitFx = FxContent.PlasticPuff, crumbsFx = FxContent.PlasticCrumbs, cutFx = FxContent.PlasticCrumbs, flash = new Color(0.6f, 0.9f, 1f) },
            // Cardboard: tears rather than snaps; dull, light and papery.
            // Glue: X22 (cardboard box): as plastic, from about 100,000 up (a thin wall: little material takes each blow).
            new Preset { name = Cardboard, wearFrom = 4f, wearBreak = 24f, cut = 2000f, falloff = 0.04f, crack = 0.1f, material = RealMaterial.Cardboard, strength = 150000f, noEffect = 0.2f, splash = 0.2f, threshold = 3f, integrity = 6f, hardness = 0.2f, restitution = 0.05f,
                transfer = 0.7f, spread = 0.4f, scatter = 1f, tumble = 6f, absorb = 0.8f, small = 0.003f, loud = 12f, debrisLoud = 0.3f,
                friction = 0.6f, bounce = 0.05f,
                breakSound = "Wood_Break", hitSound = "Wood_Hit", debrisSound = "Wood_Debris", breakPitch = 1.35f, hitPitch = 1.3f, debrisPitch = 1.3f,
                breakFx = FxContent.PaperShreds, hitFx = FxContent.WoodPuff, crumbsFx = FxContent.PaperShreds, cutFx = FxContent.PaperShreds, flash = new Color(1f, 0.8f, 0.5f) },
            // Papier-mâché (spec §6.2: the piñata, 4–8 full bat swings to open): tears like cardboard but lighter and springier (bounce 0.2).
            // Glue: U02 sets these: a wide falloff (0.6 m, the whole shell shares each blow, so no hit point opens it early) and no crack growth,
            // so every swing wears the glue a little and the 4th to 8th opens a hole; strength 21,000 holds U02 from 20,000 to 22,000.
            new Preset { name = PapierMache, cut = 1500f, falloff = 0.6f, crack = 0f, material = RealMaterial.PapierMache, strength = 21000f, noEffect = 0.05f, splash = 0.2f, threshold = 3f, integrity = 6f, hardness = 0.2f, restitution = 0.2f,
                transfer = 0.7f, spread = 0.4f, scatter = 1f, tumble = 6f, absorb = 0.8f, small = 0.003f, loud = 12f, debrisLoud = 0.3f,
                friction = 0.6f, bounce = 0.2f,
                breakSound = "Wood_Break", hitSound = "Wood_Hit", debrisSound = "Wood_Debris", breakPitch = 1.4f, hitPitch = 1.35f, debrisPitch = 1.35f,
                breakFx = FxContent.PaperShreds, hitFx = FxContent.WoodPuff, crumbsFx = FxContent.PaperShreds, cutFx = FxContent.PaperShreds, flash = new Color(1f, 0.55f, 0.75f) },
            // Polycarbonate (spec §6.2: the cooler bottle): cracks but never shatters; a crack splashes water (the leak is 11.4's).
            // Threshold: X21: a 0.4 kg stone at 15 m/s (about 5.9 N·s on the 20 kg bottle) cracks it; one under 12 m/s doesn't.
            new Preset { name = Polycarbonate, mode = BreakMode.CrackOnly, falloff = 0.05f, crack = 0.2f, material = RealMaterial.Polycarbonate, strength = 500f, noEffect = 0.4f, splash = 0f, threshold = 5f, integrity = 30f, hardness = 0.6f,
                restitution = 0.3f, transfer = 0f, scatter = 0f, tumble = 0f, absorb = 0.5f, small = 0f, loud = 20f, debrisLoud = 0.5f,
                friction = 0.4f, bounce = 0.25f,
                breakSound = "Plastic_Break", hitSound = "Plastic_Hit", debrisSound = "Plastic_Debris", breakPitch = 0.8f, hitPitch = 0.8f, debrisPitch = 0.8f,
                breakFx = FxContent.WaterSplash, hitFx = FxContent.PlasticPuff, flash = new Color(0.55f, 0.85f, 1f) },
        };

        /// <summary>Creates any missing presets. Returns how many were created.</summary>
        /// <summary>Every preset's name, in the order Setup makes them.</summary>
        internal static string[] PresetNames => System.Array.ConvertAll(Presets, p => p.name);

        internal static int EnsureMaterialPresets()
        {
            RageRoomSetup.EnsureFolder(ProfilesFolder);
            RageRoomSetup.EnsureFolder(PhysicsFolder);

            int created = 0;
            foreach (Preset p in Presets)
            {
                string path = $"{ProfilesFolder}/{p.name}.asset";
                if (AssetDatabase.LoadAssetAtPath<BreakableMaterialProfile>(path) != null) continue; // keep your tuning

                var profile = ScriptableObject.CreateInstance<BreakableMaterialProfile>();
                profile.breakMode = p.mode;
                profile.damageThreshold = p.threshold;
                profile.integrity = p.integrity;
                profile.hardness = p.hardness;
                profile.restitution = p.restitution;
                profile.impulseTransfer = p.transfer;
                profile.impulseSpread = p.spread;
                profile.scatterSpeed = p.scatter;
                profile.tumble = p.tumble;
                profile.impactSplash = p.splash;
                profile.breakMomentumAbsorption = p.absorb;
                profile.smallFragmentFraction = p.small;
                profile.loudImpulse = p.loud;
                profile.debrisLoudImpulse = p.debrisLoud;
                profile.fragmentPhysicsMaterial = EnsurePhysicsMaterial(p.name, p.friction, p.bounce, PhysicsMaterialCombine.Average);
                AssetDatabase.CreateAsset(profile, path);
                created++;
            }
            FillGlue();

            // Floor mats grip and kill bounces ("Minimum" means the mat wins); the throwing wall is hard steel.
            EnsurePhysicsMaterial(RubberMat, 0.9f, 0.02f, PhysicsMaterialCombine.Minimum);
            EnsurePhysicsMaterial(Steel, 0.4f, 0.15f, PhysicsMaterialCombine.Average);
            return created;
        }

        /// <summary>
        /// Gives each preset the glue values of this kit version (once per <see cref="GlueVersion"/>), so presets made by an
        /// older kit (before pieces were glued) break the 4.0 way too. Returns how many presets were updated.
        /// </summary>
        internal static int FillGlue()
        {
            int filled = 0;
            foreach (Preset p in Presets)
            {
                BreakableMaterialProfile profile = Profile(p.name);
                if (profile == null || profile.glueVersion >= GlueVersion) continue;
                profile.bondStrength = p.strength;
                profile.loadFalloff = p.falloff;
                profile.crackShare = p.crack;
                profile.crackArrest = p.arrest;
                profile.noEffectFraction = p.noEffect;
                profile.cutResistance = p.cut;
                profile.betweenChunkFactor = p.joint;
                profile.wearImpulse = p.wearFrom;
                profile.wearBreakImpulse = p.wearBreak;
                profile.wearInner = p.wearInner;
                profile.burstImpulse = p.burst;
                profile.givesWayAfter = p.givesWay;
                profile.heavyBlow = p.heavy;
                profile.holeRadius = p.hole;
                profile.glueVersion = GlueVersion;
                EditorUtility.SetDirty(profile);
                filled++;
            }
            return filled;
        }

        /// <summary>
        /// Blade cut resistance (J/m², spec §6.3) by preset name, including the food, cardboard and plastic presets that
        /// arrive with their models; infinity for anything a blade can't cut. Task 7.2 checks these against real swings.
        /// </summary>
        internal static float CutResistanceOf(string preset)
        {
            switch (preset)
            {
                case "Cake": return 300f;
                case "Fruit": return 1500f;
                case "Watermelon": return 2000f;
                case "Pumpkin": return 6000f;
                case Food: return 1500f;
                case "Cardboard": return 2000f;
                case "PapierMache": return 1500f;
                case "Plastic": return 10000f;
                case WoodLight: return 60000f;
                case WoodHeavy: return 100000f;
                default: return float.PositiveInfinity;
            }
        }

        /// <summary>The real material a preset's pieces are made of (for density and the glue graph); Porcelain if unknown.</summary>
        internal static RealMaterial RealMaterialOf(string preset)
        {
            foreach (Preset p in Presets) if (p.name == preset) return p.material;
            return RealMaterial.Porcelain;
        }

        /// <summary>
        /// Gives each preset the kit's sounds, particle effects and flash colour (once per ContentVersion), only where
        /// the slot is empty: clips and prefabs you assigned are never replaced. Returns how many presets were given content.
        /// </summary>
        internal static int FillPresetContent()
        {
            int filled = 0;
            foreach (Preset p in Presets)
            {
                BreakableMaterialProfile profile = Profile(p.name);
                if (profile == null || profile.contentVersion >= ContentVersion) continue;

                bool changed = AudioContent.Fill(ref profile.breakSounds, p.breakSound, 1f, AudioContent.Pitch(p.breakPitch));
                changed |= AudioContent.Fill(ref profile.hitSounds, p.hitSound, 0.8f, AudioContent.Pitch(p.hitPitch));
                // Debris clinks vary more: every shard is a different size.
                changed |= AudioContent.Fill(ref profile.debrisSounds, p.debrisSound, 0.6f, new Vector2(p.debrisPitch * 0.9f, p.debrisPitch * 1.12f));
                changed |= FillEffect(ref profile.breakEffect, p.breakFx);
                changed |= FillEffect(ref profile.hitEffect, p.hitFx);
                changed |= FillEffect(ref profile.smallDebrisEffect, p.crumbsFx);
                changed |= FillEffect(ref profile.cutEffect, p.cutFx);
                if (profile.impactFlashColor.a <= 0f && p.flash.a > 0f)
                {
                    profile.impactFlashColor = p.flash;
                    changed = true;
                }

                // Done for good only once everything was there: if the sounds weren't in the project yet, try again next time.
                if (Has(profile.breakSounds, p.breakSound) && Has(profile.hitSounds, p.hitSound) && Has(profile.debrisSounds, p.debrisSound))
                {
                    profile.contentVersion = ContentVersion;
                    changed = true;
                }
                if (!changed) continue;
                EditorUtility.SetDirty(profile);
                filled++;
            }
            return filled;
        }

        /// <summary>Which round of recorded sounds (spec §6.9) the presets get.</summary>
        internal const int SoundVersion = 1;

        /// <summary>
        /// Gives each preset the recorded sounds of its material (spec §6.9): the hit and break at three strengths, the
        /// landing of a fragment, the thud of a heavy one and the sound of a blade cutting it. Only slots that are empty are
        /// filled, once per SoundVersion, so your own clips are never replaced. If the recordings aren't in the project, the
        /// presets keep the 3.2 synthesized sounds, a warning says so, and the next Setup fills the recordings in.
        /// Returns how many presets were given recordings.
        /// </summary>
        internal static int FillRecordedContent()
        {
            if (!AudioContent.RecordedAvailable())
            {
                Debug.LogWarning("Rage Room: the recorded sounds (" + AudioContent.RecordedFolder + ") are not in the project, so the built-in synthesized sounds are used for now. "
                    + "Copy that folder back from the kit and run Tools > Rage Room > 1. Setup Project again.");
                return 0;
            }
            int filled = 0;
            foreach (Preset p in Presets)
            {
                BreakableMaterialProfile profile = Profile(p.name);
                string family = AudioContent.FamilyOf(p.name);
                if (profile == null || family == null || profile.soundVersion >= SoundVersion) continue;

                bool changed = FillLayers(ref profile.hitLayers, family + ".hit", profile.loudImpulse);
                changed |= FillLayers(ref profile.breakLayers, family + ".break", profile.loudImpulse);
                changed |= AudioContent.FillRecorded(ref profile.landingSounds, family + ".debris", 0.7f, new Vector2(0.9f, 1.1f));
                changed |= AudioContent.FillRecorded(ref profile.cutSounds, "weapon.slice", 0.8f, AudioContent.Pitch(Mathf.Lerp(1.3f, 0.8f, profile.hardness)));
                if (profile.hitLayers.thud == null || !profile.hitLayers.thud.HasClips)
                {
                    profile.hitLayers.thud = AudioContent.Recorded("thud.heavy", SoundChoice.Layer.Light);
                    changed |= profile.hitLayers.thud.HasClips;
                }

                if (profile.hitLayers.HasClips && profile.breakLayers.HasClips && profile.landingSounds.HasClips)
                {
                    profile.soundVersion = SoundVersion;
                    changed = true;
                }
                if (!changed) continue;
                EditorUtility.SetDirty(profile);
                filled++;
            }
            return filled;
        }

        // Fills the empty layers of a layered sound from a recording; thresholds only if nothing was there before.
        internal static bool FillLayers(ref LayeredSound slot, string id, float loudImpulse)
        {
            if (slot == null) slot = new LayeredSound();
            bool fresh = !slot.HasClips;
            LayeredSound recorded = AudioContent.Layered(id, loudImpulse);
            bool changed = false;
            if (slot.light == null || !slot.light.HasClips) { slot.light = recorded.light; changed |= recorded.light.HasClips; }
            if (slot.medium == null || !slot.medium.HasClips) { slot.medium = recorded.medium; changed |= recorded.medium.HasClips; }
            if (slot.heavy == null || !slot.heavy.HasClips) { slot.heavy = recorded.heavy; changed |= recorded.heavy.HasClips; }
            if (fresh && changed)
            {
                slot.mediumAt = recorded.mediumAt;
                slot.heavyAt = recorded.heavyAt;
            }
            return changed;
        }

        static bool Has(SoundSet slot, string sound) => string.IsNullOrEmpty(sound) || (slot != null && slot.HasClips);

        static bool FillEffect(ref ParticleSystem slot, string effect)
        {
            if (slot != null || string.IsNullOrEmpty(effect)) return false;
            slot = FxContent.Effect(effect);
            return slot != null;
        }

        /// <summary>The hit-feel tuning asset (freeze, camera jolt, flash, vibration, slow motion), created if missing.</summary>
        internal static FeelProfile EnsureFeelProfile() => EnsureFeelProfile(out _);

        internal static FeelProfile EnsureFeelProfile(out bool created)
        {
            created = false;
            var profile = AssetDatabase.LoadAssetAtPath<FeelProfile>(FeelProfilePath); // keep your tuning
            if (profile == null)
            {
                RageRoomSetup.EnsureFolder(FeelFolder);
                profile = ScriptableObject.CreateInstance<FeelProfile>();
                AssetDatabase.CreateAsset(profile, FeelProfilePath);
                created = true;
            }
            if (profile.contentVersion < ContentVersion)
            {
                bool changed = AudioContent.Fill(ref profile.punchSounds, "Punch", 0.9f, AudioContent.Pitch(1f));
                changed |= FillEffect(ref profile.sparkEffect, FxContent.Sparks);
                if (Has(profile.punchSounds, "Punch"))
                {
                    profile.contentVersion = ContentVersion;
                    changed = true;
                }
                if (changed) EditorUtility.SetDirty(profile);
            }
            return profile;
        }

        internal static BreakableMaterialProfile Profile(string name)
            => AssetDatabase.LoadAssetAtPath<BreakableMaterialProfile>($"{ProfilesFolder}/{name}.asset");

        internal static PhysicsMaterial EnsurePhysicsMaterial(string name, float friction, float bounciness, PhysicsMaterialCombine bounceCombine)
        {
            RageRoomSetup.EnsureFolder(PhysicsFolder);
            string path = $"{PhysicsFolder}/{name}.physicMaterial";
            var existing = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (existing != null) return existing;

            var material = new PhysicsMaterial(name)
            {
                dynamicFriction = friction,
                staticFriction = friction * 1.15f, // things are harder to start sliding than to keep sliding
                bounciness = bounciness,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = bounceCombine,
            };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
