using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds the prefabs of soft items whose mesh is made at runtime (4.1): a manifest whose soft block's kind is
    /// <c>cloth</c>, <c>pillow</c> or <c>rope</c> becomes a <see cref="SoftCloth"/> in its fabric, in Prefabs/Soft.
    /// Everything else, the soft goods' fixtures and the glued Poly Haven furniture included, goes through
    /// <see cref="ItemBuilder"/>; Task 4.2 adds the hang kind and Task 4.3 the surface kind here.
    ///
    /// Same rule as the other builders: a prefab that already exists is left as its owner made it.
    /// </summary>
    internal static class SoftBuilder
    {
        internal const string Folder = RageRoomSetup.Root + "/Prefabs/Soft";

        /// <summary>How each hung item hangs (4.2, spec §6.4): on a chain or a rope, how long, how heavy per metre.</summary>
        internal readonly struct Hang
        {
            public readonly string id;
            public readonly bool chain;
            public readonly float length, kgPerMetre;
            public Hang(string id, bool chain, float length, float kgPerMetre) { this.id = id; this.chain = chain; this.length = length; this.kgPerMetre = kgPerMetre; }
        }

        internal static readonly Hang[] Hangings =
        {
            new Hang("punching_bag", true, 0.3f, 0.6f),
            new Hang("Chandelier_02", true, 0.5f, 0.6f),
            new Hang("light_bulb", false, 0.6f, 0.02f), // on its flex
            new Hang("pinata", false, 0.8f, 0.05f),
            new Hang("wine_bottle_a", false, 1f, 0.02f), // the room hangs two wine bottles by their necks (Room 1's middle)
            new Hang("wine_bottle_b", false, 1f, 0.02f),
        };

        /// <summary>The things the room places that have no model of their own: made by this builder (curtain panel, clothesline, pillow, duvet).</summary>
        internal static readonly string[] PseudoIds = { "curtain", "clothesline", "pillow_cotton", "pillow_feathers", "duvet" };

        internal static bool IsPseudo(string id) => System.Array.IndexOf(PseudoIds, id) >= 0;

        /// <summary>What the room calls a made thing (its name in the scene).</summary>
        internal static string PseudoName(string id)
        {
            switch (id)
            {
                case "curtain": return "Curtain";
                case "clothesline": return "Clothesline";
                case "duvet": return "Duvet";
                default: return "Pillow";
            }
        }

        /// <summary>The prefab of a made thing, built if it doesn't exist yet. Null, with the problem, if it can't be.</summary>
        internal static GameObject EnsurePseudo(string id, out bool built, out string problem)
        {
            switch (id)
            {
                case "curtain": return EnsureCurtain(out built, out problem);
                case "clothesline": return EnsureClothesLine(out built, out problem);
                case "duvet": return EnsureDuvet(out built, out problem);
                case "pillow_cotton": return EnsurePillow(StuffingKind.Cotton, out built, out problem);
                case "pillow_feathers": return EnsurePillow(StuffingKind.Feathers, out built, out problem);
                default:
                    built = false;
                    problem = $"'{id}' is not something the soft builder makes";
                    return null;
            }
        }

        /// <summary>
        /// The prefab the room places for this item: hung on its rope or chain when the layout says it hangs, with its
        /// <see cref="SoftSurface"/> if it is upholstered, a cloth, pillow or rope as itself, and an ordinary item otherwise.
        /// </summary>
        internal static GameObject PrefabForRoom(ModelManifest m, bool hung, out bool built, out string problem)
        {
            if (hung) return EnsureHanging(m, out built, out problem);
            if (Surfaces(m)) return EnsureSurface(m, out built, out problem);
            return ItemBuilder.EnsureItem(m, out built, out problem);
        }

        /// <summary>How each upholstered surface gives (spec §6.4): N·s per metre of dent and the deepest dent.</summary>
        internal static void SurfaceSpec(string id, out float stiffness, out float maxDepth)
        {
            if (id == "mattress") { stiffness = 300f; maxDepth = 0.08f; } // a full bat swing (~12 N·s) dents it 4 cm
            else { stiffness = 400f; maxDepth = 0.06f; }                 // the sofa's seat, the ottoman, the bag's leather
        }

        /// <summary>
        /// Where sofa_02_seat sits on sofa_02's frame, in the frame's space: both are cut from Poly Haven's sofa_02 and each
        /// was set on its own base at the origin, so the seat goes back up 0.247 m and 0.149 m forward (+z: the back is at −z).
        /// </summary>
        internal static readonly Vector3 SofaSeatOnFrame = new Vector3(0f, 0.247f, 0.149f);

        /// <summary>Tufts per second per metre of slit from a mattress, a sofa seat or an ottoman.</summary>
        internal const float StuffingPerMetrePerSecond = 60f;

        internal static StuffingKind StuffingOf(ModelManifest m)
        {
            string s = m != null && m.HasSoft ? m.soft.stuffing : "";
            return s == "cotton" ? StuffingKind.Cotton : s == "feathers" ? StuffingKind.Feathers : s == "sand" ? StuffingKind.Sand : StuffingKind.None;
        }

        /// <summary>Whether this manifest is an upholstered surface (soft kind <c>surface</c>): a mattress, a sofa seat, an ottoman.</summary>
        internal static bool Surfaces(ModelManifest m) => m != null && m.HasSoft && m.soft.kind == "surface";

        /// <summary>
        /// The item's prefab with a <see cref="SoftSurface"/> on its body, built from its ordinary item prefab if it doesn't
        /// exist yet. Null, with the problem, if it can't be.
        /// </summary>
        internal static GameObject EnsureSurface(ModelManifest m, out bool built, out string problem)
        {
            built = false;
            problem = null;
            if (!Surfaces(m))
            {
                problem = m == null ? "there is no manifest" : $"{m.id} is not a surface";
                return null;
            }
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath(m));
            if (existing != null) { ItemBuilder.KeepReadable(m); return existing; }
            GameObject item = ItemBuilder.EnsureItem(m, out _, out problem);
            if (item == null) return null;
            ItemBuilder.KeepReadable(m); // EnsureItem turns Read/Write off for a fixture; a surface needs it to dent
            GameObject root = Object.Instantiate(item);
            root.name = m.id;
            if (root.GetComponent<Rigidbody>() == null)
            {
                Object.DestroyImmediate(root);
                problem = $"{m.id}: its prefab has no Rigidbody";
                return null;
            }
            AddSurface(root, m, StuffingOf(m), StuffingPerMetrePerSecond);
            return Save(root, m, out built, out problem);
        }

        static SoftSurface AddSurface(GameObject root, ModelManifest m, StuffingKind stuffing, float perMetre)
        {
            SoftSurface s = root.AddComponent<SoftSurface>();
            SurfaceSpec(m.id, out s.stiffness, out s.maxDepth);
            s.stuffing = stuffing;
            s.stuffingPerMetrePerSecond = perMetre;
            MeshFilter named = null;
            foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>())
                if (named == null || (m.HasSoft && f.gameObject.name == m.soft.surfaceMesh)) named = f;
            s.surface = named;
            s.slitMaterial = StuffingContent.Lit("Slit", new Color(0.05f, 0.04f, 0.035f), 0.1f);
            return s;
        }

        static GameObject Save(GameObject root, ModelManifest m, out bool built, out string problem)
        {
            built = false;
            problem = null;
            RageRoomSetup.EnsureFolder(Folder);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, HangingPath(m));
            Object.DestroyImmediate(root);
            if (prefab == null)
            {
                problem = $"{m.id}: the prefab could not be saved";
                return null;
            }
            built = true;
            return prefab;
        }

        /// <summary>The punching bag's sand and shell (spec §6.4: 25 kg of sand in a 5 kg leather shell; the manifest's 45 kg is a filled gym bag's).</summary>
        internal const float BagSandKg = 25f, BagShellKg = 5f;

        static int HangIndex(ModelManifest m)
        {
            if (m == null) return -1;
            for (int i = 0; i < Hangings.Length; i++) if (Hangings[i].id == m.id) return i;
            return -1;
        }

        /// <summary>Whether this item hangs from a hook: one of <see cref="Hangings"/>, or a manifest whose soft kind is <c>hang</c>.</summary>
        internal static bool Hangs(ModelManifest m) => m != null && (HangIndex(m) >= 0 || (m.HasSoft && m.soft.kind == "hang"));

        internal static string HangingPath(ModelManifest m) => $"{Folder}/{m.id}.prefab";

        /// <summary>
        /// The item's prefab hung on its rope or chain (a <see cref="HangingRope"/>, and a <see cref="SandBag"/> if it is full
        /// of sand), built from its ordinary item prefab if it doesn't exist yet. Null, with the problem, if it can't be.
        /// </summary>
        internal static GameObject EnsureHanging(ModelManifest m, out bool built, out string problem)
        {
            built = false;
            problem = null;
            if (!Hangs(m))
            {
                problem = m == null ? "there is no manifest" : $"{m.id} does not hang";
                return null;
            }
            bool sand = m.HasSoft && m.soft.stuffing == "sand";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(HangingPath(m));
            if (existing != null)
            {
                if (sand) ItemBuilder.KeepReadable(m);
                return existing;
            }

            GameObject item = ItemBuilder.EnsureItem(m, out _, out problem);
            if (item == null) return null;
            if (sand) ItemBuilder.KeepReadable(m); // the bag's leather dents: it needs a readable mesh
            int index = HangIndex(m);
            Hang hang = index >= 0 ? Hangings[index] : new Hang(m.id, false, 0.6f, 0.05f);

            GameObject root = Object.Instantiate(item);
            root.name = m.id;
            Rigidbody body = root.GetComponent<Rigidbody>();
            if (body == null)
            {
                Object.DestroyImmediate(root);
                problem = $"{m.id}: its prefab has no Rigidbody to hang";
                return null;
            }
            HangingRope rope = root.AddComponent<HangingRope>();
            rope.load = body;
            bool hasHangPoint = m.HasSoft && m.soft.hangPoint.sqrMagnitude > 1e-8f;
            rope.loadHangPoint = hasHangPoint ? m.soft.hangPoint : new Vector3(0f, m.boundsMax.y, 0f);
            rope.length = hang.length;
            rope.chain = hang.chain;
            rope.cuttable = !hang.chain;
            rope.kgPerMetre = hang.kgPerMetre;
            if (hang.chain)
            {
                rope.chainLinkMesh = ChainLinkMesh();
                rope.chainLinkMaterial = StuffingContent.Lit("ChainLink", new Color(0.56f, 0.57f, 0.58f), 0.7f);
                rope.sparkEffect = FxContent.Effect(FxContent.Sparks);
            }
            else rope.ropeMaterial = FabricContent.MaterialFor(m.id == "light_bulb" ? "cotton" : "linen");
            if (sand)
            {
                SandBag bag = root.AddComponent<SandBag>();
                bag.sandKg = BagSandKg;
                bag.shellKg = BagShellKg;
                bag.bottomY = m.boundsMin.y;
                bag.height = m.boundsMax.y - m.boundsMin.y;
                bag.radius = 0.5f * (m.boundsMax.x - m.boundsMin.x);
                body.mass = BagSandKg + BagShellKg;
                AddSurface(root, m, StuffingKind.Sand, 0f); // a blade slits its leather; the SandBag pours from the slit
            }
            if (m.id == "pinata")
            {
                // its Breakable weighs the shell (0.8 kg); the Pinata adds the 1.5 kg of sweets inside when the room starts
                body.mass = Pinata.ShellKg;
                Pinata pinata = root.AddComponent<Pinata>();
                pinata.candyKinds = CandyPrefabs(out problem);
                if (pinata.candyKinds == null)
                {
                    Object.DestroyImmediate(root);
                    return null;
                }
            }

            RageRoomSetup.EnsureFolder(Folder);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, HangingPath(m));
            Object.DestroyImmediate(root);
            if (prefab == null)
            {
                problem = $"{m.id}: the prefab could not be saved";
                return null;
            }
            built = true;
            return prefab;
        }

        internal static readonly string[] CandyIds = { "candy_wrapped", "candy_toffee", "candy_lollipop", "candy_foil" };

        /// <summary>The four sweets' item prefabs, built if they don't exist yet. Null, with the problem, if one can't be.</summary>
        internal static GameObject[] CandyPrefabs(out string problem)
        {
            problem = null;
            var prefabs = new GameObject[CandyIds.Length];
            for (int i = 0; i < CandyIds.Length; i++)
            {
                string path = $"Assets/Models/Modelled/{CandyIds[i]}/{CandyIds[i]}.model.json";
                if (!ItemBuilder.TryLoad(path, out ModelManifest candy, out string error)) { problem = $"pinata: {CandyIds[i]}: {error}"; return null; }
                prefabs[i] = ItemBuilder.EnsureItem(candy, out _, out string built);
                if (prefabs[i] == null) { problem = $"pinata: {CandyIds[i]} does not build ({built})"; return null; }
            }
            return prefabs;
        }

        /// <summary>The chain link model's mesh (Models/Modelled/chain_link), or null if it isn't in the project.</summary>
        static Mesh ChainLinkMesh()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Modelled/chain_link/chain_link.fbx");
            if (model == null) return null;
            MeshFilter filter = model.GetComponentInChildren<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>A curtain panel (spec §6.4): 1.0 m wide, 2.0 m tall, velvet at 0.3 kg/m², folded 0.04 m every 0.15 m.</summary>
        internal const float CurtainWidth = 1f, CurtainHeight = 2f, CurtainKgPerSquareMetre = 0.3f, CurtainPleat = 0.04f, CurtainWavelength = 0.15f;

        internal static string CurtainPath => $"{Folder}/Curtain.prefab";
        internal static string ClotheslinePath => $"{Folder}/Clothesline.prefab";

        /// <summary>
        /// Room 1's clothesline (spec §6.4): 2.2 m between posts, 1.8 m up, 3% slack; two cotton sheets (1.4 × 1.1 m, 0.15 kg/m², 3 pegs)
        /// and two terry towels (0.7 × 0.6 m, 0.4 kg/m², 2 pegs). They are longer than the line is, so they hang overlapping, each
        /// 8 cm in front of the last, and a cut anywhere near the middle takes all four down.
        /// </summary>
        internal static ClothesLineSpec Room1Line(Material sheet, Material towel)
        {
            HungCloth Sheet(float from, float depth) => new HungCloth { from = from, width = 1.4f, height = 1.1f, fabric = sheet, kgPerSquareMetre = 0.15f, depth = depth, pegs = new[] { 0.08f, 0.5f, 0.92f } };
            HungCloth Towel(float from, float depth) => new HungCloth { from = from, width = 0.7f, height = 0.6f, fabric = towel, kgPerSquareMetre = 0.4f, depth = depth, pegs = new[] { 0.15f, 0.85f } };
            return new ClothesLineSpec
            {
                postDistance = 2.2f, lineHeight = 1.8f, slack = 0.03f,
                hung = new[] { Sheet(0.1f, -0.12f), Sheet(0.7f, -0.04f), Towel(0.45f, 0.04f), Towel(1.05f, 0.12f) },
            };
        }

        /// <summary>The curtain panel's prefab (a pleated velvet grid on rings), built if it doesn't exist yet. Null, with the problem, if it can't be.</summary>
        internal static GameObject EnsureCurtain(out bool built, out string problem)
        {
            built = false;
            problem = null;
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(CurtainPath);
            if (existing != null) return existing;
            Material velvet = FabricContent.MaterialFor("velvet");
            if (velvet == null) { problem = "Curtain: there is no velvet material"; return null; }
            var root = new GameObject("Curtain");
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshRenderer>().sharedMaterial = velvet;
            SoftCloth cloth = root.AddComponent<SoftCloth>();
            cloth.shape = ClothShapeKind.Grid;
            cloth.size = new Vector3(CurtainWidth, CurtainHeight, 0f);
            cloth.kgPerSquareMetre = CurtainKgPerSquareMetre;
            cloth.pins = ClothPins.TopRow;
            cloth.fabric = velvet;
            cloth.cuttable = true;
            cloth.pleatAmplitude = CurtainPleat;
            cloth.pleatWavelength = CurtainWavelength;
            cloth.highResolution = 40; // 3 particles to a fold across, 0.05 m down
            cloth.minResolution = 16;
            // the rings: the pinned top row follows this child, which the room parents to the rod
            var rings = new GameObject("Rings");
            rings.transform.SetParent(root.transform, false);
            ClothAttachment attach = rings.AddComponent<ClothAttachment>();
            attach.cloth = cloth;
            attach.end = ClothAttachEnd.AllPinned;
            return SaveRoot(root, CurtainPath, "Curtain", out built, out problem);
        }

        /// <summary>The clothesline's prefab (<see cref="Room1Line"/> on one SoftCloth), built if it doesn't exist yet.</summary>
        internal static GameObject EnsureClothesLine(out bool built, out string problem)
        {
            built = false;
            problem = null;
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ClotheslinePath);
            if (existing != null) return existing;
            Material cotton = FabricContent.MaterialFor("cotton"), terry = FabricContent.MaterialFor("terry");
            if (cotton == null || terry == null) { problem = "Clothesline: there is no cotton or terry material"; return null; }
            var root = new GameObject("Clothesline");
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshRenderer>().sharedMaterial = cotton;
            SoftCloth cloth = root.AddComponent<SoftCloth>();
            cloth.shape = ClothShapeKind.ClothesLine;
            cloth.pins = ClothPins.Ends;
            cloth.cuttable = true;
            cloth.fabric = cotton;
            cloth.line = Room1Line(cotton, terry);
            cloth.highResolution = 24;
            cloth.minResolution = 10;
            CordTube cord = root.AddComponent<CordTube>(); // the line itself has no triangles: draw it as a thin cord
            cord.cloth = cloth;
            cord.radius = 0.003f;
            cord.material = cotton;
            return SaveRoot(root, ClotheslinePath, "Clothesline", out built, out problem);
        }

        /// <summary>A pillow (spec §6.4): 0.5 × 0.7 × 0.15 m, a 0.2 kg/m² cotton shell and 0.45 kg of fill, cotton or feathers.</summary>
        internal static string PillowPath(StuffingKind fill) => $"{Folder}/Pillow_{(fill == StuffingKind.Feathers ? "feathers" : "cotton")}.prefab";

        internal static string DuvetPath => $"{Folder}/Duvet.prefab";

        internal static GameObject EnsurePillow(StuffingKind fill, out bool built, out string problem)
        {
            built = false;
            problem = null;
            if (fill != StuffingKind.Cotton && fill != StuffingKind.Feathers) { problem = "a pillow is filled with cotton or feathers"; return null; }
            string path = PillowPath(fill);
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            Material cotton = FabricContent.MaterialFor("cotton");
            if (cotton == null) { problem = "Pillow: there is no cotton material"; return null; }
            var root = new GameObject("Pillow");
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshRenderer>().sharedMaterial = cotton;
            SoftCloth cloth = root.AddComponent<SoftCloth>();
            cloth.shape = ClothShapeKind.Pillow;
            cloth.size = new Vector3(0.5f, 0.15f, 0.7f);
            cloth.kgPerSquareMetre = 0.2f;
            cloth.fillKg = 0.45f;
            cloth.pins = ClothPins.None;
            cloth.fabric = cotton;
            cloth.cuttable = true;
            cloth.stuffing = fill;
            cloth.highResolution = 16;
            cloth.minResolution = 8;
            return SaveRoot(root, path, "Pillow", out built, out problem);
        }

        /// <summary>
        /// The duvet (spec §6.4): a 2 × 2 m satin grid at 0.4 kg/m², pinned nowhere, cotton inside. The room drops it 0.3 m above
        /// the mattress and lets it settle (Task 6); here it is flat.
        /// </summary>
        internal static GameObject EnsureDuvet(out bool built, out string problem)
        {
            built = false;
            problem = null;
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(DuvetPath);
            if (existing != null) return existing;
            Material satin = FabricContent.MaterialFor("satin");
            if (satin == null) { problem = "Duvet: there is no satin material"; return null; }
            var root = new GameObject("Duvet");
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshRenderer>().sharedMaterial = satin;
            SoftCloth cloth = root.AddComponent<SoftCloth>();
            cloth.shape = ClothShapeKind.Grid;
            cloth.size = new Vector3(2f, 2f, 0f);
            cloth.kgPerSquareMetre = 0.4f;
            cloth.pins = ClothPins.None;
            cloth.fabric = satin;
            cloth.cuttable = true;
            cloth.stuffing = StuffingKind.Cotton;
            cloth.highResolution = 24;
            cloth.minResolution = 10;
            root.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // a grid hangs down its −up: lying flat, it faces up
            return SaveRoot(root, DuvetPath, "Duvet", out built, out problem);
        }

        static GameObject SaveRoot(GameObject root, string path, string what, out bool built, out string problem)
        {
            built = false;
            problem = null;
            RageRoomSetup.EnsureFolder(Folder);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            if (prefab == null) { problem = $"{what}: the prefab could not be saved"; return null; }
            built = true;
            return prefab;
        }

        /// <summary>Whether this manifest is one SoftBuilder makes (a cloth, pillow or rope).</summary>
        internal static bool Builds(ModelManifest m)
            => m != null && m.HasSoft && (m.soft.kind == "cloth" || m.soft.kind == "pillow" || m.soft.kind == "rope");

        internal static string PrefabPath(ModelManifest m) => $"{Folder}/{m.id}.prefab";

        /// <summary>The item's SoftCloth prefab, built if it doesn't exist yet. Null, with the problem, if it can't be.</summary>
        internal static GameObject EnsureSoft(ModelManifest m, out bool built, out string problem)
        {
            built = false;
            problem = null;
            if (!Builds(m))
            {
                problem = m == null ? "there is no manifest" : $"{m.id} is not a cloth, pillow or rope";
                return null;
            }
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(m));
            if (existing != null) return existing;

            ModelManifest.Soft soft = m.soft;
            Material fabric = null;
            if (!string.IsNullOrEmpty(soft.fabric))
            {
                fabric = FabricContent.MaterialFor(soft.fabric);
                if (fabric == null)
                {
                    problem = $"{m.id}: '{soft.fabric}' is not a fabric (one of {string.Join(", ", FabricContent.Fabrics)})";
                    return null;
                }
            }

            var root = new GameObject(m.id);
            root.AddComponent<MeshFilter>();
            root.AddComponent<MeshRenderer>();
            SoftCloth cloth = root.AddComponent<SoftCloth>();
            cloth.kgPerSquareMetre = soft.kgPerSquareMetre;
            cloth.fabric = fabric;
            cloth.cuttable = true;
            cloth.stuffing = StuffingOf(m);
            switch (soft.kind)
            {
                case "cloth":
                    cloth.shape = ClothShapeKind.Grid;
                    cloth.size = new Vector3(soft.size.x, soft.size.y, 0f);
                    cloth.pins = ClothPins.TopRow;
                    break;
                case "rope":
                    cloth.shape = ClothShapeKind.Rope;
                    cloth.size = new Vector3(soft.size.x, 0f, 0f);
                    cloth.pins = ClothPins.Ends;
                    break;
                default: // pillow: its filling is the item's mass less its shell's
                    cloth.shape = ClothShapeKind.Pillow;
                    cloth.size = soft.size;
                    cloth.pins = ClothPins.None;
                    Vector3 s = soft.size;
                    float shell = soft.kgPerSquareMetre * 2f * (s.x * s.y + s.y * s.z + s.x * s.z);
                    cloth.fillKg = Mathf.Max(0f, m.massKg - shell);
                    break;
            }
            if (fabric != null) root.GetComponent<MeshRenderer>().sharedMaterial = fabric;

            RageRoomSetup.EnsureFolder(Folder);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(m));
            Object.DestroyImmediate(root);
            if (prefab == null)
            {
                problem = $"{m.id}: the prefab could not be saved";
                return null;
            }
            built = true;
            return prefab;
        }
    }
}
