using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;

// Blade cuts (spec §6.3): which hits count as the edge, and whether the swing has the energy to go through.
static class O_Cuts
{
    // A blade along +y with its edge facing +x.
    static readonly Vector3 Axis = Vector3.up, Edge = Vector3.right;

    static Vector3 Leading(float degreesFromEdge, float speed)
        => Quaternion.AngleAxis(degreesFromEdge, Axis) * Edge * speed;

    [Test]
    static void O19_ACut_PartsOnlyTheSectionTheBladeGoesInto()
    {
        // A chair's four legs all reach the floor, so a level plane at one leg's height crosses all four. The blade
        // only goes into the leg it hit: that leg is cut, the other three stay whole and glued on.
        X_Calibration.Begin();
        Breakable chair = X_Calibration.SpawnBreakable("dining_chair_02");
        BondSolver s = chair.Solver;
        int pieces = s.PieceCount;
        int leg = Enumerable.Range(0, pieces).OrderBy(i => s.PieceCentroid(i).y).First();
        Vector3 at = chair.transform.TransformPoint(s.PieceCentroid(leg));
        var req = new CutRequest { point = at, planeNormal = Vector3.up, bladeVelocity = Vector3.right * 100f, effectiveMass = 10f, swingId = 1 };
        T.Check(chair.Cut(req, out CutResult r) && r.cut, $"the leg is cut (cut {r.cut}, chopped {r.chopped})");
        float area = (0.5f * 10f * 100f * 100f - r.energyLeft) / chair.profile.cutResistance;
        T.Check(area < 0.0025f, $"the blade only goes through one leg ({area * 1e4f:F1} cm² cut)");
        T.Check(s.PieceCount == pieces + 1, $"one piece is sliced ({s.PieceCount - pieces} new)");
        T.Check(s.GroupCount == 2, $"the leg's end comes off and the rest holds together ({s.GroupCount} parts)");
    }

    [Test]
    static void O20_APieceTheCutMisses_StaysGluedToTheHalfItSitsOn()
    {
        // The apple's stem is glued only to the piece under it. A cut down the middle slices that piece and grazes the
        // stem: the stem stays on the half it sits on, so the apple comes apart in two, not three.
        X_Calibration.Begin();
        Breakable apple = X_Calibration.SpawnBreakable("food_apple_01");
        Bounds b = apple.GetComponentsInChildren<Collider>().Select(x => x.bounds).Aggregate((p, x) => { p.Encapsulate(x); return p; });
        var req = new CutRequest { point = b.center, planeNormal = Vector3.right, bladeVelocity = Vector3.forward * 20f, effectiveMass = 0.5f, swingId = 1 };
        T.Check(apple.Cut(req, out CutResult r) && r.cut, $"the apple is cut (cut {r.cut}, chopped {r.chopped})");
        T.Check(apple.Solver.GroupCount == 2, $"into two halves ({apple.Solver.GroupCount} parts)");
    }

    [Test]
    static void O21_AHollowThing_IsCutThroughItsWallsOnly()
    {
        // A gallon jug is a closed shape holding 3.7 litres, but only 0.12 kg of HDPE: the blade cuts its thin walls,
        // not the whole cross-section of its shape (the share of the shape that is material, as the glue uses).
        X_Calibration.Begin();
        Breakable jug = X_Calibration.SpawnBreakable("plastic_bottle_gallon");
        float share = jug.Solver.MaterialVolume / jug.Solver.Graph.TotalVolume;
        T.Check(share < 0.1f, $"(the jug's material is {share:P1} of its shape)");
        Bounds b = jug.GetComponentsInChildren<Collider>().Select(x => x.bounds).Aggregate((p, x) => { p.Encapsulate(x); return p; });
        var req = new CutRequest { point = b.center, planeNormal = Vector3.right, bladeVelocity = Vector3.forward * 100f, effectiveMass = 10f, swingId = 1 };
        T.Check(jug.Cut(req, out CutResult r) && r.cut, $"the jug is cut (cut {r.cut}, chopped {r.chopped})");
        float area = (0.5f * 10f * 100f * 100f - r.energyLeft) / jug.profile.cutResistance;
        T.Check(area < 0.003f, $"through its walls: {area * 1e4f:F1} cm² of plastic, not the shape's whole section");
    }

    [Test]
    static void O01_EdgeHit_NeedsTheEdgeLeading_AtSpeed()
    {
        T.Check(BladeEdge.IsEdgeHit(Edge, Axis, Leading(30f, 8f), out float s1) && Mathf.Abs(s1 - 8f) < 1e-3f,
            $"the edge leading at 30° and 8 m/s counts ({s1:F2} m/s)");
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, Leading(40f, 8f), out _), "40° off the edge doesn't");
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, Leading(30f, 5f), out _), "30° at 5 m/s is too slow");
        // Sliding along the blade adds nothing: 5 m/s at the edge plus 20 m/s along the blade is still too slow,
        // and 8 m/s at the edge plus 20 m/s along it is still a cut at 8 m/s.
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, Leading(0f, 5f) + Axis * 20f, out _), "speed along the blade doesn't count");
        T.Check(BladeEdge.IsEdgeHit(Edge, Axis, Leading(0f, 8f) - Axis * 20f, out float s2) && Mathf.Abs(s2 - 8f) < 1e-3f,
            $"and doesn't spoil a real edge hit either ({s2:F2} m/s)");
        T.Check(BladeEdge.MinEdgeSpeed == 6f && BladeEdge.MaxEdgeAngle == 35f, "the limits are 6 m/s and 35°");
    }

    [Test]
    static void O02_TheFlatOfTheBlade_IsNotAnEdgeHit()
    {
        Vector3 flat = Vector3.Cross(Axis, Edge); // the blade's face normal
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, flat * 15f, out _), "slapping with the flat isn't a cut");
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, -Edge * 15f, out _), "nor is the spine leading");
        T.Check(!BladeEdge.IsEdgeHit(Edge, Axis, Vector3.zero, out _), "nor a blade at rest");
    }

    [Test]
    static void O03_CuttingThrough_TakesEnoughEnergy()
    {
        T.Check(BladeEdge.CutsThrough(0.5f, 25f, 2000f, 0.045f, out float melon) && melon > 0f,
            $"a katana (0.5 kg at 25 m/s) cuts through a watermelon ({melon:F0} J left)");
        T.Check(!BladeEdge.CutsThrough(0.1f, 15f, 60000f, 0.002f, out float stuck) && stuck <= 0f,
            $"a kitchen knife (0.1 kg at 15 m/s) doesn't get through a pine plank ({stuck:F1} J)");
        T.Check(BladeEdge.CutsThrough(0.1f, 15f, 1500f, 0.005f, out _), "but it cuts an apple");
        T.Check(BladeEdge.CutsThrough(1.2f, 20f, 60000f, 0.002f, out float left) && Mathf.Abs(left - (240f - 120f)) < 1e-3f,
            $"an axe (1.2 kg at 20 m/s) cuts the plank with E − 120 J left ({left:F2} J)");
        T.Check(!BladeEdge.CutsThrough(5f, 40f, float.PositiveInfinity, 0.001f, out _), "nothing cuts glass, ceramic, stone or metal");
    }

    [Test]
    static void O04_AnEdgeOnGlass_BreaksItAlongTheBladeLine()
    {
        Room.Build();
        var glue = GlueParams.From(DefaultContent.Profile(DefaultContent.Glass));
        BreakGraph pane = Graphs.Pane(0.5f, 0.3f, 0.004f, 20, 12);
        var s = new BondSolver(pane, glue);

        // The blade comes down across the pane along x, through its middle.
        HitOutcome o = BladeEdge.HitAlongEdge(s, pane, Vector3.zero, Vector3.right, Graphs.Impulse(s, 6f, Vector3.zero, 0, BladeEdge.EdgeContactRadius));
        T.Check(o.bondsBroken > 0 && o.bondsBroken == s.BrokenBonds, $"it breaks the glass ({o.bondsBroken} bonds)");

        var points = new List<Vector2>();
        for (int i = 0; i < pane.bonds.Length; i++)
            if (s.IsBroken(i)) points.Add(new Vector2(pane.bonds[i].centroid.x, pane.bonds[i].centroid.y));
        float ratio = PrincipalRatio(points, out Vector2 along);
        T.Check(ratio >= 2f && Mathf.Abs(along.x) > 0.9f, $"the broken bonds lie along the blade (spread {ratio:F1}× longer than wide, along ({along.x:F2}, {along.y:F2}))");

        // Each of the three hits is J/3 over a 2 mm contact, spread along the part of the edge inside the pane.
        T.Check(BladeEdge.EdgeHits == 3 && Mathf.Abs(BladeEdge.EdgeContactRadius - 0.002f) < 1e-6f, "three hits of 2 mm");
        BladeEdge.EdgePoints(pane, new Vector3(0f, 0.05f, 0f), Vector3.right, out Vector3 a, out Vector3 b);
        T.Check(Mathf.Abs(a.x + 0.25f) < 1e-4f && Mathf.Abs(b.x - 0.25f) < 1e-4f && Mathf.Abs(a.y - 0.05f) < 1e-4f,
            $"the edge is clipped to the pane ({a} to {b})");
    }


    // ---------------- The closed-mesh slicer (Task 4.2) ----------------

    /// <summary>A flat-shaded box (24 vertices, one submesh): each face has its own normals and UVs.</summary>
    static SliceMesh Box(Vector3 size)
    {
        var m = new SliceMesh();
        m.submeshes.Add(new List<int>());
        Vector3 h = size * 0.5f;
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (Vector3 n in normals)
        {
            Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 v = Vector3.Cross(n, u);
            int b = m.positions.Count;
            for (int k = 0; k < 4; k++)
            {
                float su = (k == 1 || k == 2) ? 1f : -1f, sv = k >= 2 ? 1f : -1f;
                Vector3 p = Vector3.Scale(n + u * su + v * sv, h);
                m.positions.Add(p); m.normals.Add(n); m.uvs.Add(new Vector2(su * 0.5f + 0.5f, sv * 0.5f + 0.5f));
            }
            // u × v = n... wound so each face looks outward
            m.submeshes[0].AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        }
        FixWinding(m);
        return m;
    }

    /// <summary>Turns every triangle to face away from the mesh's centre (the fixtures are all star-shaped around it).</summary>
    static void FixWinding(SliceMesh m)
    {
        Vector3 c = Vector3.zero;
        foreach (Vector3 p in m.positions) c += p;
        c /= m.positions.Count;
        foreach (List<int> t in m.submeshes)
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = m.positions[t[i]], b = m.positions[t[i + 1]], d = m.positions[t[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, d - a), (a + b + d) / 3f - c) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            }
    }

    /// <summary>A torus around the y axis with shared vertices (closed), wound outward from its tube.</summary>
    static SliceMesh Torus(float major, float minor, int around, int tube)
    {
        var m = new SliceMesh();
        m.submeshes.Add(new List<int>());
        for (int i = 0; i < around; i++)
            for (int j = 0; j < tube; j++)
            {
                float a = 2f * Mathf.PI * i / around, b = 2f * Mathf.PI * j / tube;
                Vector3 ring = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 n = ring * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                m.positions.Add(ring * major + n * minor); m.normals.Add(n); m.uvs.Add(new Vector2((float)i / around, (float)j / tube));
            }
        int Id(int i, int j) => (i % around) * tube + (j % tube);
        for (int i = 0; i < around; i++)
            for (int j = 0; j < tube; j++)
            {
                int a = Id(i, j), b = Id(i + 1, j), c = Id(i + 1, j + 1), d = Id(i, j + 1);
                foreach (int[] t in new[] { new[] { a, b, c }, new[] { a, c, d } })
                {
                    Vector3 pa = m.positions[t[0]], pb = m.positions[t[1]], pc = m.positions[t[2]];
                    Vector3 centre = (pa + pb + pc) / 3f;
                    Vector3 axisPoint = new Vector3(centre.x, 0f, centre.z).normalized * major;
                    if (Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), centre - axisPoint) < 0f) m.submeshes[0].AddRange(new[] { t[0], t[2], t[1] });
                    else m.submeshes[0].AddRange(t);
                }
            }
        return m;
    }

    /// <summary>A geodesic sphere: each icosahedron face cut into f² triangles, vertices welded (20·f² triangles).</summary>
    static SliceMesh Geodesic(float radius, int f)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] ico =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        int[] faces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var m = new SliceMesh();
        m.submeshes.Add(new List<int>());
        var index = new Dictionary<(long, long, long), int>();
        int Vertex(Vector3 p)
        {
            p = p.normalized * radius;
            var key = ((long)Mathf.Round(p.x * 1e5f), (long)Mathf.Round(p.y * 1e5f), (long)Mathf.Round(p.z * 1e5f));
            if (index.TryGetValue(key, out int i)) return i;
            m.positions.Add(p); m.normals.Add(p.normalized); m.uvs.Add(new Vector2(p.x, p.z));
            return index[key] = m.positions.Count - 1;
        }
        for (int k = 0; k < faces.Length; k += 3)
        {
            Vector3 a = ico[faces[k]], b = ico[faces[k + 1]], c = ico[faces[k + 2]];
            Vector3 P(int i, int j) => a + (b - a) * ((float)i / f) + (c - a) * ((float)j / f);
            for (int i = 0; i < f; i++)
                for (int j = 0; i + j < f; j++)
                {
                    m.submeshes[0].AddRange(new[] { Vertex(P(i, j)), Vertex(P(i + 1, j)), Vertex(P(i, j + 1)) });
                    if (i + j + 2 <= f) m.submeshes[0].AddRange(new[] { Vertex(P(i + 1, j)), Vertex(P(i + 1, j + 1)), Vertex(P(i, j + 1)) });
                }
        }
        FixWinding(m);
        return m;
    }

    static float CapArea(SliceMesh m, int submesh)
    {
        float area = 0f;
        List<int> t = m.submeshes[submesh];
        for (int i = 0; i < t.Count; i += 3)
            area += Vector3.Cross(m.positions[t[i + 1]] - m.positions[t[i]], m.positions[t[i + 2]] - m.positions[t[i]]).magnitude * 0.5f;
        return area;
    }

    [Test]
    static void O05_Slicer_CutsACubeIntoTwoClosedParts()
    {
        SliceMesh cube = Box(Vector3.one * 0.2f);
        T.Check(MeshSlicer.IsClosed(cube), "(the cube fixture is closed)");
        T.Near(cube.Volume(), 0.008f, 1e-6f, "(and holds 0.008 m³)");
        var above = new SliceMesh(); var below = new SliceMesh();
        bool ok = MeshSlicer.Slice(cube, new Vector3(0f, -0.04f, 0f), Vector3.up, 1, 0.1f, above, below, out string reason);
        T.Check(ok, $"it slices ({reason})");
        T.Check(MeshSlicer.IsClosed(above) && MeshSlicer.IsClosed(below), "both parts are closed");
        T.Near(below.Volume() / 0.008f, 0.3f, 0.0015f, "the part below holds 30%");
        T.Near(above.Volume() / 0.008f, 0.7f, 0.0035f, "the part above holds 70%");
        T.Near(MeshSlicer.SectionArea(cube, new Vector3(0f, -0.04f, 0f), Vector3.up), 0.04f, 1e-5f, "the cut face is 0.2 × 0.2 m");
    }

    [Test]
    static void O06_Slicer_HandlesCutsWithHoles()
    {
        SliceMesh torus = Torus(0.1f, 0.03f, 48, 24);
        T.Check(MeshSlicer.IsClosed(torus), "(the torus fixture is closed)");
        var above = new SliceMesh(); var below = new SliceMesh();
        bool ok = MeshSlicer.Slice(torus, Vector3.zero, Vector3.up, 1, 0.1f, above, below, out string reason);
        T.Check(ok, $"it slices through the ring ({reason})");
        T.Check(MeshSlicer.IsClosed(above) && MeshSlicer.IsClosed(below), "both halves are closed");
        float whole = torus.Volume();
        T.Near((above.Volume() + below.Volume()) / whole, 1f, 0.005f, "the halves add up to the whole");
        float section = MeshSlicer.SectionArea(torus, Vector3.zero, Vector3.up);
        float ring = Mathf.PI * (0.13f * 0.13f - 0.07f * 0.07f);
        T.Near(section / ring, 1f, 0.03f, $"the cut is a ring, not a disc ({section:E3} m²)");
        T.Near(CapArea(above, 1) / section, 1f, 0.001f, "the cap on top covers just the ring");
        T.Near(CapArea(below, 1) / section, 1f, 0.001f, "and so does the one below");
    }

    [Test]
    static void O07_Slicer_Caps_UseTheCapSubmesh_FaceOut_AndHavePlanarUVs()
    {
        SliceMesh cube = Box(Vector3.one * 0.2f);
        var above = new SliceMesh(); var below = new SliceMesh();
        Vector3 n = new Vector3(0.3f, 1f, 0.2f).normalized;
        const float tile = 0.25f;
        T.Check(MeshSlicer.Slice(cube, new Vector3(0.01f, 0.02f, 0f), n, 2, tile, above, below, out _), "it slices");
        foreach (var (half, outward, label) in new[] { (above, -n, "above"), (below, n, "below") })
        {
            T.Check(half.submeshes.Count == 3 && half.submeshes[1].Count == 0 && half.submeshes[2].Count > 0, $"{label}: the cap is in submesh 2 (and nothing else is)");
            List<int> cap = half.submeshes[2];
            bool normalsOut = true, windingOut = true, planar = true;
            for (int i = 0; i < cap.Count; i += 3)
            {
                Vector3 a = half.positions[cap[i]], b = half.positions[cap[i + 1]], c = half.positions[cap[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                if (face.magnitude > 1e-9f && Vector3.Dot(face.normalized, outward) < 0.999f) windingOut = false;
                for (int k = 0; k < 3; k++) if (Vector3.Dot(half.normals[cap[i + k]], outward) < 0.999f) normalsOut = false;
            }
            for (int i = 0; i < cap.Count; i++)
                for (int j = i + 1; j < cap.Count; j++)
                {
                    float world = (half.positions[cap[i]] - half.positions[cap[j]]).magnitude / tile;
                    float uv = (half.uvs[cap[i]] - half.uvs[cap[j]]).magnitude;
                    if (Mathf.Abs(world - uv) > 1e-4f) planar = false;
                }
            T.Check(normalsOut && windingOut, $"{label}: the cap faces out of its half");
            T.Check(planar, $"{label}: the cap's UVs are the cut face measured in {tile} m tiles");
        }
    }

    [Test]
    static void O08_Slicer_RefusesAMeshWithAHole()
    {
        SliceMesh open = Box(Vector3.one * 0.2f);
        open.submeshes[0].RemoveRange(0, 6);
        int vertices = open.positions.Count, indices = open.submeshes[0].Count;
        var above = new SliceMesh(); var below = new SliceMesh();
        bool ok = MeshSlicer.Slice(open, Vector3.zero, Vector3.up, 1, 0.1f, above, below, out string reason);
        T.Check(!ok && reason != null && reason.Contains("not closed"), $"refused: {reason}");
        T.Check(open.positions.Count == vertices && open.submeshes[0].Count == indices, "the mesh is left as it was");
        T.Check(above.TriangleCount == 0 && below.TriangleCount == 0, "and nothing comes out");
    }

    [Test]
    static void O09_Slicer_RefusesASliver()
    {
        SliceMesh cube = Box(Vector3.one * 0.2f);
        var above = new SliceMesh(); var below = new SliceMesh();
        bool ok = MeshSlicer.Slice(cube, new Vector3(0f, 0.098f, 0f), Vector3.up, 1, 0.1f, above, below, out string reason);
        T.Check(!ok && reason != null && reason.Contains("sliver"), $"a 1% slice is refused: {reason}");
        T.Check(MeshSlicer.MinVolumeShare == 0.02f, "anything under 2% is a sliver");
    }

    [Test]
    static void O10_Slicer_KeepsAConvexHullConvex()
    {
        SliceMesh hull = Geodesic(0.1f, 3);
        var above = new SliceMesh(); var below = new SliceMesh();
        T.Check(MeshSlicer.Slice(hull, new Vector3(0.02f, -0.01f, 0.015f), new Vector3(0.4f, 0.8f, -0.3f).normalized, 1, 0.1f, above, below, out string reason), $"it slices ({reason})");
        foreach (var (half, label) in new[] { (above, "above"), (below, "below") })
        {
            float worst = 0f;
            foreach (List<int> t in half.submeshes)
                for (int i = 0; i < t.Count; i += 3)
                {
                    Vector3 a = half.positions[t[i]];
                    Vector3 face = Vector3.Cross(half.positions[t[i + 1]] - a, half.positions[t[i + 2]] - a);
                    if (face.magnitude < 1e-10f) continue;
                    Vector3 fn = face.normalized;
                    foreach (Vector3 p in half.positions) worst = Mathf.Max(worst, Vector3.Dot(p - a, fn));
                }
            T.Check(worst <= 1e-5f, $"{label}: no corner pokes out past any face ({worst:E1} m)");
        }
    }

    [Test]
    static void O11_Slicer_IsFast_AndAllocatesNothingOnceWarm()
    {
        SliceMesh sphere = Geodesic(0.15f, 10);
        T.Check(sphere.TriangleCount == 2000, $"(the sphere has {sphere.TriangleCount} triangles)");
        var above = new SliceMesh(); var below = new SliceMesh();
        Vector3[] normals = { Vector3.up, new Vector3(1f, 1f, 0f).normalized, new Vector3(0.2f, -0.5f, 0.84f).normalized, Vector3.right };
        Vector3[] points = { Vector3.zero, new Vector3(0.03f, 0f, 0f), new Vector3(0f, 0.04f, -0.02f), new Vector3(-0.05f, 0f, 0f) };
        for (int i = 0; i < 40; i++) MeshSlicer.Slice(sphere, points[i % 4], normals[i % 4], 1, 0.1f, above, below, out _);

        // Best of 5 batches of 40: other processes on a shared machine only ever add time, so the fastest batch is
        // the slicer's own cost (a real slowdown still shows in every batch).
        var clock = new System.Diagnostics.Stopwatch();
        bool all = true;
        double ms = double.MaxValue;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int b = 0; b < 5; b++)
        {
            clock.Restart();
            for (int i = 0; i < 40; i++) all &= MeshSlicer.Slice(sphere, points[i % 4], normals[i % 4], 1, 0.1f, above, below, out _);
            ms = Math.Min(ms, clock.Elapsed.TotalMilliseconds / 40.0);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;

        // A shared test machine can run at half speed for minutes at a time. The same mesh's mass properties, a fixed job
        // that took 0.095 ms where this budget was set, says how fast this machine is running now: the 2 ms budget stretches
        // by that factor on a slower one and stays 2 ms on any machine at least as fast.
        double reference = double.MaxValue;
        for (int b = 0; b < 5; b++)
        {
            clock.Restart();
            for (int i = 0; i < 40; i++) MassProperties.FromMesh(sphere.positions, sphere.submeshes, 1000f);
            reference = Math.Min(reference, clock.Elapsed.TotalMilliseconds / 40.0);
        }
        double budget = 2.0 * Math.Max(1.0, reference / 0.095);
        T.Check(all, "every slice works");
        T.Check(ms < budget, $"a slice takes {ms:F3} ms on average (under 2 ms; {budget:F2} ms on this machine right now)");
        T.Check(allocated == 0, $"and allocates nothing once warm ({allocated} bytes over 200 slices)");
    }

    [Test]
    static void O18_Setup_GivesEveryPresetItsCutResistance()
    {
        Room.Build();
        T.Near(DefaultContent.Profile(DefaultContent.WoodLight).cutResistance, 60000f, 0.5f, "light wood: 60 kJ/m²");
        T.Near(DefaultContent.Profile(DefaultContent.WoodHeavy).cutResistance, 100000f, 0.5f, "heavy wood: 100 kJ/m²");
        foreach (string hard in new[] { DefaultContent.Glass, DefaultContent.LaminatedGlass, DefaultContent.Ceramic, DefaultContent.PorcelainHeavy,
                                        DefaultContent.Terracotta, DefaultContent.Metal, DefaultContent.Electronics })
            T.Check(float.IsPositiveInfinity(DefaultContent.Profile(hard).cutResistance), $"{hard}: a blade can't cut it");
        T.Check(DefaultContent.CutResistanceOf("Cake") == 300f && DefaultContent.CutResistanceOf("Fruit") == 1500f
                && DefaultContent.CutResistanceOf("Watermelon") == 2000f && DefaultContent.CutResistanceOf("Pumpkin") == 6000f
                && DefaultContent.CutResistanceOf("Cardboard") == 2000f && DefaultContent.CutResistanceOf("Plastic") == 10000f,
            "the food, cardboard and plastic values are ready for the presets that come with their models");
    }

    /// <summary>√(λ1/λ2) of the points' covariance (how many times longer than wide), and the long direction.</summary>
    static float PrincipalRatio(List<Vector2> p, out Vector2 along)
    {
        along = Vector2.zero;
        if (p.Count < 2) return 0f;
        float mx = p.Average(v => v.x), my = p.Average(v => v.y);
        double sxx = p.Sum(v => (double)(v.x - mx) * (v.x - mx)), syy = p.Sum(v => (double)(v.y - my) * (v.y - my)), sxy = p.Sum(v => (double)(v.x - mx) * (v.y - my));
        double tr = sxx + syy, det = sxx * syy - sxy * sxy, disc = Math.Sqrt(Math.Max(0, tr * tr / 4 - det));
        double l1 = tr / 2 + disc, l2 = Math.Max(1e-12, tr / 2 - disc);
        double ax = Math.Abs(sxy) > 1e-12 ? l1 - syy : (sxx >= syy ? 1 : 0), ay = Math.Abs(sxy) > 1e-12 ? sxy : (sxx >= syy ? 0 : 1);
        double len = Math.Sqrt(ax * ax + ay * ay);
        along = new Vector2((float)(ax / len), (float)(ay / len));
        return (float)Math.Sqrt(l1 / l2);
    }

    // ---------------- The cut in the game (Task 4.3) ----------------

    const float FoodDensity = 950f, WoodDensity = 700f;

    static ParticleSystem Effect(string name)
    {
        var go = new GameObject(name);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        go.MarkAsset(true, "Assets/_Tests/" + name + ".prefab");
        return ps;
    }

    /// <summary>A food-like profile: soft glue, easy to cut, juice when cut.</summary>
    static BreakableMaterialProfile FoodProfile(float cutResistance = 2000f)
    {
        BreakableMaterialProfile p = Fixtures.Glue(2000f, 0.05f, 0.3f); // O12 holds from 1,400 to 2,800 with peak-force scoring (Task 7.2)
        p.name = "Fixture Food";
        p.cutResistance = cutResistance;
        p.cutEffect = Effect("FX_Juice");
        return p;
    }

    /// <summary>One grid cell's mesh: a closed box with two submeshes, its skin (0) and an interior (1) left empty until a
    /// cut. <paramref name="open"/> leaves one face out.</summary>
    static Mesh CellMesh(Vector3 size, bool open)
    {
        SliceMesh s = Box(size);
        if (open) s.submeshes[0].RemoveRange(0, 6);
        s.EnsureSubmeshes(2);
        var m = new Mesh { name = "Cell" };
        s.ToMesh(m);
        return m;
    }

    static int s_fixtures;

    /// <summary>
    /// A breakable made of a grid of box-mesh pieces, each with its own mesh, renderer and convex mesh collider (as the
    /// builder makes them), glued by a grid graph. <paramref name="intact"/> gives the whole object its collider and
    /// look. It weighs its volume at <paramref name="density"/>, and has no gravity so it stays put.
    /// </summary>
    static Breakable MakeMeshGrid(string name, Vector3 size, Vector3Int cells, BreakableMaterialProfile profile, Vector3 at,
        float density, RealMaterial material, Action<GameObject> intact, bool open = false)
    {
        string id = name.Replace(' ', '_') + "_" + (s_fixtures++);
        BreakGraph graph = Graphs.Grid(cells.x, cells.y, cells.z, size, new Vector3Int(2, 2, 2), material);
        graph.name = id + "_Graph";
        var cell = new Vector3(size.x / cells.x, size.y / cells.y, size.z / cells.z);
        Mesh cellMesh = CellMesh(cell, open);
        var root = new GameObject(id + "_Fractured");
        var fragments = new Fragment[graph.pieces.Length];
        for (int i = 0; i < fragments.Length; i++)
        {
            var piece = new GameObject(graph.pieces[i].name);
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = graph.pieces[i].centroid;
            piece.AddComponent<MeshFilter>().sharedMesh = cellMesh;
            piece.AddComponent<MeshRenderer>();
            var collider = piece.AddComponent<MeshCollider>();
            collider.sharedMesh = cellMesh;
            collider.convex = true;
            Fragment f = piece.AddComponent<Fragment>();
            f.VolumeFraction = 1f / fragments.Length;
            f.PieceIndex = i;
            f.LocalMass = Fixtures.Box(cell, density);
            fragments[i] = f;
        }
        FragmentSet set = root.AddComponent<FragmentSet>();
        set.EditorSetup(fragments, size);
        set.EditorSetGraph(graph);
        if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/_Tests")) UnityEditor.AssetDatabase.CreateFolder("Assets", "_Tests");
        FragmentSet prefab = UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, "Assets/_Tests/" + id + "_Fractured.prefab").GetComponent<FragmentSet>();
        UnityEngine.Object.DestroyImmediate(root);

        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.position = at;
        intact(go);
        go.AddComponent<MeshRenderer>();
        var body = go.AddComponent<Rigidbody>();
        body.mass = size.x * size.y * size.z * density;
        body.useGravity = false;
        var b = go.AddComponent<Breakable>();
        b.profile = profile;
        b.fracturedPrefab = prefab;
        b.graph = prefab.Graph;
        b.spawnGracePeriod = 0f;
        go.SetActive(true);
        return b;
    }

    /// <summary>A round food: a closed sphere mesh and collider of <paramref name="radius"/>, in 4 × 4 × 4 pieces.</summary>
    static Breakable MakeFood(string name, float radius, Vector3 at, BreakableMaterialProfile profile = null, bool open = false)
        => MakeMeshGrid(name, Vector3.one * (2f * radius), new Vector3Int(4, 4, 4), profile ?? FoodProfile(), at, FoodDensity, RealMaterial.Fruit,
            go =>
            {
                go.AddComponent<MeshFilter>().sharedMesh = Shapes.Icosphere(radius, 2);
                go.AddComponent<SphereCollider>().radius = radius;
            }, open);

    /// <summary>A crate-thick board of hard wood, 60 × 15 × 4 cm (thin along z), in 8 × 2 × 2 pieces.</summary>
    static Breakable MakePlank(string name, Vector3 at)
    {
        BreakableMaterialProfile wood = Fixtures.Glue(8000f, 0.03f, 0.2f);
        wood.name = "Fixture Hard Wood";
        wood.noEffectFraction = 0.3f;
        wood.cutResistance = 100000f;
        wood.cutEffect = Effect("FX_WoodCrumbs");
        var size = new Vector3(0.6f, 0.15f, 0.04f);
        return MakeMeshGrid(name, size, new Vector3Int(8, 2, 2), wood, at, WoodDensity, RealMaterial.Oak,
            go =>
            {
                go.AddComponent<MeshFilter>();
                go.AddComponent<BoxCollider>().size = size;
            });
    }

    /// <summary>
    /// A hand tool on its own (no swing controller): four strike points 0.2 m apart up its local y axis and, when it has a
    /// <see cref="Blade"/>, its edge facing local +z.
    /// </summary>
    static MeleeWeapon MakeTool(string name, float strikeMass, bool blade, float radius = 0.01f)
    {
        var go = new GameObject(name);
        var w = go.AddComponent<MeleeWeapon>();
        w.strikeMass = strikeMass;
        w.hardness = 1f;
        w.restitution = 0.1f;
        w.strikeRadius = radius;
        w.strikePoints = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            var point = new GameObject(name + " point " + i);
            point.transform.SetParent(go.transform, false);
            point.transform.localPosition = new Vector3(0f, 0.2f + 0.2f * i, 0f);
            w.strikePoints[i] = point.transform;
        }
        w.impactSounds = new SoundSet { clips = new[] { FakeMedia.Clip(name + " thunk", 0.3f) } };
        if (blade)
        {
            Blade b = go.AddComponent<Blade>();
            b.edgeFrom = new Vector3(0f, 0.15f, 0f);
            b.edgeTo = new Vector3(0f, 0.85f, 0f);
            b.edgeDirection = Vector3.forward;
        }
        w.Struck += h => Room.Hits.Add(h);
        return w;
    }

    /// <summary>
    /// Carries the tool upright in one step, so strike point 1 runs from <paramref name="from"/> to <paramref name="to"/>
    /// at <paramref name="speed"/>, edge first (or, with <paramref name="edgeOn"/> false, flat first). False if something
    /// stopped the swing.
    /// </summary>
    static bool Carry(MeleeWeapon w, Vector3 from, Vector3 to, float speed, bool edgeOn = true)
    {
        Vector3 dir = (to - from).normalized;
        w.transform.rotation = Quaternion.LookRotation(edgeOn ? dir : Vector3.Cross(Vector3.up, dir), Vector3.up);
        Vector3 offset = w.strikePoints[1].position - w.transform.position;
        w.transform.position = from - offset;
        w.BeginStrike();
        w.transform.position = to - offset;
        Room.Hits.Clear();
        bool through = w.Sweep((to - from).magnitude / speed, out _);
        w.EndStrike();
        return through;
    }

    static List<PieceGroupInfo> Parts(Breakable b)
    {
        var list = new List<PieceGroupInfo>();
        b.Solver.CollectGroups(list);
        return list;
    }

    static CutRequest Across(Breakable b, float z, int swing, float speed = 10f) => new CutRequest
    {
        point = b.transform.TransformPoint(new Vector3(0f, 0f, z)),
        planeNormal = b.transform.forward,
        bladeVelocity = b.transform.right * speed,
        effectiveMass = 1f,
        swingId = swing,
    };

    [Test]
    static void O12_AKatana_CutsAMelonInTwo_ABatOnlyCracksOrSplitsIt()
    {
        Room.Build();
        Breakable melon = MakeFood("melon", 0.12f, new Vector3(0f, 1.2f, 1f));
        Breakable other = MakeFood("melon two", 0.12f, new Vector3(0f, 1.2f, 1.6f));
        Sim.Run(0.2f);

        // The katana's edge runs across the melon 13 mm off its middle, so the cut runs through a row of pieces.
        MeleeWeapon katana = MakeTool("katana", 1.2f, blade: true);
        Vector3 c = melon.transform.position + new Vector3(0f, 0f, 0.013f);
        bool through = Carry(katana, c + Vector3.left * 0.5f, c + Vector3.right * 0.5f, 20f);
        T.Note("katana hits: " + string.Join("; ", Room.Hits.Select(h => $"{(h.breakable != null ? h.breakable.name : h.collider.name)} cut={h.cut} chop={h.chopped} J={h.impulse:F1}")));
        T.Check(through, "the blade carries on through");
        T.Check(Room.Hits.Any(h => h.breakable == melon && h.cut), "the katana's edge cuts the melon");
        List<PieceGroupInfo> parts = Parts(melon);
        float total = parts.Sum(g => g.volume);
        T.Check(parts.Count == 2, $"into two parts ({parts.Count})");
        T.Check(melon.IsBroken, "cut in two counts as broken");
        foreach (PieceGroupInfo g in parts)
        {
            float share = g.volume / total;
            T.Check(share >= 0.4f && share <= 0.6f, $"a part with {100f * share:F0}% of the melon (40–60%)");
            int above = g.pieces.Count(p => melon.Solver.PieceCentroid(p).z > 0.013f);
            T.Check(above == 0 || above == g.pieces.Count, $"every piece of a part is on one side of the cut ({above} of {g.pieces.Count} above)");
        }

        // A bat at the same speed: no clean cut, just broken glue in every direction.
        MeleeWeapon bat = MakeTool("bat", 1.5f, blade: false, radius: 0.035f);
        BreakKind kind = BreakKind.Crack;
        other.Separated += (b, e) => kind = e.kind;
        Vector3 c2 = other.transform.position + new Vector3(0f, 0f, 0.013f);
        Carry(bat, c2 + Vector3.left * 0.5f, c2 + Vector3.right * 0.5f, 20f);
        T.Check(Room.Hits.Any(h => h.breakable == other) && !Room.Hits.Any(h => h.cut), "the bat strikes it and cuts nothing");
        T.Check(other.Solver.BrokenBonds > 0, $"its glue breaks ({other.Solver.BrokenBonds} bonds)");
        T.Check(kind == BreakKind.Crack || kind == BreakKind.Split, $"it cracks or splits ({kind})");
        BreakGraph g2 = other.Solver.Graph;
        int axes = Enumerable.Range(0, g2.bonds.Length).Where(other.Solver.IsBroken)
            .Select(i => g2.bonds[i].normal).Select(n => Mathf.Abs(n.x) > 0.5f ? 0 : Mathf.Abs(n.y) > 0.5f ? 1 : 2).Distinct().Count();
        T.Check(axes >= 2, $"bonds broken across many planes ({axes} directions)");
    }

    [Test]
    static void O13_AKatana_CutsThroughThreeThings_SlowingAfterEach()
    {
        Room.Build();
        var apples = new List<Breakable>();
        for (int i = 0; i < 4; i++) apples.Add(MakeFood("apple " + i, 0.05f, new Vector3(-0.3f + 0.3f * i, 1.2f, 1f), FoodProfile(1500f)));
        Sim.Run(0.2f);
        MeleeWeapon katana = MakeTool("katana", 1f, blade: true);
        var momentum = new List<float>();
        katana.Struck += h => { if (h.cut) momentum.Add((float)T.Get(katana, "_momentum")); };
        Vector3 start = apples[0].transform.position + new Vector3(-0.3f, 0f, 0.006f);
        Carry(katana, start, start + Vector3.right * 1.3f, 12f);
        for (int i = 0; i < 3; i++)
            T.Check(Room.Hits.Any(h => h.breakable == apples[i] && h.cut) && apples[i].Solver.GroupCount == 2, $"apple {i} is cut in two ({apples[i].Solver.GroupCount} parts)");
        T.Check(momentum.Count == 3 && momentum[0] < 1f && momentum[1] < momentum[0] && momentum[2] < momentum[1],
            $"the blade slows after each cut ({string.Join(", ", momentum.Select(m => m.ToString("F2")))})");
        T.Check(!Room.Hits.Any(h => h.breakable == apples[3] && h.cut), "a fourth isn't cut: three things a swing at most");
    }

    [Test]
    static void O14_AnAxe_ChopsIntoThickWood_AndSticks()
    {
        Room.Build();
        Breakable plank = MakePlank("plank", new Vector3(0f, 1.2f, 1f));
        Sim.Run(0.2f);
        MeleeWeapon axe = MakeTool("axe", 3f, blade: true);
        FakeMedia.Sounds.Clear();
        Vector3 c = plank.transform.position + new Vector3(0.02f, 0f, 0f);
        bool through = Carry(axe, c + Vector3.back * 0.4f, c + Vector3.forward * 0.4f, 12f);
        MeleeHit hit = Room.Hits.FirstOrDefault(h => h.breakable == plank);
        T.Check(hit.chopped && !hit.cut, $"the axe chops into the board instead of cutting it (chopped {hit.chopped}, cut {hit.cut})");
        T.Check(hit.blocked && !through, "the blade sticks: the swing stops there");
        T.Check(plank.Solver.BrokenBonds > 0 && plank.Solver.GroupCount == 1, $"the wood splits part-way ({plank.Solver.BrokenBonds} bonds, {plank.Solver.GroupCount} part)");
        ImpactFeel feel = Sim.FindAll<ImpactFeel>().Single();
        float weight = ImpactFeel.Weight(hit, feel.Profile);
        T.Check(weight >= feel.Profile.hitStopThreshold, $"heavy enough for a hit-stop (weight {weight:F2} ≥ {feel.Profile.hitStopThreshold:F2})");
        T.Check(FakeMedia.Sounds.Any(s => axe.impactSounds.clips.Contains(s.clip)), "and the axe goes thunk");

        // A blade stuck in the wood doesn't bounce back the way a bat off a wall does.
        var swingFrom = typeof(SwingController).GetField("_swingFrom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var swingTo = typeof(SwingController).GetField("_swingTo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var rebound = typeof(SwingController).GetMethod("ReboundFor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        swingFrom.SetValue(Room.Swing, new Vector3(0f, 100f, 0f));
        swingTo.SetValue(Room.Swing, new Vector3(0f, -100f, 0f));
        MeleeHit wall = hit;
        wall.chopped = false;
        T.Check(((Vector3)rebound.Invoke(Room.Swing, new object[] { axe, wall })).sqrMagnitude > 0f, "(a blocked blunt blow knocks the tool back)");
        T.Check((Vector3)rebound.Invoke(Room.Swing, new object[] { axe, hit }) == Vector3.zero, "a chop doesn't: the blade stays in");
    }

    [Test]
    static void O15_CutLimits_OnePerSwing_ThreeDeep_AndARefusedSliceChops()
    {
        Room.Build();
        Breakable melon = MakeFood("melon", 0.12f, new Vector3(0f, 1.2f, 1f), FoodProfile(0f));
        Breakable open = MakeFood("open melon", 0.12f, new Vector3(0f, 1.2f, 1.6f), FoodProfile(0f), open: true);
        Sim.Run(0.2f);

        T.Check(melon.Cut(Across(melon, 0.013f, 1), out CutResult first) && first.cut, "a cut");
        T.Check(melon.Cut(Across(melon, -0.05f, 1), out CutResult again) && !again.cut && !again.chopped && Parts(melon).Count == 2,
            "a second cut on the same object in the same swing is ignored");

        // Each cut takes another slice off the same lineage of pieces: 13, 25 and 40 mm, then 50 mm.
        bool took = melon.Cut(Across(melon, 0.025f, 2), out CutResult second);
        T.Check(took && second.cut && Parts(melon).Count == 3, $"a second cut, in another swing (cut {second.cut}, chopped {second.chopped}, {Parts(melon).Count} parts)");
        T.Check(melon.Cut(Across(melon, 0.04f, 3), out CutResult third) && third.cut && Parts(melon).Count == 4, "a third");
        T.Check(melon.Cut(Across(melon, 0.05f, 4), out CutResult fourth) && !fourth.cut && Parts(melon).Count == 4, "but a fourth cut deep is ignored");

        int errors = Sim.Errors.Count;
        T.Check(open.Cut(Across(open, 0.013f, 5), out CutResult refused), "a blade on a piece that can't be sliced...");
        T.Check(refused.chopped && !refused.cut, "...chops instead");
        T.Check(Sim.Errors.Count == errors, "and nothing throws");

        // A piece whose mesh a script may not read (Read/Write off in its import settings) can't be sliced either.
        Breakable sealedMelon = MakeFood("sealed melon", 0.12f, new Vector3(0f, 1.2f, 2.2f), FoodProfile(0f));
        Sim.Run(0.1f);
        foreach (Fragment f in sealedMelon.fracturedPrefab.Fragments) f.GetComponent<MeshFilter>().sharedMesh.isReadable = false;
        T.Check(sealedMelon.Cut(Across(sealedMelon, 0.013f, 6), out CutResult unreadable) && unreadable.chopped && !unreadable.cut,
            "a mesh that can't be read chops too");
        T.Check(Sim.Errors.Count == errors, $"without an error ({string.Join("; ", Sim.Errors.Skip(errors))})");
    }

    [Test]
    static void O16_CutHalves_WeighWhatTheirShapesWeigh_AndPartAtHalfAMetreASecond()
    {
        Room.Build();
        Breakable melon = MakeFood("melon", 0.12f, new Vector3(0f, 1.2f, 1f), FoodProfile(0f)); // no resistance: the blade gives nothing away
        Sim.Run(0.2f);
        T.Check(melon.Cut(Across(melon, 0.013f, 7), out CutResult r) && r.cut, "cut");
        var bodies = new List<Rigidbody> { melon.Body };
        bodies.AddRange(Sim.FindAll<PieceGroup>().Where(g => g.Owner == melon && g.Pieces.Count > 0).Select(g => g.Body));
        T.Check(bodies.Count == 2, $"two bodies ({bodies.Count})");
        float side0 = 0f;
        foreach (Rigidbody body in bodies)
        {
            float mass = 0f;
            Vector3 com = Vector3.zero, centroid = Vector3.zero;
            Fragment[] pieces = body.GetComponentsInChildren<Fragment>();
            foreach (Fragment f in pieces)
            {
                Mesh m = f.GetComponent<MeshFilter>().sharedMesh;
                MassProperties mp = MassProperties.FromMesh(m.vertices, m.triangles, FoodDensity);
                mass += mp.mass;
                com += body.transform.InverseTransformPoint(f.transform.TransformPoint(mp.centerOfMass)) * mp.mass;
            }
            com /= Mathf.Max(mass, 1e-9f);
            T.Near(body.mass, mass, 0.01f * mass, $"a half weighs what its pieces' shapes weigh ({body.mass:F3} kg)");
            T.Check((body.centerOfMass - com).magnitude < 0.002f, $"and balances where they do ({body.centerOfMass} vs {com})");
            float along = Vector3.Dot(body.linearVelocity, Vector3.forward);
            float side = Mathf.Sign(body.transform.TransformPoint(com).z - melon.transform.position.z - 0.013f);
            T.Near(along, 0.5f * side, 0.05f, $"it moves away from the cut at 0.5 m/s ({along:F2} m/s)");
            side0 += side;
        }
        T.Check(side0 == 0f, "one half on each side");

        // Every cut piece's convex collider was baked before it was handed to its collider.
        MeshCollider[] hulls = Sim.FindAll<Fragment>().Select(f => f.GetComponent<MeshCollider>())
            .Where(c => c != null && c.sharedMesh != null && c.sharedMesh.name == "Cut Piece").ToArray();
        T.Check(hulls.Length == 32 && hulls.All(c => c.convex && Physics.BakedMeshes.Contains(c.sharedMesh.GetEntityId())),
            $"each cut piece's convex collider mesh was baked first ({hulls.Count(c => Physics.BakedMeshes.Contains(c.sharedMesh.GetEntityId()))} of {hulls.Length})");
    }

    [Test]
    static void O17_CutFaces_UseTheInterior_EachCutPlaysItsEffectOnce_AndTheFlatIsBlunt()
    {
        Room.Build();
        BreakableMaterialProfile food = FoodProfile();
        Breakable melon = MakeFood("melon", 0.12f, new Vector3(0f, 1.2f, 1f), food);
        Breakable cake = MakeFood("cake", 0.08f, new Vector3(0f, 1.2f, 1.6f), FoodProfile(300f));
        cake.cutEffectOverride = Effect("FX_CakeCrumbs");
        Breakable flat = MakeFood("melon flat", 0.12f, new Vector3(0f, 1.2f, 2.2f));
        Sim.Run(0.2f);
        MeleeWeapon katana = MakeTool("katana", 1.2f, blade: true);

        FakeMedia.EffectsPlayed.Clear();
        Vector3 c = melon.transform.position + new Vector3(0f, 0f, 0.013f);
        Carry(katana, c + Vector3.left * 0.4f, c + Vector3.right * 0.4f, 20f);
        T.Check(Room.Hits.Any(h => h.breakable == melon && h.cut), "the melon is cut");
        Fragment[] cut = Sim.FindAll<Fragment>().Where(f => f.GetComponent<MeshFilter>() != null && f.GetComponent<MeshFilter>().sharedMesh != null
            && f.GetComponent<MeshFilter>().sharedMesh.name == "Cut Piece").ToArray();
        T.Check(cut.Length == 32, $"each of the 16 pieces it crossed is now two ({cut.Length})");
        foreach (Fragment f in cut)
        {
            Mesh m = f.GetComponent<MeshFilter>().sharedMesh;
            int[] cap = m.subMeshCount == 2 ? m.GetTriangles(1) : new int[0];
            Vector3[] v = m.vertices;
            bool onPlane = cap.Length > 0 && cap.All(i => Mathf.Abs(melon.transform.InverseTransformPoint(f.transform.TransformPoint(v[i])).z - 0.013f) < 1e-4f);
            T.Check(m.subMeshCount == 2 && onPlane, $"{f.name}: its cut face is in its interior submesh (1 of {m.subMeshCount})");
        }
        T.Check(FakeMedia.EffectsPlayed.Count == 1 && FakeMedia.EffectsPlayed[0].name.StartsWith("FX_Juice"),
            $"the cut plays the food's effect once ({string.Join(", ", FakeMedia.EffectsPlayed.Select(e => e.name))})");

        FakeMedia.EffectsPlayed.Clear();
        Vector3 c2 = cake.transform.position + new Vector3(0f, 0f, 0.013f);
        Carry(katana, c2 + Vector3.left * 0.4f, c2 + Vector3.right * 0.4f, 20f);
        T.Check(Room.Hits.Any(h => h.breakable == cake && h.cut), "the cake is cut");
        T.Check(FakeMedia.EffectsPlayed.Count == 1 && FakeMedia.EffectsPlayed[0].name.StartsWith("FX_CakeCrumbs"),
            $"and plays its own effect, crumbs ({string.Join(", ", FakeMedia.EffectsPlayed.Select(e => e.name))})");

        // The flat of the blade: a plain blow with the katana's own (light) effective mass.
        Vector3 c3 = flat.transform.position + new Vector3(0f, 0f, 0.013f);
        Carry(katana, c3 + Vector3.left * 0.4f, c3 + Vector3.right * 0.4f, 20f, edgeOn: false);
        MeleeHit hit = Room.Hits.FirstOrDefault(h => h.breakable == flat);
        T.Check(hit.breakable == flat && !hit.cut && !hit.chopped, "the flat of the blade strikes it and cuts nothing");
        T.Check(hit.impulse > 0f && hit.impulse <= katana.strikeMass * 20f * (1f + katana.restitution) + 1e-3f,
            $"with no more than a {katana.strikeMass} kg blow ({hit.impulse:F1} N·s)");
        T.Check(Parts(flat).Count <= 2 && !Sim.FindAll<Fragment>().Any(f => f.Set != null && f.Set.Owner == flat && f.GetComponent<MeshFilter>().sharedMesh.name == "Cut Piece"),
            "nothing of it is sliced");
    }
}
