using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The eighteen weapons of the arsenal (spec §6.6): which model each is made from and the few things about holding it
    /// that a model can't say. Everything physical (mass, balance, how it swings) is measured from the model by
    /// <see cref="WeaponBuilder"/>; the order here is the order of the wheel and the rack (three rows of six).
    /// </summary>
    internal static class WeaponCatalog
    {
        internal sealed class Entry
        {
            /// <summary>The arsenal id ("baseball_bat", "stones").</summary>
            public string id;
            public string displayName;
            public WeaponGroup group;
            public WeaponKind kind;
            /// <summary>The models it is made of, as "folder/model id" under Assets/Models; the first is the one shown. Several for stones and balls.</summary>
            public string[] models;
            /// <summary>0 = from the model's material (MaterialTable.Hardness); else this hardness, where a swing was calibrated against it.</summary>
            public float hardness;
            /// <summary>The model-space direction the weapon leads with when swung (a pan's flat face); null = its edge, or the wider side.</summary>
            public Vector3? leadAxis;
            /// <summary>Swung only overhead, from behind the head (a sledgehammer is too heavy to swing round sideways).</summary>
            public bool overheadOnly;

            public bool Swung => kind == WeaponKind.Blunt || kind == WeaponKind.Blade;
            public string ModelId(int variant) => models[variant].Substring(models[variant].LastIndexOf('/') + 1);
            public string ManifestPath(int variant) => $"{Root}/{models[variant]}/{ModelId(variant)}{ItemBuilder.ManifestSuffix}".Replace("//", "/");
        }

        const string Root = "Assets/Models";

        static Entry Smash(string id, string name, string model, float hardness = 0f, Vector3? lead = null, bool overhead = false) => new Entry
        {
            id = id, displayName = name, group = WeaponGroup.Smash, kind = WeaponKind.Blunt, models = new[] { model },
            hardness = hardness, leadAxis = lead, overheadOnly = overhead,
        };

        static Entry Cut(string id, string name, string model) => new Entry
        {
            id = id, displayName = name, group = WeaponGroup.Cut, kind = WeaponKind.Blade, models = new[] { model },
        };

        static Entry Throw(string id, string name, WeaponKind kind, params string[] models) => new Entry
        {
            id = id, displayName = name, group = WeaponGroup.Throw, kind = kind, models = models,
        };

        /// <summary>One line per weapon for the picker's detail pane (WeaponDef.blurb).</summary>
        internal static string Blurb(string id)
        {
            switch (id)
            {
                case "baseball_bat": return "A solid oak bat. Balanced and fast, it breaks glass and ceramics in one clean swing.";
                case "iron_rod": return "A plain iron rod. Long reach and a ringing hit, but slow to bring round.";
                case "crowbar_01": return "Hooked steel. Quick to swing, and its bent end bites into wood and plaster.";
                case "sledgehammer_01": return "Heavy head, long handle. Swing it overhead and tables and panels give way.";
                case "ornate_medieval_mace": return "A flanged iron mace. Made for denting and cracking anything hard.";
                case "ornate_war_hammer": return "A war hammer with a spiked back. Punches through thin panels and plates.";
                case "frying_pan": return "A cast iron frying pan. Light enough to swing fast, with a satisfying clang.";
                case "cross_pein_hammer": return "A cross-pein hammer. Short and quick, for small, precise smashes.";
                case "pipe_wrench": return "A heavy pipe wrench. The jaw end hits hard on anything within arm's reach.";
                case "antique_katana_01": return "A long curved blade. One clean slice splits soft things and cuts through wood.";
                case "wooden_handle_saber": return "A light saber with a wooden grip. Quick, long cuts with very little effort.";
                case "machete": return "A broad chopping blade. Cuts through cloth and cushions in one stroke.";
                case "wooden_axe": return "A wood axe. Slow to swing, but it splits boards and bites deep into furniture.";
                case "chef_knife": return "A sharp chef's knife. Short reach, fast hands, and a clean cut through anything soft.";
                case "stones": return "Three kinds of stone. Throw them hard to crack glass and chip ceramics.";
                case "balls": return "A baseball or a football. Throw it, bounce it, and switch type with the toggle.";
                case "bowling_ball": return "A heavy bowling ball. Roll it across the floor and watch what falls.";
                case "korean_fire_extinguisher_01": return "A fire extinguisher. Spray a cloud of foam over everything, then smash the can.";
                default: return "";
            }
        }

        /// <summary>
        /// How keen a blade's edge is in wood (Blade.sharpness): the share of a blow that goes into the cut. Only the axe is made
        /// for it; a sword's thin edge or a kitchen knife binds and skids.
        /// </summary>
        internal static float Sharpness(string id)
        {
            switch (id)
            {
                case "wooden_axe": return 1f;
                case "antique_katana_01": return 0.8f;
                case "chef_knife": return 0.7f;
                case "machete": return 0.7f;
                default: return 0.6f;
            }
        }

        /// <summary>The entry with this arsenal id, or null.</summary>
        internal static Entry Find(string id)
        {
            foreach (Entry entry in All)
                if (entry.id == id) return entry;
            return null;
        }

        /// <summary>The arsenal in order: nine to smash with, five that cut, three to throw, one to spray.</summary>
        internal static readonly Entry[] All =
        {
            // The bat's hardness is the one the Bullet calibration swings with (Docs/PHYSICS_CHECKS.md), not its oak's table value.
            Smash("baseball_bat", "Baseball Bat", "PolyHaven/baseball_bat", hardness: 0.75f),
            Smash("iron_rod", "Iron Rod", "Modelled/iron_rod"),
            Smash("crowbar_01", "Crowbar", "PolyHaven/crowbar_01"),
            Smash("sledgehammer_01", "Sledgehammer", "PolyHaven/sledgehammer_01", overhead: true),
            Smash("ornate_medieval_mace", "Medieval Mace", "PolyHaven/ornate_medieval_mace"),
            Smash("ornate_war_hammer", "War Hammer", "PolyHaven/ornate_war_hammer"),
            Smash("frying_pan", "Frying Pan", "Modelled/frying_pan", lead: Vector3.forward), // the flat face leads
            Smash("cross_pein_hammer", "Cross-Pein Hammer", "PolyHaven/cross_pein_hammer"),
            Smash("pipe_wrench", "Pipe Wrench", "PolyHaven/pipe_wrench"),

            Cut("antique_katana_01", "Katana", "PolyHaven/antique_katana_01"),
            Cut("wooden_handle_saber", "Saber", "PolyHaven/wooden_handle_saber"),
            Cut("machete", "Machete", "PolyHaven/machete"),
            Cut("wooden_axe", "Axe", "PolyHaven/wooden_axe"),
            Cut("chef_knife", "Chef's Knife", "Modelled/chef_knife"),

            Throw("stones", "Stones", WeaponKind.Thrown, "PolyHaven/stone_a", "PolyHaven/stone_b", "PolyHaven/stone_c"),
            Throw("balls", "Balls", WeaponKind.Thrown, "PolyHaven/baseball_01", "PolyHaven/football"),
            Throw("bowling_ball", "Bowling Ball", WeaponKind.Rolled, "Modelled/bowling_ball"),

            new Entry
            {
                id = "korean_fire_extinguisher_01", displayName = "Fire Extinguisher", group = WeaponGroup.Spray, kind = WeaponKind.Spray,
                models = new[] { "PolyHaven/korean_fire_extinguisher_01" },
            },
        };
    }
}
