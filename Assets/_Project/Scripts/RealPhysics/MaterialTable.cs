using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Real-world material values (spec §6.13): density, bounce, friction and rolling resistance, per material and per
    /// pair of materials. Everything is looked up from tables built once, so a lookup never allocates.
    /// </summary>
    /// <remarks>
    /// A pair with no entry of its own is combined from the two materials' values against concrete:
    /// friction √(μa·μb), bounce min(ea, eb) and rolling resistance max(Crr_a, Crr_b).
    /// Concrete's and tile's own bounce is 1.0, the identity for min(), so anything landing on the floor keeps its own
    /// bounce. Concrete or tile hitting each other is an explicit pair.
    /// </remarks>
    public static class MaterialTable
    {
        struct Row
        {
            public RealMaterial material;
            public float density, bounce, staticFriction, dynamicFriction, rolling;

            public Row(RealMaterial material, float density, float bounce, float staticFriction, float dynamicFriction, float rolling)
            {
                this.material = material;
                this.density = density;
                this.bounce = bounce;
                this.staticFriction = staticFriction;
                this.dynamicFriction = dynamicFriction;
                this.rolling = rolling;
            }
        }

        // Per material: density (kg/m³), bounce on concrete, static and dynamic friction on concrete, base C_rr.
        // Densities and bounces are §6.13's table unless marked. Friction against concrete: Engineering ToolBox,
        // "Friction and Friction Coefficients" (dry, clean) where it lists the pair (wood on concrete 0.62, rubber on
        // concrete 0.6–0.85); the rest are the builder's estimates for a dry, rough floor. Base C_rr: §6.13
        // (glass 0.005, bowling ball 0.01, football 0.02, fruit 0.05); the rest are estimates of the same order.
        static readonly Row[] rows =
        {
            new Row(RealMaterial.Concrete,      2400f, 1.00f, 0.70f, 0.60f, 0.002f), // density: normal-weight concrete
            new Row(RealMaterial.Tile,          2300f, 1.00f, 0.50f, 0.40f, 0.001f), // density: porcelain floor tile
            new Row(RealMaterial.Plywood,        600f, 0.40f, 0.60f, 0.45f, 0.005f),
            new Row(RealMaterial.Pine,           500f, 0.40f, 0.62f, 0.45f, 0.005f),
            new Row(RealMaterial.Oak,            750f, 0.40f, 0.62f, 0.48f, 0.005f),
            new Row(RealMaterial.Glass,         2500f, 0.25f, 0.60f, 0.45f, 0.005f), // bounce: middle of §6.13's 0.2–0.3
            new Row(RealMaterial.Porcelain,     2400f, 0.20f, 0.60f, 0.45f, 0.005f),
            new Row(RealMaterial.Terracotta,    1900f, 0.15f, 0.70f, 0.55f, 0.010f),
            new Row(RealMaterial.Marble,        2700f, 0.30f, 0.60f, 0.45f, 0.005f),
            new Row(RealMaterial.Sandstone,     2300f, 0.30f, 0.70f, 0.60f, 0.010f),
            new Row(RealMaterial.Steel,         7850f, 0.50f, 0.55f, 0.45f, 0.003f),
            new Row(RealMaterial.CastIron,      7200f, 0.50f, 0.55f, 0.45f, 0.003f),
            new Row(RealMaterial.Brass,         8500f, 0.50f, 0.50f, 0.40f, 0.003f),
            new Row(RealMaterial.Aluminium,     2700f, 0.50f, 0.55f, 0.45f, 0.003f),
            new Row(RealMaterial.ABS,           1050f, 0.40f, 0.50f, 0.40f, 0.005f),
            new Row(RealMaterial.HDPE,           950f, 0.40f, 0.35f, 0.25f, 0.006f), // polyethylene is slippery (on steel 0.2)
            new Row(RealMaterial.Polycarbonate, 1200f, 0.40f, 0.45f, 0.35f, 0.005f),
            new Row(RealMaterial.Fruit,          850f, 0.10f, 0.50f, 0.40f, 0.050f),
            new Row(RealMaterial.Cake,           400f, 0.10f, 0.90f, 0.80f, 0.100f), // soft and sticky: barely rolls
            new Row(RealMaterial.Watermelon,     960f, 0.10f, 0.50f, 0.40f, 0.050f),
            new Row(RealMaterial.Pumpkin,        900f, 0.10f, 0.55f, 0.45f, 0.050f), // flesh around a hollow
            new Row(RealMaterial.PapierMache,    400f, 0.20f, 0.60f, 0.50f, 0.030f),
            new Row(RealMaterial.BowlingResin,  1200f, 0.20f, 0.45f, 0.35f, 0.010f), // whole-ball average: resin shell, dense core
            new Row(RealMaterial.Football,        77f, 0.80f, 0.70f, 0.60f, 0.020f), // whole-ball: 0.43 kg in a 22 cm sphere
            new Row(RealMaterial.Baseball,       706f, 0.52f, 0.60f, 0.50f, 0.020f), // whole-ball: 0.145 kg in a 7.3 cm sphere
            new Row(RealMaterial.Cardboard,      140f, 0.20f, 0.55f, 0.45f, 0.030f), // corrugated board, ~550 g/m² at 4 mm (estimate)
            new Row(RealMaterial.Paper,          800f, 0.10f, 0.50f, 0.40f, 0.050f), // 80 g/m² copy paper, 0.1 mm thick
            new Row(RealMaterial.Leather,       1600f, 0.05f, 0.60f, 0.50f, 0.050f), // the sand-filled bag: sand's density (§6.13)
            new Row(RealMaterial.Electronics,   1400f, 0.30f, 0.55f, 0.45f, 0.010f), // casing and boards (estimate); bounce: appliances
            // 4.1: soft goods. Cloth itself uses areal density (kg/m², SoftCloth.kgPerSquareMetre); this is the fibre's.
            new Row(RealMaterial.Fabric,        1500f, 0.05f, 0.60f, 0.50f, 0.050f), // cotton fibre ≈ 1,500 kg/m³; cloth barely bounces
            new Row(RealMaterial.Foam,            35f, 0.30f, 0.80f, 0.70f, 0.050f), // polyurethane cushion foam, 30–40 kg/m³
            new Row(RealMaterial.Sand,          1600f, 0.05f, 0.70f, 0.60f, 0.100f), // dry sand, loose-packed
            new Row(RealMaterial.Candy,         1500f, 0.30f, 0.40f, 0.30f, 0.010f), // hard sugar candy
        };

        struct Explicit
        {
            public RealMaterial a, b;
            public ContactPair pair;

            public Explicit(RealMaterial a, RealMaterial b, float staticFriction, float dynamicFriction, float bounce, float rolling)
            {
                this.a = a;
                this.b = b;
                pair = new ContactPair(staticFriction, dynamicFriction, bounce, rolling);
            }
        }

        // Pairs whose real values differ from the combined ones. Each is applied both ways round.
        static readonly Explicit[] explicitPairs =
        {
            // Engineering ToolBox, "Friction and Friction Coefficients", dry and clean:
            new Explicit(RealMaterial.Glass, RealMaterial.Glass, 0.94f, 0.40f, 0.25f, 0.005f),        // glass–glass 0.9–1.0 / 0.4
            new Explicit(RealMaterial.Steel, RealMaterial.Steel, 0.74f, 0.57f, 0.50f, 0.003f),        // mild steel 0.74 / 0.57
            new Explicit(RealMaterial.CastIron, RealMaterial.CastIron, 1.10f, 0.15f, 0.50f, 0.003f),  // cast iron 1.1 / 0.15
            new Explicit(RealMaterial.Aluminium, RealMaterial.Steel, 0.61f, 0.47f, 0.50f, 0.003f),    // aluminium–mild steel 0.61 / 0.47
            new Explicit(RealMaterial.Brass, RealMaterial.Steel, 0.51f, 0.44f, 0.50f, 0.003f),        // brass–steel 0.51 / 0.44
            new Explicit(RealMaterial.Oak, RealMaterial.Oak, 0.62f, 0.48f, 0.40f, 0.005f),            // oak–oak, parallel grain 0.62 / 0.48
            new Explicit(RealMaterial.Pine, RealMaterial.Pine, 0.50f, 0.35f, 0.40f, 0.005f),          // wood–wood 0.25–0.5: top of the range
            new Explicit(RealMaterial.Leather, RealMaterial.Oak, 0.61f, 0.52f, 0.05f, 0.050f),        // leather–oak 0.61 / 0.52
            // Aluminium on aluminium galls (1.05–1.35 static, 1.4 sliding). Kept just under: sliding never exceeds static here.
            new Explicit(RealMaterial.Aluminium, RealMaterial.Aluminium, 1.05f, 0.95f, 0.50f, 0.003f),

            // §6.13's rolling values and bounces, with friction from the per-material rows:
            new Explicit(RealMaterial.Glass, RealMaterial.Concrete, 0.60f, 0.45f, 0.25f, 0.005f),     // a glass bottle rolls at 0.005
            new Explicit(RealMaterial.BowlingResin, RealMaterial.Oak, 0.25f, 0.20f, 0.20f, 0.010f),   // bowling ball on wood: bounce 0.2, rolling 0.01; dry-lane friction ≈ 0.2
            new Explicit(RealMaterial.Football, RealMaterial.Concrete, 0.70f, 0.60f, 0.80f, 0.020f),  // bounce 0.75–0.85, rolling 0.02; rubber on concrete
            new Explicit(RealMaterial.Baseball, RealMaterial.Concrete, 0.60f, 0.50f, 0.52f, 0.020f),  // bounce 0.5–0.55 (sports-ball literature: COR ≈ 0.55 on a hard wall)
            new Explicit(RealMaterial.Watermelon, RealMaterial.Concrete, 0.50f, 0.40f, 0.10f, 0.050f),// fruit: bounce 0.1, rolling 0.05

            // Hard floor on hard floor: chips of concrete or tile bounce like stone (sandstone and marble are 0.3).
            new Explicit(RealMaterial.Concrete, RealMaterial.Concrete, 0.70f, 0.60f, 0.30f, 0.002f),
            new Explicit(RealMaterial.Concrete, RealMaterial.Tile, 0.60f, 0.50f, 0.30f, 0.002f),
            new Explicit(RealMaterial.Tile, RealMaterial.Tile, 0.50f, 0.40f, 0.30f, 0.001f),
        };

        static readonly int count;
        static readonly float[] density, bounceOnConcrete;
        static readonly ContactPair[] pairs; // count × count, row-major
        static readonly RealMaterial[] all;

        static MaterialTable()
        {
            count = System.Enum.GetValues(typeof(RealMaterial)).Length;
            density = new float[count];
            bounceOnConcrete = new float[count];
            var staticFriction = new float[count];
            var dynamicFriction = new float[count];
            var rolling = new float[count];
            all = new RealMaterial[count];
            for (int i = 0; i < count; i++) all[i] = (RealMaterial)i;

            foreach (Row r in rows)
            {
                int i = (int)r.material;
                density[i] = r.density;
                bounceOnConcrete[i] = r.bounce;
                staticFriction[i] = r.staticFriction;
                dynamicFriction[i] = r.dynamicFriction;
                rolling[i] = r.rolling;
            }

            pairs = new ContactPair[count * count];
            for (int a = 0; a < count; a++)
                for (int b = 0; b < count; b++)
                    pairs[a * count + b] = new ContactPair(
                        (float)System.Math.Sqrt(staticFriction[a] * staticFriction[b]),
                        (float)System.Math.Sqrt(dynamicFriction[a] * dynamicFriction[b]),
                        System.Math.Min(bounceOnConcrete[a], bounceOnConcrete[b]),
                        System.Math.Max(rolling[a], rolling[b]));

            foreach (Explicit e in explicitPairs)
            {
                pairs[(int)e.a * count + (int)e.b] = e.pair;
                pairs[(int)e.b * count + (int)e.a] = e.pair;
            }
        }

        /// <summary>Every material, in enum order.</summary>
        public static IReadOnlyList<RealMaterial> All => all;

        /// <summary>Density in kg/m³.</summary>
        public static float Density(RealMaterial m) => density[(int)m];

        /// <summary>
        /// The material's coefficient of restitution against a concrete floor. Concrete and tile return 1.0, the
        /// identity for the min() combine; concrete hitting concrete is <c>Pair(Concrete, Concrete)</c>.
        /// </summary>
        public static float BounceOnConcrete(RealMaterial m) => bounceOnConcrete[(int)m];

        /// <summary>Friction, bounce and rolling resistance where materials <paramref name="a"/> and <paramref name="b"/> touch. Symmetric.</summary>
        public static ContactPair Pair(RealMaterial a, RealMaterial b) => pairs[(int)a * count + (int)b];

        /// <summary>
        /// How hard a thing made of this material strikes (ImpactSurface scale: 1 = steel or concrete, 0.7 = plywood,
        /// 0.3 = a thick rubber mat). A softer striker spreads its blow over a longer contact, so the peak force is lower:
        /// a football thrown at a window carries more momentum than a stone, yet only the stone breaks it (spec §6.13).
        /// Breakables use their preset's hardness instead.
        /// </summary>
        public static float Hardness(RealMaterial m)
        {
            switch (m)
            {
                case RealMaterial.Concrete: case RealMaterial.Steel: case RealMaterial.CastIron: return 1f;
                case RealMaterial.Tile: case RealMaterial.Marble: case RealMaterial.Brass: return 0.95f;
                case RealMaterial.Sandstone: case RealMaterial.Glass: return 0.9f;
                case RealMaterial.Porcelain: case RealMaterial.Aluminium: return 0.85f;
                case RealMaterial.BowlingResin: return 0.8f;
                case RealMaterial.Electronics: return 0.7f;
                case RealMaterial.Oak: return 0.65f;
                case RealMaterial.Pine: case RealMaterial.Plywood: case RealMaterial.Terracotta: case RealMaterial.Baseball:
                case RealMaterial.Polycarbonate: return 0.6f;
                case RealMaterial.ABS: return 0.5f;
                case RealMaterial.HDPE: return 0.4f;
                case RealMaterial.Leather: case RealMaterial.Sand: return 0.3f;
                case RealMaterial.Candy: return 0.6f;
                case RealMaterial.Fruit: case RealMaterial.Watermelon: case RealMaterial.Pumpkin: case RealMaterial.PapierMache:
                case RealMaterial.Cardboard: return 0.2f;
                case RealMaterial.Football: return 0.15f;
                case RealMaterial.Paper: case RealMaterial.Fabric: return 0.1f;
                case RealMaterial.Cake: case RealMaterial.Foam: return 0.05f;
                default: return 0.7f;
            }
        }

        static PhysicsMaterial[] physicsMaterials; // made on first use, on the main thread

        /// <summary>
        /// A physics material with this material's friction and bounce on concrete (<c>Pair(m, Concrete)</c>), friction
        /// combined by average and bounce by minimum. Real bodies' colliders carry it, so the per-material values still
        /// apply where contact modification doesn't: when it's switched off, or against something unregistered.
        /// Made once per material and reused.
        /// </summary>
        public static PhysicsMaterial PhysicsMaterialFor(RealMaterial m)
        {
            if (physicsMaterials == null) physicsMaterials = new PhysicsMaterial[count];
            int i = (int)m;
            PhysicsMaterial material = physicsMaterials[i];
            if (material == null) // also remade if a past Play session destroyed it
            {
                ContactPair onConcrete = Pair(m, RealMaterial.Concrete);
                material = new PhysicsMaterial("Real " + m)
                {
                    staticFriction = onConcrete.staticFriction,
                    dynamicFriction = onConcrete.dynamicFriction,
                    bounciness = onConcrete.bounce,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
                physicsMaterials[i] = material;
            }
            return material;
        }
    }
}
