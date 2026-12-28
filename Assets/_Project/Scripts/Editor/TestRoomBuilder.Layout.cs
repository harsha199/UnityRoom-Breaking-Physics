using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Puts the room's things where the layout file says (RoomLayout, Assets/_Project/Data/Rooms/NeonRoom.layout.json).
    /// Each item's prefab is built from its manifest, or the one already built is used as you left it (ItemBuilder.EnsureItem);
    /// an item whose folder isn't in the project is skipped and named in the room's dialog, so a trimmed project still builds.
    /// Every copy in the scene is named by its display name, in a group for its zone.
    /// </summary>
    public static partial class TestRoomBuilder
    {
        /// <summary>The Poly Haven models: Assets/Models/PolyHaven/&lt;item&gt;/ (the first-run offer asks whether they are in the project).</summary>
        public const string FreeModelsFolder = "Assets/Models/PolyHaven";
        const string LampId = "modern_ceiling_lamp_01";
        const float RestGap = 0.001f; // things go 1 mm above what they stand on, and settle onto it
        const float RowGap = 0.02f;   // between the copies of a row
        const float PileTurn = 25f;   // each copy of a pile is turned this much more than the one under it

        // The gym mat in front of the weapon rack (the rest of the floor is bare concrete): things inside it stand on its top.
        static readonly Vector3 GymMatCentre = new Vector3(0f, 0.01f, -4.1f);
        static readonly Vector3 GymMatSize = new Vector3(5f, 0.02f, 1.8f);

        /// <summary>The height of the floor at a spot: the mat's top on the mat, 0 elsewhere.</summary>
        static float FloorHeightAt(float x, float z)
            => Mathf.Abs(x - GymMatCentre.x) <= GymMatSize.x * 0.5f && Mathf.Abs(z - GymMatCentre.z) <= GymMatSize.z * 0.5f
                ? GymMatCentre.y + GymMatSize.y * 0.5f : 0f;

        /// <summary>Tell every Breakable in a placed item which layout item it is, so the damage bill can price it.</summary>
        static void Price(GameObject instance, string id)
        {
            foreach (Breakable b in instance.GetComponentsInChildren<Breakable>(true))
                if (string.IsNullOrEmpty(b.itemId)) b.itemId = id;
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        }

        sealed class Placed
        {
            public string id;
            public GameObject instance;
        }

        /// <summary>
        /// Puts every item of the layout into the room. Returns the lines for the room's dialog (empty if the layout was
        /// read and everything in it was placed without a word to say).
        /// </summary>
        static string PlaceLayout(RoomLayout layout, Transform props, Material lampGlobe, out int placedCount)
        {
            placedCount = 0;
            var groups = new Dictionary<string, Transform>();
            var placed = new List<Placed>();
            s_tutorialSources.Clear();
            var missing = new List<string>();
            var problems = new List<string>();
            var stacks = new List<GameObject>(); // plates and glasses that stand in piles or on shelves: they settle together
            int built = 0;
            ModelManifest manifest = null;
            bool lampLit = false;
            foreach (RoomLayout.ZoneSpec zone in layout.zones) // every zone has its group, empty ones too
            {
                var group = new GameObject(zone.name).transform;
                group.SetParent(props, false);
                groups[zone.name] = group;
            }

            try
            {
                for (int i = 0; i < layout.items.Length; i++)
                {
                    RoomLayout.ItemSpec spec = layout.items[i];
                    EditorUtility.DisplayProgressBar("Rage Room", "Room: " + spec.item, (float)i / layout.items.Length);
                    if (missing.Contains(spec.item)) continue;

                    // A thing the soft builder makes (a curtain, the clothesline, a pillow, the duvet) has no manifest; anything else is a model.
                    string id = spec.item, displayName;
                    bool hung = spec.standKind == RoomLayout.StandKind.Hang;
                    GameObject prefab;
                    bool wasBuilt;
                    string problem;
                    if (SoftBuilder.IsPseudo(spec.item))
                    {
                        prefab = SoftBuilder.EnsurePseudo(spec.item, out wasBuilt, out problem);
                        displayName = SoftBuilder.PseudoName(spec.item);
                        if (prefab == null) { missing.Add(spec.item); continue; } // a fabric it needs isn't in the project: listed with the missing items
                    }
                    else
                    {
                        string manifestPath = RoomLayout.ManifestPath(spec.item);
                        if (manifestPath == null) { missing.Add(spec.item); continue; }
                        if (!ItemBuilder.TryLoad(manifestPath, out ModelManifest loaded, out string error))
                        {
                            problems.Add($"{spec.item}: {error}");
                            continue;
                        }
                        manifest = loaded;
                        prefab = SoftBuilder.PrefabForRoom(manifest, hung, out wasBuilt, out problem);
                        displayName = manifest.displayName.Length > 0 ? manifest.displayName : manifest.id;
                    }
                    if (problem != null) problems.Add($"{spec.item}: {problem}");
                    if (prefab == null) continue;
                    if (wasBuilt) built++;

                    if (!groups.TryGetValue(spec.zone, out Transform group))
                    {
                        group = new GameObject(spec.zone).transform;
                        group.SetParent(props, false);
                        groups[spec.zone] = group;
                    }

                    if (spec.stack == "tower")
                    {
                        GameObject table = HostFor(placed, spec);
                        if (table == null) { problems.Add($"{spec.item}: its tower has no {spec.host} to stand on"); continue; }
                        List<GameObject> tower = ChampagneTower.Build(table.transform, LevelBudgets.ChampagneTiers, out string towerProblem);
                        if (tower == null) { problems.Add($"{spec.item}: {towerProblem}"); continue; }
                        // The table starts asleep too: an awake table wakes the glasses on it, and the tower creeps until one falls.
                        var tableBody = table.GetComponent<RealBody>();
                        if (tableBody != null) { tableBody.startAsleep = true; PrefabUtility.RecordPrefabInstancePropertyModifications(tableBody); }
                        int stackId = placedCount + 1; // one number per tower
                        foreach (GameObject coupe in tower)
                        {
                            StackHold hold = coupe.GetComponent<StackHold>();
                            if (hold == null) hold = coupe.AddComponent<StackHold>();
                            hold.stack = stackId;
                        }
                        foreach (GameObject coupe in tower) { placed.Add(new Placed { id = id, instance = coupe }); placedCount++; Price(coupe, id); }
                        continue;
                    }

                    // Where the copies rest: on the floor (or the mat), on what the item stands on, or nowhere (fixed).
                    float baseHeight = 0f;
                    if (spec.standKind == RoomLayout.StandKind.Floor) baseHeight = FloorHeightAt(spec.position.x, spec.position.z);
                    else if (spec.standKind == RoomLayout.StandKind.On)
                    {
                        GameObject host = HostFor(placed, spec);
                        if (host == null) baseHeight = FloorHeightAt(spec.position.x, spec.position.z); // its host isn't in the project: it stands on the floor
                        else if (spec.shelf >= 0) baseHeight = host.transform.position.y + layout.ShelfTops(spec.host)[spec.shelf];
                        else baseHeight = Top(host);
                    }

                    var copies = new List<GameObject>();
                    float rowWidth = 0f; // a copy's reach along its row
                    for (int k = 0; k < spec.count; k++)
                    {
                        float yaw = spec.yaw + (spec.stack == "pile" ? k * PileTurn : 0f);
                        Vector3 position = spec.standKind == RoomLayout.StandKind.Fixed || spec.standKind == RoomLayout.StandKind.Wall
                            ? spec.position : new Vector3(spec.position.x, 0f, spec.position.z);
                        if (hung) position = HangPosition(spec, prefab, yaw);
                        GameObject instance = Place(prefab, group, position, yaw);
                        instance.name = displayName;
                        if (hung) SetDrop(instance, spec.drop);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(instance);

                        if (spec.stack == "row" && spec.count > 1)
                        {
                            // Side by side along the item's own width, centred on the position.
                            if (k == 0) rowWidth = WorldWidth(instance, instance.transform.right);
                            instance.transform.position += instance.transform.right * ((k - (spec.count - 1) * 0.5f) * (rowWidth + RowGap));
                            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                        }
                        switch (spec.standKind)
                        {
                            case RoomLayout.StandKind.Fixed:
                            case RoomLayout.StandKind.Wall:
                                FixInPlace(instance);
                                break;
                            case RoomLayout.StandKind.Hang:
                                break; // it swings on its rope from the first frame (HangingRope frees its body)
                            default:
                                RestOn(instance, spec.stack == "pile" && k > 0 ? Top(copies[k - 1]) : baseHeight);
                                break;
                        }
                        if (spec.stack == "pile" || spec.shelf >= 0)
                        {
                            MakeStacked(instance);
                            stacks.Add(instance);
                        }
                        copies.Add(instance);
                        placed.Add(new Placed { id = id, instance = instance });
                        placedCount++;
                        RememberForTutorial(id, instance);
                        Price(instance, id);

                        if (id == LampId)
                        {
                            LightUp(instance, lampGlobe);
                            lampLit = true;
                        }
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            ItemBehaviours.Wire(placed.Where(p => p.id == ItemBehaviours.Door).Select(p => p.instance),
                                placed.Where(p => p.id == ItemBehaviours.Dishwasher).Select(p => p.instance)); // the door hangs from its dishwasher
            VehicleWiring.Wire(placed.Select(p => new KeyValuePair<string, GameObject>(p.id, p.instance)).ToList()); // cars stand on tyres that can go flat
            HangCurtainsOnRods(placed);
            AddSoftColliders(placed);
            ResolveSpawnOverlaps(placed, problems);
            EditorSettle.Settle(stacks); // the shelves' plates come to rest in PhysX's own poses, and start asleep

            var text = new System.Text.StringBuilder();
            text.Append($"Placed {placedCount} things from the room layout ({System.IO.Path.GetFileName(RoomLayout.Path)})");
            text.Append(built > 0 ? $", building {built} item prefabs.\n" : ".\n");
            if (lampLit) text.AppendLine("Try the hanging lamp over the dining table: smash it and its light goes out.");
            if (missing.Count > 0) text.AppendLine($"Not found: {string.Join(", ", missing.Distinct())}. Docs/BREAKABLE_MODELS.md says where models go.");
            foreach (string problem in problems) text.AppendLine("Check " + problem);
            text.AppendLine();
            return text.ToString();
        }

        /// <summary>
        /// Cloth only rests on <see cref="SoftCollider"/>s (the room's walls and floor, and these), never on PhysX colliders. Every
        /// upholstered surface that stands in the room (the mattress, the sofa's seat, the ottoman) gets a box the size of its
        /// model, so the pillows and the duvet lie on the bed instead of falling through it.
        /// </summary>
        static void AddSoftColliders(List<Placed> placed)
        {
            foreach (Placed p in placed)
            {
                if (p.instance == null || p.instance.GetComponentInChildren<SoftSurface>(true) == null) continue;
                if (p.instance.GetComponentInChildren<HangingRope>(true) != null) continue; // a hung bag swings: it is no shelf
                if (p.instance.GetComponentInChildren<SoftCollider>(true) != null || !TryExtent(p.instance, out Bounds b)) continue;
                var go = new GameObject(p.id + " soft collider");
                go.transform.SetParent(p.instance.transform, false);
                go.transform.position = b.center;
                go.transform.rotation = Quaternion.identity;
                SoftCollider box = go.AddComponent<SoftCollider>();
                box.shape = SoftColliderShape.Box;
                Vector3 scale = go.transform.lossyScale;
                box.size = new Vector3(b.size.x / Mathf.Max(scale.x, 1e-4f), b.size.y / Mathf.Max(scale.y, 1e-4f), b.size.z / Mathf.Max(scale.z, 1e-4f));
            }
        }

        /// <summary>A curtain's rings are held by the rod nearest to it (the rings follow the rod if the rod is smashed away).</summary>
        static void HangCurtainsOnRods(List<Placed> placed)
        {
            foreach (Placed curtain in placed.Where(p => p.id == "curtain"))
            {
                Transform rings = curtain.instance.transform.Find("Rings");
                if (rings == null) continue;
                Transform best = null;
                float bestDistance = float.MaxValue;
                foreach (Placed rod in placed.Where(p => p.id == "curtain_rod"))
                {
                    float d = (rod.instance.transform.position - curtain.instance.transform.position).sqrMagnitude;
                    if (d < bestDistance) { bestDistance = d; best = rod.instance.transform; }
                }
                if (best == null) continue;
                // Unity refuses to move a child of a prefab instance elsewhere; the curtain in the scene is its own copy, so unpack it first
                if (PrefabUtility.IsPartOfPrefabInstance(curtain.instance) && PrefabUtility.IsOutermostPrefabInstanceRoot(curtain.instance))
                    PrefabUtility.UnpackPrefabInstance(curtain.instance, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                rings.SetParent(best, true);
            }
        }

        /// <summary>The copy of the item an item stands on that is nearest to it (the highest, for a pile). Null if none is placed.</summary>
        static GameObject HostFor(List<Placed> placed, RoomLayout.ItemSpec spec)
        {
            GameObject best = null;
            float bestDistance = float.MaxValue, bestTop = 0f;
            foreach (Placed p in placed)
            {
                if (p.id != spec.host) continue;
                Vector3 at = p.instance.transform.position;
                float distance = (at.x - spec.position.x) * (at.x - spec.position.x) + (at.z - spec.position.z) * (at.z - spec.position.z);
                float top = Top(p.instance);
                if (distance < bestDistance - 1e-6f || (Mathf.Abs(distance - bestDistance) <= 1e-6f && top > bestTop))
                {
                    best = p.instance;
                    bestDistance = distance;
                    bestTop = top;
                }
            }
            return best;
        }

        /// <summary>How far an object reaches along a horizontal direction, from its renderers' bounds.</summary>
        static float WorldWidth(GameObject instance, Vector3 direction)
        {
            if (!TryExtent(instance, out Bounds bounds)) return 0f;
            return Mathf.Abs(direction.x) * bounds.size.x + Mathf.Abs(direction.z) * bounds.size.z;
        }

        /// <summary>A linked copy of a prefab (or model) in the room: its pivot at 'position', turned 'yaw' degrees.</summary>
        internal static GameObject Place(GameObject prefab, Transform parent, Vector3 position, float yaw)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = position;
            instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation; // a duvet is made lying down: keep that
            // Changes a script makes to a prefab's copy are kept with the scene only once recorded as overrides.
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            return instance;
        }

        /// <summary>Moves it up or down so its lowest point is just above 'height'; it settles onto it when you press Play.</summary>
        static void RestOn(GameObject instance, float height)
        {
            if (!TryExtent(instance, out Bounds extent)) return;
            instance.transform.position += Vector3.up * (height + RestGap - extent.min.y);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        }

        static float Top(GameObject instance) => TryExtent(instance, out Bounds extent) ? extent.max.y : instance.transform.position.y;

        /// <summary>
        /// Where a thing is in the room before Play: its renderers' bounds, and for cloth (whose mesh is made when Play starts)
        /// the extent its shape rests in (<see cref="SoftCloth.WorldRestBounds"/>). False if it has neither.
        /// </summary>
        internal static bool TryExtent(GameObject instance, out Bounds bounds)
        {
            bool any = false;
            bounds = default;
            foreach (SoftCloth cloth in instance.GetComponentsInChildren<SoftCloth>(true))
            {
                Bounds b = cloth.WorldRestBounds();
                if (any) bounds.Encapsulate(b); else bounds = b;
                any = true;
            }
            foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetComponent<SoftCloth>() != null) continue; // no mesh yet
                if (any) bounds.Encapsulate(r.bounds); else bounds = r.bounds;
                any = true;
            }
            return any;
        }

        /// <summary>Where a hung item's pivot goes so its hang point is 'drop' metres below the hook (the layout's position).</summary>
        static Vector3 HangPosition(RoomLayout.ItemSpec spec, GameObject prefab, float yaw)
        {
            HangingRope proto = prefab.GetComponent<HangingRope>();
            Vector3 hangPoint = proto != null ? proto.loadHangPoint : Vector3.zero;
            return spec.position + Vector3.down * spec.drop - Quaternion.Euler(0f, yaw, 0f) * hangPoint;
        }

        static void SetDrop(GameObject instance, float drop)
        {
            var rope = instance.GetComponent<HangingRope>();
            if (rope == null) return;
            rope.length = drop;
            PrefabUtility.RecordPrefabInstancePropertyModifications(rope);
        }

        /// <summary>A plate, glass or coupe that is part of a stack: the solver takes extra care over it, and it starts asleep.</summary>
        internal static void MakeStacked(GameObject instance)
        {
            var real = instance.GetComponent<RealBody>();
            if (real == null) return;
            real.bodyClass = BodyClass.Stacked;
            real.startAsleep = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(real);
        }

        /// <summary>Fixed where it is (kinematic) until it breaks; then its pieces fall.</summary>
        static void FixInPlace(GameObject instance)
        {
            var body = instance.GetComponent<Rigidbody>();
            if (body == null || body.isKinematic) return;
            body.isKinematic = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(body);
        }

        /// <summary>
        /// The hanging lamp lights the dining corner: its globe glows, and a warm light inside it lights the table. Both
        /// belong to the lamp itself, so when the globe is smashed (and put away) its light goes out with it.
        /// </summary>
        static void LightUp(GameObject lamp, Material glow)
        {
            Renderer[] renderers = lamp.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            Bounds globe = renderers[0].bounds;
            foreach (Renderer r in renderers)
            {
                globe.Encapsulate(r.bounds);
                if (glow == null) continue;
                r.sharedMaterials = Enumerable.Repeat(glow, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }

            var light = new GameObject("Light: hanging lamp").AddComponent<Light>();
            light.transform.SetParent(lamp.transform, false);
            light.transform.position = globe.center;
            light.type = LightType.Point;
            light.color = RoomLook.ColourOf(RoomLook.LampGlobe);
            light.intensity = 2.2f;
            // Down to the table (1.4 m) and the floor under it (2.2 m). Any further and a ceiling tile nearby would be in
            // reach of 5 lights, one more than URP lights a thing with on a phone (2.6 m is the limit).
            light.range = 2.5f;
            light.shadows = LightShadows.None; // the work light casts the room's one shadow
            light.lightmapBakeType = LightmapBakeType.Mixed; // as every neon light: live, and its bounce is baked
        }
    }
}
