using RageRoom;
using UnityEditor;
using UnityEngine;

/// <summary>Fractured prefabs and breakables built in code for the glue-path tests.</summary>
static class Fixtures
{
    /// <summary>Mass properties of a solid box (centred, axis-aligned) of the given size and density.</summary>
    public static MassProperties Box(Vector3 size, float density)
    {
        float v = size.x * size.y * size.z, m = v * density;
        return new MassProperties
        {
            mass = m,
            volume = v,
            centerOfMass = Vector3.zero,
            inertiaTensor = new Vector3(m / 12f * (size.y * size.y + size.z * size.z), m / 12f * (size.x * size.x + size.z * size.z), m / 12f * (size.x * size.x + size.y * size.y)),
            inertiaTensorRotation = Quaternion.identity,
        };
    }

    /// <summary>
    /// A fractured prefab (an asset, not in the scene): a box of <paramref name="size"/> cut into equal cells, each a
    /// Fragment with a box collider and no Rigidbody of its own, glued by a grid BreakGraph (chunks of 2 × 2 × 2).
    /// </summary>
    public static FragmentSet MakeGridSet(string name, Vector3 size, Vector3Int cells, RealMaterial material = RealMaterial.Glass, int[] anchors = null)
    {
        BreakGraph graph = Graphs.Grid(cells.x, cells.y, cells.z, size, new Vector3Int(2, 2, 2), material);
        if (anchors != null) foreach (int a in anchors) graph.pieces[a].anchor = true;
        graph.name = name + "_Graph";
        var cell = new Vector3(size.x / cells.x, size.y / cells.y, size.z / cells.z);
        var root = new GameObject(name + "_Fractured");
        int n = graph.pieces.Length;
        var fragments = new Fragment[n];
        for (int i = 0; i < n; i++)
        {
            var piece = new GameObject(graph.pieces[i].name);
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = graph.pieces[i].centroid;
            piece.AddComponent<BoxCollider>().size = cell;
            Fragment f = piece.AddComponent<Fragment>();
            f.VolumeFraction = 1f / n;
            f.PieceIndex = i;
            f.LocalMass = Box(cell, MaterialTable.Density(material));
            fragments[i] = f;
        }
        FragmentSet set = root.AddComponent<FragmentSet>();
        set.EditorSetup(fragments, size);
        set.EditorSetGraph(graph);
        if (!AssetDatabase.IsValidFolder("Assets/_Tests")) AssetDatabase.CreateFolder("Assets", "_Tests");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Tests/" + name + "_Fractured.prefab");
        Object.DestroyImmediate(root);
        return prefab.GetComponent<FragmentSet>();
    }

    /// <summary>A glue profile: bond strength (N·s/m²), falloff λ (m), crack share; the rest at 3.2's defaults.</summary>
    public static BreakableMaterialProfile Glue(float bondStrength, float falloff, float crackShare = 0f, float dustVolume = 0f)
    {
        var p = ScriptableObject.CreateInstance<BreakableMaterialProfile>();
        p.name = "Fixture Glue";
        p.bondStrength = bondStrength;
        p.loadFalloff = falloff;
        p.crackShare = crackShare;
        p.dustVolume = dustVolume;
        p.impactSplash = 0f;
        p.scatterSpeed = 0f;
        p.tumble = 0f;
        p.minFragmentMass = 0.002f;
        return p;
    }

    static readonly System.Collections.Generic.Dictionary<string, FragmentSet> s_sets = new System.Collections.Generic.Dictionary<string, FragmentSet>();

    /// <summary>
    /// A breakable box in the scene: collider, renderer, a Rigidbody of <paramref name="mass"/> kg (no gravity, so it
    /// stays put), and a grid-fractured prefab with its graph (shared by every breakable of the same name).
    /// </summary>
    public static Breakable MakeGridBreakable(string name, Vector3 size, Vector3Int cells, BreakableMaterialProfile profile,
        Vector3 at = default, float mass = 1f, int[] anchors = null)
    {
        string key = name + size + cells + (anchors == null ? "" : string.Join(",", anchors));
        if (!s_sets.TryGetValue(key, out FragmentSet prefab) || prefab == null)
        {
            prefab = MakeGridSet(name + "_" + s_sets.Count, size, cells, RealMaterial.Glass, anchors);
            s_sets[key] = prefab;
        }
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = at;
        go.AddComponent<BoxCollider>().size = size;
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>();
        var body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.useGravity = false;
        var b = go.AddComponent<Breakable>();
        b.profile = profile;
        b.fracturedPrefab = prefab;
        b.graph = prefab.Graph;
        b.spawnGracePeriod = 0f;
        go.SetActive(true);
        return b;
    }

    /// <summary>Forget cached prefabs (each test starts a fresh project).</summary>
    public static void Reset() => s_sets.Clear();

    /// <summary>
    /// A chair built the way real ones are (3.2's, which 4.0's room no longer has): a seat, four legs and a backrest, each its
    /// own rigid body, held together by Fixed Joints. The Assembly component lets a hard blow snap a part off.
    /// </summary>
    public static GameObject MakeJointedChair(Vector3 position, Quaternion rotation)
    {
        var root = new GameObject("Wooden Chair (jointed)");
        root.transform.position = position;
        root.transform.rotation = rotation;
        Rigidbody seat = ChairPart(root.transform, "Seat", new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.04f, 0.42f), 2f);
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -0.18f : 0.18f;
            float z = (i < 2) ? -0.18f : 0.18f;
            Rigidbody leg = ChairPart(root.transform, "Leg " + (i + 1), new Vector3(x, 0.215f, z), new Vector3(0.04f, 0.43f, 0.04f), 0.45f);
            leg.gameObject.AddComponent<FixedJoint>().connectedBody = seat;
        }
        Rigidbody back = ChairPart(root.transform, "Backrest", new Vector3(0f, 0.72f, -0.195f), new Vector3(0.42f, 0.5f, 0.03f), 1.2f);
        back.gameObject.AddComponent<FixedJoint>().connectedBody = seat;

        var assembly = root.AddComponent<Assembly>(); // added last, so it finds every part and joint when the game starts
        assembly.profile = RageRoom.EditorTools.DefaultContent.Profile(RageRoom.EditorTools.DefaultContent.WoodHeavy);
        assembly.jointStrength = 8f;     // dowel and glue: a hard real bat swing (12-15 N·s) snaps a part off, a tap does not
        assembly.fallToughness = 3.75f;  // falls still need the 30 N·s they always did (8 x 3.75)
        return root;
    }

    static Rigidbody ChairPart(Transform parent, string name, Vector3 localPosition, Vector3 size, float mass)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube); // comes with a BoxCollider
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = size;
        part.AddComponent<ImpactSurface>().hardness = 0.65f;
        var body = part.AddComponent<Rigidbody>();
        body.mass = mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return body;
    }
}
