using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds the arsenal from <see cref="WeaponCatalog"/> (spec §6.6): each weapon's item (the model with its collision and
    /// real mass, by <see cref="ItemBuilder"/>), its <see cref="WeaponDef"/> (mass, balance and grip measured from that item,
    /// the menu bars worked out from the physics), and, for a swung weapon, the one in your hands: the model itself, held by
    /// its grip, along the arm, with its edge leading. No weapon is made of primitives.
    /// </summary>
    internal static class WeaponBuilder
    {
        internal const string DefsFolder = RageRoomSetup.Root + "/ScriptableObjects/Weapons";

        /// <summary>The quarter-turn (degrees about the weapon's length) that brings its leading side down for an overhead chop.</summary>
        const float ChopRoll = 90f;

        /// <summary>What a model's own space is, as the hands hold it: its length (+Y) along the arm (+Z), its leading side to -X.</summary>
        internal struct Hold
        {
            public Quaternion rotation;      // model space -> weapon space
            public Vector3 grip;             // the grip in weapon space (the origin the hand sees)
            public Vector3 offset;           // where the model's origin sits in weapon space
        }

        /// <summary>
        /// Builds (or finds) the items and definitions of the whole catalogue and works out the menu bars. 'problems' lists
        /// what could not be built; a weapon that couldn't is missing from the result, not half made.
        /// </summary>
        internal static WeaponDef[] EnsureAll(out List<string> problems)
        {
            problems = new List<string>();
            var defs = new List<WeaponDef>();
            foreach (WeaponCatalog.Entry entry in WeaponCatalog.All)
            {
                WeaponDef def = EnsureDef(entry, out string problem);
                if (def == null) problems.Add($"{entry.id}: {problem}");
                else defs.Add(def);
            }
            WeaponPhysics.MenuStats(defs);
            foreach (WeaponDef def in defs) EditorUtility.SetDirty(def);
            return defs.ToArray();
        }

        internal static WeaponDef EnsureDef(WeaponCatalog.Entry entry, out string problem)
        {
            problem = null;
            var variants = new List<GameObject>();
            ModelManifest first = null;
            for (int v = 0; v < entry.models.Length; v++)
            {
                if (!ItemBuilder.TryLoad(entry.ManifestPath(v), out ModelManifest m, out string error)) { problem = error; return null; }
                GameObject item = ItemBuilder.EnsureItem(m, out _, out string built);
                if (item == null) { problem = built; return null; }
                variants.Add(item);
                if (v == 0) first = m;
            }
            RealBody body = variants[0].GetComponent<RealBody>();
            if (body == null) { problem = "its item has no real body"; return null; }

            string path = $"{DefsFolder}/{entry.id}.asset";
            var def = AssetDatabase.LoadAssetAtPath<WeaponDef>(path);
            if (def == null)
            {
                RageRoomSetup.EnsureFolder(DefsFolder);
                def = ScriptableObject.CreateInstance<WeaponDef>();
                AssetDatabase.CreateAsset(def, path);
            }
            def.id = entry.id;
            def.displayName = entry.displayName;
            def.blurb = WeaponCatalog.Blurb(entry.id);
            def.kind = entry.kind;
            def.group = entry.group;
            def.prefab = variants[0];
            def.variants = entry.models.Length > 1 ? variants.ToArray() : new GameObject[0];
            def.thumbnail = LoadThumbnail($"{first.folder}/{first.weapon.thumbnail}");
            MassProperties p = body.massProperties;
            def.mass = p.mass;
            def.grip = first.weapon.grip;
            def.sweetSpot = first.weapon.sweetSpot;
            def.gripInertia = entry.Swung ? WeaponPhysics.GripInertia(p, first.weapon.grip, WeaponPhysics.SwingAxis(first.Size)) : 0f;
            def.credit = Credit(first, entry);
            AudioContent.GiveVoice(def);
            if (!HandsBuilder.Fill(def, entry.ModelId(0), out string gripProblem)) Debug.LogError("Rage Room: " + entry.id + ": " + gripProblem);
            return def;
        }

        /// <summary>
        /// The menu picture: a PNG with a transparent background (the card draws its own), so it is imported with alpha as
        /// transparency and without mipmaps (it is drawn at one size, crisp).
        /// </summary>
        static Texture2D LoadThumbnail(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer && (!importer.alphaIsTransparency || importer.mipmapEnabled))
            {
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string Credit(ModelManifest m, WeaponCatalog.Entry entry)
        {
            string credit = $"{m.displayName}: {m.source}, {m.licence}";
            return entry.models.Length > 1 ? credit + " (and its siblings)" : credit;
        }

        // ---- The weapon in your hands ------------------------------------------------------------------------

        /// <summary>The direction a swung weapon leads with, in model space: its edge, a set side, or else its wider side.</summary>
        static Vector3 LeadAxis(ModelManifest m, WeaponCatalog.Entry entry)
        {
            Vector3 head = entry.leadAxis ?? (m.weapon.HasEdge ? m.weapon.edgeDirection : (m.Size.x >= m.Size.z ? Vector3.right : Vector3.forward));
            head.y = 0f; // across the weapon, not along it
            return head.sqrMagnitude < 1e-8f ? Vector3.forward : head.normalized;
        }

        internal static Hold HoldOf(ModelManifest m, WeaponCatalog.Entry entry)
        {
            Vector3 along = Vector3.up, lead = LeadAxis(m, entry);
            // Turn the model's length onto +Z and its leading side onto -X (the way a sideways swing moves).
            Quaternion look = Quaternion.LookRotation(along, Vector3.Cross(along, -lead));
            Quaternion rotation = Quaternion.Inverse(look);
            Vector3 grip = rotation * m.weapon.grip;
            return new Hold { rotation = rotation, grip = grip, offset = -grip };
        }

        /// <summary>
        /// Makes the weapon you hold: a MeleeWeapon (and a Blade for a cutting one) at the hand, with the model as its look,
        /// strike points along its sweet spot, and everything about its feel worked out from the model.
        /// </summary>
        internal static MeleeWeapon BuildHand(Transform hand, WeaponCatalog.Entry entry, WeaponDef def, out string problem)
        {
            problem = null;
            if (!ItemBuilder.TryLoad(entry.ManifestPath(0), out ModelManifest m, out problem)) return null;
            Hold hold = HoldOf(m, entry);

            var go = new GameObject(entry.displayName);
            go.transform.SetParent(hand, false);
            var weapon = go.AddComponent<MeleeWeapon>();

            // The look: the model, as its item has it, held by the grip. No colliders: hits come from the weapon's sweeps.
            Transform visual = new GameObject("Model Holder").transform;
            visual.SetParent(go.transform, false);
            visual.localRotation = hold.rotation;
            visual.localPosition = hold.offset;
            MetalContent.Apply(AddModelLook(visual, def.prefab), def); // blades shine, and every weapon picks up the room's reflections
            HandsBuilder.Attach(weapon, visual, entry.ModelId(0), entry.id, out string gripProblem);
            if (gripProblem != null) Debug.LogError("Rage Room: " + entry.id + ": " + gripProblem);

            Vector3 size = m.Size;
            Vector3 sweet = hold.rotation * m.weapon.sweetSpot + hold.offset;
            float reach = Mathf.Max(0.15f, sweet.magnitude);
            float effective = WeaponPhysics.EffectiveMass(def.gripInertia, reach);
            float tipZ = m.boundsMax.y - m.weapon.grip.y, length = size.y;

            // Four strike points along the part that hits: a little behind the sweet spot to a little past it, but only on the
            // heavy head where the model names one (a sledgehammer's handle must not touch things before its head does).
            float lo = m.weapon.sweetSpot.y - 0.12f * length, hi = m.weapon.sweetSpot.y + 0.10f * length;
            ModelManifest.MassPart head = HeaviestPart(m);
            if (head != null)
            {
                lo = Mathf.Max(lo, head.boundsMin.y);
                hi = Mathf.Min(hi, head.boundsMax.y);
                if (hi - lo < 0.02f) { lo = head.boundsMin.y; hi = head.boundsMax.y; }
            }
            hi = Mathf.Min(hi, m.boundsMax.y - 0.01f);
            if (hi - lo < 0.02f) { lo = m.weapon.sweetSpot.y - 0.01f; hi = m.weapon.sweetSpot.y + 0.01f; }
            float[] along = { 0.1f, 0.35f, 0.65f, 0.9f };
            var points = new Vector3[along.Length];
            for (int i = 0; i < along.Length; i++)
                points[i] = new Vector3(sweet.x, sweet.y, Mathf.Lerp(lo, hi, along[i]) - m.weapon.grip.y);
            TestRoomBuilder.StrikePoints(weapon, points);

            float across = Mathf.Max(size.x, size.z); // how wide it is where it meets what it hits
            float material = Mathf.Clamp(MaterialTable.Hardness(m.Real), 0.05f, 1f);
            weapon.strikeMass = Mathf.Max(0.05f, def.mass);
            weapon.gripInertia = def.gripInertia;
            weapon.grip = go.transform; // the hand is at the grip: the weapon's own origin
            weapon.hardness = entry.hardness > 0f ? entry.hardness : material;
            weapon.restitution = Mathf.Lerp(0.3f, 0.1f, Mathf.Clamp01(def.mass / 5f)); // a heavy tool dies on impact, a light one rebounds
            weapon.strikeRadius = Mathf.Clamp(across * 0.5f, 0.025f, 0.06f); // half its width: a bat head's 3 cm, a hammer's 6
            weapon.loudImpulse = 5f + 10f * effective;
            weapon.expectedImpulse = HitStrength.Expected(WeaponPhysics.FullSwingImpulse(def.gripInertia, reach, weapon.restitution));
            weapon.swingTimeScale = WeaponPhysics.SwingTimeFactor(def.gripInertia);

            // Swung overhead (looking down at something low), the weapon's leading side, its edge or face, is turned down
            // with a quarter-turn of the wrist, so a blade still goes in edge first and a hammer lands face first.
            weapon.chopWindupPose.z = ChopRoll;
            weapon.chopFollowThroughPose.z = ChopRoll;
            if (entry.overheadOnly)
            {
                // Only ever swung overhead: from raised behind your head, down through the front.
                weapon.idlePose = new Vector3(-35f, 20f, 0f);
                weapon.windupPose = weapon.chopWindupPose = new Vector3(-150f, -12f, ChopRoll);
                weapon.followThroughPose = weapon.chopFollowThroughPose = new Vector3(60f, -14f, ChopRoll);
            }

            if (entry.kind == WeaponKind.Blade) AddBlade(go, m, hold, sweet, length, tipZ, entry);

            // The tool's own sound: wood knocks, metal rings; lighter things higher.
            float pitch = Mathf.Clamp(1.35f - 0.35f * Mathf.Log(1f + effective), 0.7f, 1.3f);
            TestRoomBuilder.Sounds(weapon, m.Real == RealMaterial.Oak ? "Wood_Hit" : "Metal_ToolHit", pitch, pitch * 0.9f + 0.1f);
            TestRoomBuilder.RecordedSounds(weapon, m.Real == RealMaterial.Oak ? "wood" : "metal", entry.kind == WeaponKind.Blade, entry.id == "frying_pan", pitch);
            TestRoomBuilder.AddSwingTrail(weapon);
            return weapon;
        }

        /// <summary>The densest named part of the model (a steel head on an oak handle), or null if it names none.</summary>
        static ModelManifest.MassPart HeaviestPart(ModelManifest m)
        {
            ModelManifest.MassPart best = null;
            float density = 0f;
            if (m.massParts != null)
                foreach (ModelManifest.MassPart part in m.massParts)
                {
                    if (!System.Enum.TryParse(part.material, false, out RealMaterial material)) continue;
                    float d = MaterialTable.Density(material);
                    if (d > density && part.boundsMax.y > part.boundsMin.y + 0.01f) { density = d; best = part; }
                }
            return best;
        }

        static void AddBlade(GameObject go, ModelManifest m, Hold hold, Vector3 sweet, float length, float tipZ, WeaponCatalog.Entry entry)
        {
            var blade = go.AddComponent<Blade>();
            blade.sharpness = WeaponCatalog.Sharpness(entry.id);
            if (m.weapon.HasEdge)
            {
                blade.edgeFrom = hold.rotation * m.weapon.edgeFrom + hold.offset;
                blade.edgeTo = hold.rotation * m.weapon.edgeTo + hold.offset;
                blade.edgeDirection = hold.rotation * m.weapon.edgeDirection.normalized;
            }
            else
            {
                // The model names no edge: take the half of the length around the sweet spot, facing the way it leads.
                blade.edgeFrom = new Vector3(sweet.x, sweet.y, sweet.z - 0.25f * length);
                blade.edgeTo = new Vector3(sweet.x, sweet.y, Mathf.Min(sweet.z + 0.25f * length, tipZ));
                blade.edgeDirection = Vector3.left;
            }
        }

        /// <summary>A copy of the item's visible model under 'parent', with no colliders.</summary>
        internal static GameObject AddModelLook(Transform parent, GameObject item)
        {
            GameObject copy = Object.Instantiate(item);
            Transform model = null;
            for (int i = 0; i < copy.transform.childCount && model == null; i++)
                if (copy.transform.GetChild(i).name == "Model") model = copy.transform.GetChild(i);
            Transform look = model != null ? model : copy.transform;
            look.SetParent(parent, false);
            if (look != copy.transform) Object.DestroyImmediate(copy);
            foreach (Collider collider in look.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            return look.gameObject;
        }
    }
}
