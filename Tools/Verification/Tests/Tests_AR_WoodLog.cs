using System;
using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.Rendering;

// The choppable logs (RR-24): the radius map, its chips, cracks, breaking in two, and the axe on them.
static class AR_WoodLog
{
    const int A = 128;
    const float Pine = 500f;

    static WoodBark Big(int seed = 2) => new WoodBark(0.17f, 1.2f, A, 160, seed, true);
    static WoodBark Small(int seed = 5) => new WoodBark(0.14f, 0.45f, A, 60, seed, false);
    static WoodProfile Profile() => ScriptableObject.CreateInstance<WoodProfile>();
    static WoodField Whole(WoodBark bark) { var f = new WoodField(bark); f.Fill(); return f; }

    /// <summary>A full axe swing: 242 J on an 11.2 cm edge, its middle at 'at', moving along 'motion'.</summary>
    static WoodBlow Axe(Vector3 at, Vector3 motion, Vector3 edge, float energy = 242f)
        => new WoodBlow { edgeFrom = at - edge.normalized * 0.056f, edgeTo = at + edge.normalized * 0.056f, motion = motion.normalized, energy = energy };

    /// <summary>What the mesh the player sees holds, m³, measured from its drawn triangles and nothing else. Also checks it is closed.</summary>
    static double Measured(Vector3[] v, int[] t, string what)
    {
        double sum = 0;
        var edges = new Dictionary<(long, long, long, long, long, long), int>();
        (long, long, long) Key(Vector3 p) => ((long)Math.Round(p.x * 2e6), (long)Math.Round(p.y * 2e6), (long)Math.Round(p.z * 2e6));
        double ex = 0, ey = 0, ez = 0;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            T.Check(!float.IsNaN(a.x + a.y + a.z), what + ": a vertex is not a number");
            sum += (a.x * ((double)b.y * c.z - (double)b.z * c.y) - a.y * ((double)b.x * c.z - (double)b.z * c.x) + a.z * ((double)b.x * c.y - (double)b.y * c.x)) / 6.0;
            Vector3 n = Vector3.Cross(b - a, c - a);
            ex += n.x; ey += n.y; ez += n.z; // a closed surface's area vectors cancel
        }
        double gap = Math.Sqrt(ex * ex + ey * ey + ez * ez);
        T.Check(gap < 2e-5, $"{what}: not closed (area vectors add up to {gap:E1})");
        return sum;
    }

    static double Drawn(WoodField f, string what)
    {
        var v = new WoodVertex[WoodField.VertexCount(f.Angles, f.Bark.Rows)];
        f.WriteRows(v, 0, f.Rows - 1);
        f.WriteCap(v, 0, out _);
        f.WriteCap(v, 1, out _);
        return Measured(v.Select(x => x.position).ToArray(), WoodField.Triangles(f.Angles, f.Rows).Select(x => (int)x).ToArray(), what);
    }

    static double Built(WoodCutter c, string what)
        => Measured(c.Vertices.Take(c.VertexCount).Select(x => x.position).ToArray(), c.Indices.Take(c.IndexCount).Select(x => (int)x).ToArray(), what);

    /// <summary>One bite, taken out as 'parts' splinters. Returns the chips' measured volume.</summary>
    static double Chop(WoodField f, WoodCutter c, WoodProfile p, WoodBlow blow, int parts, out WoodBite bite, Vector3 towards = default)
    {
        if (!WoodChop.Bite(f, blow, p, out bite)) return 0;
        if (!f.Cut(WoodChop.Notch(bite, p, towards, false), c.Old, out int from, out int to)) return 0;
        int cells = c.Begin(f, from, to);
        c.Splinter(cells, parts, 3);
        double chips = 0;
        for (int k = 0; k < c.Parts; k++)
            if (c.Build(k, Pine)) chips += Built(c, "chip " + k);
        f.Recentre(from, to);
        return chips;
    }

    [Test]
    static void AR01_ALogWeighsWhatPineWeighs_AndItsMeshIsClosed()
    {
        foreach (var (bark, kg) in new[] { (Big(), 54.5f), (Small(), 13.9f) })
        {
            WoodField f = Whole(bark);
            double drawn = Drawn(f, "log");
            T.Near((float)f.Volume, (float)drawn, 1e-5f, "its own sum against the drawn mesh, m³");
            T.Near(f.Mass(Pine).mass, kg, kg * 0.08f, "kg");
            T.Check(WoodField.VertexCount(A, bark.Rows) < 65536, "16-bit indices");
            T.Note($"{f.Mass(Pine).mass:F1} kg, {WoodField.VertexCount(A, bark.Rows)} vertices, {WoodField.IndexCount(A, bark.Rows) / 3} triangles");
        }
    }

    [Test]
    static void AR02_AFullBlowGoesAbout4Cm_AndTakesAHandSizedChip()
    {
        WoodField f = Whole(Big());
        var c = new WoodCutter(A, 160);
        double before = Drawn(f, "before");
        double chips = Chop(f, c, Profile(), Axe(new Vector3(-0.3f, 0.1f, 0f), Vector3.right, Vector3.forward), 1, out WoodBite bite);
        double after = Drawn(f, "after");
        T.Check(bite.grain == WoodGrain.Across, bite.grain.ToString());
        T.Near(bite.depth, 0.040f, 0.006f, "depth");
        T.Near((float)(chips * Pine * 1000), 90f, 30f, "chip, g");
        T.Near((float)(before - after), (float)chips, (float)(before * 0.0005), "the log lost what the chip weighs, m³");
        T.Note($"depth {bite.depth * 100:F1} cm, chip {chips * Pine * 1000:F0} g, log lost {(before - after) * Pine * 1000:F1} g");
    }

    [Test]
    static void AR03_TheNotchIsWhereTheBladeWent()
    {
        foreach (float y in new[] { -0.31f, 0.033f, 0.27f })
        {
            WoodField f = Whole(Big());
            var c = new WoodCutter(A, 160);
            Chop(f, c, Profile(), Axe(new Vector3(-0.3f, y, 0.02f), Vector3.right, Vector3.forward), 1, out _);
            int row = f.Weakest(4, out _);
            T.Near(f.Y(row), y, 0.01f, "the deepest ring lies on the blade's plane");
        }
    }

    [Test]
    static void AR04_TwoHundredRandomBlows_LoseNoWood()
    {
        var random = new System.Random(4);
        float R() => (float)random.NextDouble();
        foreach (WoodBark bark in new[] { Big(), Small() })
        {
            WoodField f = Whole(bark);
            var c = new WoodCutter(A, bark.Rows);
            WoodProfile p = Profile();
            double start = Drawn(f, "start"), chips = 0;
            int bites = 0;
            for (int i = 0; i < 200; i++)
            {
                float angle = 6.283f * R(), y = (R() - 0.5f) * bark.Length * 0.96f;
                bool end = R() < 0.15f;
                Vector3 at, motion, edge;
                if (end)
                {
                    float s = R() < 0.5f ? -1f : 1f;
                    var rim = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)); // near the rim: in the middle it would crack instead
                    at = rim * (bark.Radius - 0.04f) + Vector3.up * (s * (bark.Length * 0.5f + 0.05f));
                    motion = new Vector3((R() - 0.5f) * 0.2f, -s, (R() - 0.5f) * 0.2f);
                    edge = new Vector3(-rim.z, 0f, rim.x);
                }
                else
                {
                    var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    at = outward * 0.3f + Vector3.up * y;
                    motion = -outward + Vector3.up * (R() - 0.5f);
                    var around = new Vector3(-outward.z, 0f, outward.x);
                    float turn = 3.14f * R();
                    edge = around * Mathf.Cos(turn) + Vector3.up * Mathf.Sin(turn);
                }
                motion = motion.normalized;
                edge = (edge - motion * Vector3.Dot(edge, motion)).normalized;
                double got = Chop(f, c, p, Axe(at, motion, edge, 80f + 240f * R()), 1 + i % 7, out _, end ? new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) : default);
                if (got > 0) bites++;
                chips += got;
            }
            double end_ = Drawn(f, "end");
            double off = Math.Abs(start - end_ - chips) / start;
            T.Check(bites > 120, $"only {bites} bites");
            T.Check(off < 0.005, $"{off:P2} of the log is unaccounted for");
            T.Note($"{bites} bites took {chips * Pine:F2} kg of {start * Pine:F1}; {off:P3} off");
        }
    }

    [Test]
    static void AR05_ABlowAllocatesNothing_AndCostsTheSameAtTheEnd()
    {
        WoodField f = Whole(Big());
        var c = new WoodCutter(A, 160);
        var v = new WoodVertex[WoodField.VertexCount(A, 160)];
        WoodProfile p = Profile();
        void Hit(int i)
        {
            WoodBlow blow = Axe(new Vector3(-0.3f, (i % 9 - 4) * 0.1f, (i % 5 - 2) * 0.02f), Vector3.right, Vector3.forward);
            if (!WoodChop.Bite(f, blow, p, out WoodBite bite) || !f.Cut(WoodChop.Notch(bite, p, default, false), c.Old, out int from, out int to)) return;
            c.Splinter(c.Begin(f, from, to), 5, i);
            for (int k = 0; k < c.Parts; k++) c.Build(k, Pine);
            f.Recentre(from, to);
            f.WriteRows(v, Mathf.Max(0, from - 1), Mathf.Min(f.Rows - 1, to + 1));
        }
        for (int i = 0; i < 10; i++) Hit(i);
        f.Fill();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long memory = GC.GetAllocatedBytesForCurrentThread();
        clock.Restart();
        for (int i = 0; i < 25; i++) Hit(i);
        double early = clock.Elapsed.TotalMilliseconds / 25;
        clock.Restart();
        for (int i = 25; i < 50; i++) Hit(i);
        double late = clock.Elapsed.TotalMilliseconds / 25;
        memory = GC.GetAllocatedBytesForCurrentThread() - memory;
        T.Check(memory == 0, $"{memory} bytes in 50 blows");
        T.Check(late < 6 && early < 6, $"{early:F2} ms, later {late:F2} ms a blow");
        T.Note($"{early:F2} ms a blow, later {late:F2} ms");
    }

    [Test]
    static void AR06_TheGrainDecidesTheChip()
    {
        WoodProfile p = Profile();
        var c = new WoodCutter(A, 160);
        float Long(Vector3 edge, out WoodBite bite)
        {
            WoodField f = Whole(Big());
            WoodChop.Bite(f, Axe(new Vector3(-0.3f, 0f, 0f), Vector3.right, edge), p, out bite);
            f.Cut(WoodChop.Notch(bite, p, default, false), c.Old, out int from, out int to);
            return (to - from) * f.Bark.Step;
        }
        float across = Long(Vector3.forward, out WoodBite square), along = Long(Vector3.up, out WoodBite split);
        T.Check(square.grain == WoodGrain.Across && split.grain == WoodGrain.Along, "grain");
        T.Check(along > 2.2f * across, $"along the grain {along * 100:F0} cm, across {across * 100:F0} cm");
        T.Check(split.depth <= p.deepest.y + 1e-4f, "a sliver is thin");
        T.Note($"across: {across * 100:F0} cm long, along: {along * 100:F0} cm");
    }

    [Test]
    static void AR07_ChoppingOnePlace_BreaksTheLogInAbout20()
    {
        foreach (var (bark, low, high) in new[] { (Big(), 11, 28), (Small(), 7, 19) })
            foreach (bool bothSides in new[] { false, true })
            {
                WoodField f = Whole(bark);
                var c = new WoodCutter(A, bark.Rows);
                WoodProfile p = Profile();
                var random = new System.Random(1);
                int blows = 0;
                float left = 1f;
                while (left > p.breakAt && blows < 60)
                {
                    float side = bothSides && blows % 2 == 1 ? -1f : 1f, wander = (float)random.NextDouble() - 0.5f;
                    // a V: the blade leans one way, then the other, a little to each side of the middle
                    float lean = blows / (bothSides ? 2 : 1) % 2 == 0 ? 1f : -1f;
                    var motion = new Vector3(side, -0.35f * lean, 0f);
                    Chop(f, c, p, Axe(new Vector3(-0.3f * side, 0.03f * lean + 0.35f * lean * 0.13f + wander * 0.02f, wander * 0.06f), motion, Vector3.forward), 1, out _);
                    blows++;
                    f.Weakest(8, out left);
                }
                T.Note($"{bark.Length * 100:F0} cm log, {(bothSides ? "both sides" : "one side")}: {blows} blows");
                T.Check(blows >= low && blows <= high, $"{blows} blows");
            }
    }

    [Test]
    static void AR08_ABreakAcross_LeavesTwoClosedPiecesThatWeighTheSame()
    {
        WoodField f = Whole(Big()), upper = new WoodField(f.Bark);
        var c = new WoodCutter(A, 160);
        for (int i = 0; i < 12; i++) Chop(f, c, Profile(), Axe(new Vector3(-0.3f, 0.1f + (i % 2) * 0.02f, (i % 3 - 1) * 0.04f), Vector3.right, Vector3.forward), 1, out _);
        double before = Drawn(f, "before");
        f.BreakAt(f.Weakest(8, out _), upper, 0.016f);
        double a = Drawn(f, "lower"), b = Drawn(upper, "upper");
        T.Near((float)(a + b), (float)before, (float)before * 0.0005f, "m³");
        T.Near((float)(f.Volume + upper.Volume), (float)before, (float)before * 0.0005f, "their own sums, m³");
        T.Check(f.Length > 0.5f && upper.Length > 0.4f, $"{f.Length:F2} and {upper.Length:F2} m");
        T.Check(f.Weakest(4, out float left) < 0 || left > 0.6f, $"a fresh stump would break again at once ({left:P0} left)");
    }

    [Test]
    static void AR09_ASplitAlong_LeavesTwoHalvesThatWeighTheSame()
    {
        WoodField f = Whole(Small()), other = new WoodField(f.Bark);
        double before = Drawn(f, "before");
        f.SplitAlong(0.8f, 0.6f, 0.02f, other, 0.002f);
        double a = Drawn(f, "near"), b = Drawn(other, "far");
        T.Near((float)(a + b), (float)before, (float)before * 0.005f, "m³");
        T.Check(a > 0.35 * before && b > 0.35 * before, "both are real halves");
        T.Check(!f.Inside(new Vector3(0.08f, 0f, 0.06f)) && other.Inside(new Vector3(0.08f, 0f, 0.06f)), "each is on its own side");
    }

    [Test]
    static void AR10_ASmallPieceBurstsIntoChipsThatWeighIt()
    {
        foreach (bool thin in new[] { false, true })
        {
            WoodField f = Whole(Big()), rest = new WoodField(f.Bark);
            if (thin) f.SplitAlong(1f, 0f, -0.12f, rest, 0.002f); // a slab as long as the log
            else f.BreakAt(5, rest, 0.01f);
            double before = Drawn(f, "piece");
            var c = new WoodCutter(A, 160);
            c.Splinter(c.BeginWhole(f), 8, 1);
            double chips = 0, weight = 0;
            int built = 0;
            float density = c.DensityFor(f.Mass(Pine).mass);
            for (int k = 0; k < c.Parts; k++)
            {
                if (!c.Build(k, density)) continue;
                weight += c.Mass.mass;
                chips += Built(c, "chunk " + k);
                built++;
            }
            T.Check(built >= 6, $"{built} chunks");
            T.Note($"{before * Pine:F2} kg into {built} chunks: {weight:F2} kg, drawn {chips * Pine:F2} kg");
            T.Near((float)chips, (float)before, (float)before * 0.04f, "drawn, m³");
            T.Near((float)weight, (float)(before * Pine), (float)before * Pine * 0.001f, "kg");
        }
    }

    // ---- in the scene ----

    /// <summary>A room with a floor of its own and one log on it, playing.</summary>
    static WoodLog Stand(bool big = true, bool upright = false)
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 100f);
        floor.transform.localScale = new Vector3(12f, 1f, 12f);
        WoodProfile p = Profile();
        p.material = new Material(Shader.Find("RageRoom/WoodLog"));
        var log = new GameObject("Log").AddComponent<WoodLog>();
        log.profile = p;
        log.itemId = big ? "wd_big_log" : "wd_small_log";
        log.radius = big ? 0.17f : 0.14f;
        log.length = big ? 1.2f : 0.45f;
        log.lies = !upright;
        log.MakePieces();
        log.transform.SetPositionAndRotation(new Vector3(0f, upright ? log.length / 2f : log.radius, 100f), upright ? Quaternion.identity : Quaternion.Euler(0f, 0f, 90f));
        Room.Play();
        return Sim.Find("Log").GetComponent<WoodLog>();
    }

    static double Seen(WoodPiece piece, string what) => Measured(piece.Mesh.vertices, piece.Mesh.triangles, what);
    static double Seen(WoodLog log) => log.pieces.Where(x => x.gameObject.activeInHierarchy).Sum(x => Seen(x, x.name));
    static double SeenChips() => WoodDebris.Existing.Chips.Sum(c => Measured(c.Mesh.vertices, c.Mesh.triangles, c.name));

    /// <summary>An axe blow straight down on a lying log, 'along' metres from its middle; the edge lies across the grain unless told otherwise.</summary>
    static WoodOutcome Down(WoodPiece piece, float along, float energy = 242f, Vector3? edge = null, float aside = 0f, float lean = 0f)
    {
        // it meets the bark (17 cm up) 'along' metres from the middle, however it leans
        Vector3 middle = piece.transform.TransformPoint(new Vector3(0f, along, 0f)) + new Vector3(-0.13f * lean, 0.3f, aside), half = (edge ?? Vector3.forward).normalized * 0.056f;
        return piece.Strike(middle - half, middle + half, new Vector3(lean, -1f, 0f), middle + new Vector3(lean, -1f, 0f) * 0.13f, energy);
    }

    [Test]
    static void AR11_ABlow_ThrowsAChipThatWeighsWhatTheLogLost()
    {
        WoodLog log = Stand();
        WoodPiece piece = log.pieces[0];
        double before = Seen(log);
        float kg = log.Mass;
        WoodOutcome outcome = Down(piece, 0.1f);
        T.Check(outcome.result == WoodResult.Chip, outcome.result.ToString());
        WoodDebris chips = WoodDebris.Existing;
        T.Check(chips.Loose >= 1, "a chip flies");
        double after = Seen(log), flying = SeenChips();
        T.Near((float)(before - after), (float)flying, 2e-7f, "m³ lost and m³ flying");
        T.Near(kg - log.Mass, chips.Chips.Sum(c => c.Mass), 1e-3f, "kg");
        WoodChip chip = chips.Chips[0];
        Vector3 away = chip.transform.position - piece.transform.TransformPoint(new Vector3(0f, 0.1f, 0f));
        T.Check(away.magnitude < 0.25f, $"the chip starts in the notch ({away.magnitude:F2} m off)");
        T.Check(chip.Body.linearVelocity.magnitude > 1.5f && chip.Body.linearVelocity.magnitude < 7f, $"{chip.Body.linearVelocity.magnitude:F1} m/s");
        T.Note($"{(before - after) * Pine * 1000:F0} g off the log, {chips.Loose} chip(s), {flying * Pine * 1000:F0} g");
    }

    [Test]
    static void AR12_AnEdge_CracksFirst_ThenShattersThere()
    {
        WoodLog log = Stand();
        WoodPiece piece = log.pieces[0];
        float whole = log.Mass;
        T.Check(Down(piece, 0.57f).result == WoodResult.Crack, "3 cm from the end: the first blow cracks it");
        T.Check(piece.OpenCracks == 1, "one crack");
        double nick = (whole - log.Mass) / Pine; // the lifted wedge is drawn a little proud, so here the scales, not the drawing
        T.Check(nick * Pine > 0.0005 && nick * Pine < 0.03, $"only a nick comes off yet ({nick * Pine * 1000:F0} g)");
        T.Check(Down(piece, 0.45f).result == WoodResult.Chip, "12 cm away is another place: an ordinary chip");
        T.Check(piece.OpenCracks == 1, "the crack is still there");
        int loose = WoodDebris.Existing.Loose;
        double then = Seen(log);
        T.Check(Down(piece, 0.56f).result == WoodResult.Shatter, "the same place again shatters");
        int splinters = WoodDebris.Existing.Loose - loose;
        T.Check(splinters >= 4 && splinters <= 12, $"{splinters} splinters");
        T.Check(piece.OpenCracks == 0, "the crack went with it");
        T.Note($"nick {nick * Pine * 1000:F0} g, then {splinters} splinters of {(then - Seen(log)) * Pine * 1000:F0} g");
    }

    [Test]
    static void AR13_AWeakBlow_OnlyLengthensTheCrack()
    {
        WoodLog log = Stand();
        WoodPiece piece = log.pieces[0];
        Down(piece, 0.57f);
        float length = piece.Crack(0).to - piece.Crack(0).from;
        double before = Seen(log);
        T.Check(Down(piece, 0.57f, 40f).result == WoodResult.Crack, "it doesn't shatter");
        T.Check(piece.Crack(0).to - piece.Crack(0).from > length + 0.01f, "longer");
        T.Near((float)(Seen(log) / before), 1f, 1e-3f, "nothing comes off");
    }

    [Test]
    static void AR14_TheLipOfANotch_IsAnEdgeToo()
    {
        WoodLog log = Stand();
        WoodPiece piece = log.pieces[0];
        Down(piece, 0f, lean: -0.3f);
        Down(piece, 0f, lean: -0.3f);
        WoodResult first = WoodResult.None;
        foreach (float at in new[] { 0.035f, 0.045f, -0.13f, -0.14f, -0.12f })
        {
            first = Down(piece, at).result;
            if (first == WoodResult.Crack) break;
        }
        T.Check(first == WoodResult.Crack, "standing wood beside a notch cracks first: " + first);
    }

    [Test]
    static void AR15_EnoughBlows_BreakItInTwo_AndTheBillCountsItOnce()
    {
        WoodLog log = Stand();
        var bill = Sim.FindAll<BillTracker>().Single();
        int items = bill.ItemCount, blows = 0;
        double before = Seen(log), thrown = 0;
        WoodOutcome outcome = default;
        WoodDebris chips = WoodDebris.Existing;
        while (outcome.result != WoodResult.Broke && blows < 45)
        {
            float lean = blows % 2 == 0 ? 0.35f : -0.35f;
            outcome = Down(log.pieces[0], 0.05f * Mathf.Sign(lean), aside: (blows % 3 - 1) * 0.03f, lean: lean);
            blows++;
        }
        thrown = chips.Thrown;
        T.Check(outcome.result == WoodResult.Broke, "never broke");
        T.Check(blows >= 12 && blows <= 36, $"{blows} blows");
        T.Check(log.PiecesInUse == 2 && outcome.brokenMass > 30f, $"{log.PiecesInUse} pieces, {outcome.brokenMass:F0} kg");
        double after = Seen(log);
        T.Near((float)(after + thrown / Pine), (float)before, (float)before * 0.005f, "pieces and chips together, m³");
        T.Check(bill.ItemCount == items + 1, "on the bill");
        for (int i = 0; i < 40; i++) Down(log.pieces[0], 0.3f - 0.02f * (i % 3), lean: i % 2 == 0 ? 0.3f : -0.3f, aside: (i % 3 - 1) * 0.03f);
        T.Check(bill.ItemCount == items + 1, "only once");
        T.Check(log.PiecesInUse <= 4, "at most four");
        T.Note($"broke at blow {blows}: {log.pieces[0].Mass:F1} kg left in the first piece");
    }

    [Test]
    static void AR16_AnUprightLog_SplitsDownItsMiddle()
    {
        WoodLog log = Stand(big: false, upright: true);
        WoodPiece piece = log.pieces[0];
        double before = Seen(log);
        WoodOutcome Split()
        {
            Vector3 at = piece.transform.TransformPoint(new Vector3(0.01f, 0.4f, 0f));
            return piece.Strike(at - Vector3.forward * 0.056f, at + Vector3.forward * 0.056f, Vector3.down, at + Vector3.down * 0.17f, 242f);
        }
        WoodOutcome first = Split();
        T.Check(first.result == WoodResult.Crack && piece.Crack(0).splits, "a split across the end first: " + first.result);
        T.Near((float)(Seen(log) / before), 1f, 1e-5f, "no wood lost yet");
        WoodOutcome second = Split();
        T.Check(second.result == WoodResult.Broke && log.PiecesInUse == 2, "then it falls in half: " + second.result);
        T.Near((float)Seen(log), (float)before, (float)before * 0.005f, "the halves weigh the log");
        T.Check(log.pieces.Take(2).All(x => x.Mass > 0.35f * 13f), "real halves");
    }

    [Test]
    static void AR22_NoBlowIsWasted()
    {
        WoodLog log = Stand();
        int nothing = 0;
        for (int i = 0; i < 40; i++)
        {
            // leaning the wrong way, under the standing wood, again and again
            float lean = i % 2 == 0 ? 0.35f : -0.35f;
            float before = log.Mass;
            WoodOutcome outcome = Down(log.pieces[0], -0.03f * Mathf.Sign(lean), lean: lean, aside: (i % 3 - 1) * 0.03f);
            if (outcome.result == WoodResult.None || before - log.Mass < 0.0005f) nothing++;
        }
        T.Check(nothing <= 2, $"{nothing} of 40 blows took nothing");
        T.Note($"{nothing} of 40 took nothing");
    }

    [Test]
    static void AR17_ABluntTool_DentsAndFinishesCracks()
    {
        WoodLog log = Stand();
        WoodPiece piece = log.pieces[0];
        Vector3 top = piece.transform.TransformPoint(new Vector3(-0.17f, 0.2f, 0f));
        top = piece.transform.TransformPoint(new Vector3(0f, 0.2f, 0f)) + Vector3.up * 0.17f;
        double before = Seen(log);
        T.Check(piece.Bump(top, Vector3.down, 150f).result == WoodResult.Dent, "a dent");
        double lost = (before - Seen(log)) * Pine * 1000;
        T.Check(lost > 1 && lost < 40, $"{lost:F1} g of crumbs");
        T.Check(WoodDebris.Existing.Loose == 0, "no clean chip");
        Down(piece, 0.57f);
        Vector3 end = piece.transform.TransformPoint(new Vector3(0f, 0.57f, 0f)) + Vector3.up * 0.17f;
        T.Check(piece.Bump(end, Vector3.down, 150f).result == WoodResult.Shatter, "a hammer finishes the crack");
        T.Note($"a dent of {lost:F1} g");
    }

    [Test]
    static void AR18_ResetRoom_MakesItWhole()
    {
        WoodLog log = Stand();
        double before = Seen(log);
        Vector3 at = log.pieces[0].transform.position;
        for (int i = 0; i < 45; i++) Down(log.pieces[0], i % 2 == 0 ? 0.05f : -0.05f, lean: i % 2 == 0 ? 0.35f : -0.35f, aside: (i % 3 - 1) * 0.03f);
        Down(log.pieces[0], 0.57f);
        log.pieces[0].transform.position += Vector3.right;
        T.Check(log.PiecesInUse > 1, "broken first");
        RoomReset.Run();
        T.Check(log.PiecesInUse == 1, "one piece");
        T.Near((float)Seen(log), (float)before, 1e-7f, "every gram back");
        T.Check((log.pieces[0].transform.position - at).magnitude < 1e-4f, "where it was");
        T.Check(log.pieces[0].OpenCracks == 0, "no cracks");
        T.Check(WoodDebris.Existing.Loose == 0 && WoodDebris.Existing.Littered == 0, "chips swept up");
    }

    [Test]
    static void AR19_ChipsBecomeLitter_AndTheirNumberIsBounded()
    {
        WoodLog log = Stand();
        WoodDebris chips = WoodDebris.Existing;
        int Objects() => Sim.FindAll<Transform>().Count(t => t.root.name == "Log" || t.root.name == "[Wood Chips]");
        int objects = Objects();
        int most = 0;
        for (int i = 0; i < 120; i++)
        {
            Down(log.pieces[i % 2 == 0 || !log.pieces[1].gameObject.activeInHierarchy ? 0 : 1], (i % 11 - 5) * 0.1f, lean: i % 2 == 0 ? 0.3f : -0.3f, aside: (i % 3 - 1) * 0.04f);
            foreach (WoodChip c in chips.Chips) { c.Body.position = new Vector3(1f, 0.02f, 101f); c.transform.position = c.Body.position; c.Body.linearVelocity = Vector3.zero; c.Body.angularVelocity = Vector3.zero; }
            most = Mathf.Max(most, chips.Loose);
            if (i % 10 == 9) Sim.Run(0.6f);
        }
        Sim.Run(1f);
        T.Check(most <= log.profile.movingChips + 8, $"{most} loose at once");
        T.Check(chips.Loose == 0 && chips.Littered > 20, $"{chips.Loose} loose, {chips.Littered} in the litter");
        T.Check(Objects() == objects, "no object was made or destroyed");
        double litter = Math.Abs(Measured(chips.Litter.vertices, chips.Litter.triangles, "litter"));
        T.Check(litter > 0, "the litter is made of whole chips");
        T.Note($"{chips.Littered} chips in the litter, {chips.Litter.triangles.Length / 3} triangles, {litter * Pine:F2} kg");
    }

    [Test]
    static void AR20_OnlyTheChangedRingsAreSentToTheGraphicsCard()
    {
        WoodLog log = Stand();
        Mesh mesh = log.pieces[0].Mesh;
        int whole = mesh.vertexCount;
        for (int i = 0; i < 20; i++) Down(log.pieces[0], (i % 5 - 2) * 0.12f);
        T.Check(mesh.vertexCount == whole, "the mesh never grows");
        mesh.UploadedVertices = 0;
        Down(log.pieces[0], 0.02f);
        T.Check(mesh.UploadedVertices > 0 && mesh.UploadedVertices < whole / 4, $"{mesh.UploadedVertices} of {whole}");
        T.Note($"{mesh.UploadedVertices} of {whole} vertices");
    }

    [Test]
    static void AR21_TheAxeInYourHands_ChopsIt()
    {
        WoodLog log = Stand();
        Room.Equip("wooden_axe");
        Vector3 top = log.pieces[0].transform.position + Vector3.up * 0.16f;
        Room.StandAndAim(top, 0.95f);
        double before = Seen(log);
        float m = 0f;
        System.Action<MeleeHit> weigh = h => m = h.weapon.EffectiveMassAt(h.point);
        MeleeWeapon.AnyStruck += weigh;
        Room.SwingOnce(1.2f);
        MeleeWeapon.AnyStruck -= weigh;
        MeleeHit[] wood = Room.Hits.Where(h => h.collider != null && h.collider.GetComponentInParent<WoodPiece>() != null).ToArray();
        T.Check(wood.Length == 1, $"{wood.Length} hits on the log");
        MeleeHit hit = wood[0];
        double grams = (before - Seen(log)) * Pine * 1000;
        T.Note($"{hit.impulse * hit.impulse / (2f * m):F0} J, {m:F2} kg, {wood[0].impulse:F0} N·s, strength {hit.strength:F2}, {grams:F0} g off, cracks {log.pieces[0].OpenCracks}");
        T.Check(hit.chopped && hit.blocked, "the blade sticks");
        T.Check(hit.chipped && hit.strength <= HitStrength.SmashAbove && hit.strength >= HitStrength.SolidFrom, "a chop is solid, not a smash");
        T.Near((float)grams, 170f, 50f, "the biggest blow frees a big chip (it comes in at a slant), g");
        Room.StandAndAim(top + Vector3.right * 0.3f, 0.95f);
        before = Seen(log);
        MeleeWeapon.AnyStruck += weigh;
        Room.SwingOnce(0f);
        MeleeWeapon.AnyStruck -= weigh;
        T.Note($"hits {Room.Hits.Count}: {string.Join(", ", Room.Hits.Select(h => $"{h.impulse:F0} Ns {h.impulse * h.impulse / (2f * m):F0} J {h.chopped} {h.chipped}"))}");
        grams = (before - Seen(log)) * Pine * 1000;
        T.Note($"a quick swing: {grams:F0} g");
        T.Near((float)grams, 130f, 60f, "a quick swing bites too, g");
        foreach (string blunt in new[] { "baseball_bat", "sledgehammer_01" })
        {
            Room.Equip(blunt);
            Room.StandAndAim(top + Vector3.right * 0.25f, 0.95f);
            before = Seen(log);
            Room.SwingOnce(1.2f);
            grams = (before - Seen(log)) * Pine * 1000;
            T.Note($"{blunt}: {grams:F0} g");
            T.Check(grams < 60, "a blunt tool only bruises it");
        }
    }

    [Test]
    static void AR33_AHeldChop_BitesDeeperThanAQuickOne_WhereverYouStand()
    {
        foreach (float dist in new[] { 0.95f, 1.4f })
        {
            var grams = new List<double>();
            var blow = new List<double>();
            foreach (float hold in new[] { 0f, 0.11f, 0.3f, 0.5f, 0.9f })
            {
                WoodLog log = Stand();
                Room.Equip("wooden_axe");
                Room.StandAndAim(log.pieces[0].transform.position + Vector3.up * 0.16f, dist);
                double before = Seen(log);
                Room.SwingOnce(hold);
                grams.Add((before - Seen(log)) * Pine * 1000);
                blow.Add(Room.Hits.First(h => h.chopped).impulse);
            }
            string all = string.Join(", ", grams.Select(g => $"{g:F0}")), hard = string.Join(", ", blow.Select(n => $"{n:F1}"));
            T.Note($"{dist} m, held 0 / 0.11 / 0.3 / 0.5 / 0.9 s: {hard} N·s, {all} g");
            // the blade's mass at the exact point it lands differs a little from blow to blow
            for (int i = 1; i < blow.Count; i++) T.Check(blow[i] >= blow[i - 1] * 0.95, $"holding longer never hits softer: {hard} N·s at {dist} m");
            T.Check(blow[^1] > blow[0] * 1.3, $"a full wind-up hits clearly harder than a tap: {hard} N·s at {dist} m");
            T.Check(grams[^1] > grams[0] * 1.15, $"and bites deeper: {all} g at {dist} m");
        }
    }

    [Test]
    static void AR34_ALooseChipOnTheLog_DoesNotStopTheAxe()
    {
        WoodLog log = Stand();
        Room.Equip("wooden_axe");
        Vector3 top = log.pieces[0].transform.position + Vector3.up * 0.16f;
        Room.StandAndAim(top, 0.95f);
        Room.SwingOnce(1f);
        var chip = WoodDebris.Existing.Chips.First();
        chip.Body.isKinematic = true; // held where the next blow comes down
        chip.Body.position = chip.Body.transform.position = top + Vector3.up * 0.08f;
        Physics.SyncTransforms();
        Room.StandAndAim(top, 0.95f);
        double before = Seen(log);
        Room.SwingOnce(1f);
        T.Check((before - Seen(log)) * Pine * 1000 > 20, $"the blow stopped on a chip: {string.Join(", ", Room.Hits.Select(h => h.collider.name))}");
    }

    [Test]
    static void AR39_AnAxeInADeepNotch_StillBites()
    {
        WoodLog log = Old(Furnish(), 2);
        Room.Equip("wooden_axe");
        Transform t = log.pieces[0].transform;
        Vector3 at = Drawn(log).center; // the middle of the trunk: aiming there lands on its near side, then deeper in
        var missed = new List<int>();
        for (int swing = 1; swing <= 20 && log.pieces.Count(p => p.gameObject.activeSelf) == 1; swing++)
        {
            Room.StandAndAim(at, 1.4f);
            double before = Seen(log);
            Room.SwingOnce(1f);
            if ((before - Seen(log)) * Pine * 1000 < 1) missed.Add(swing);
        }
        T.Check(missed.Count == 0, $"swings that took no wood: {string.Join(", ", missed)}");
    }

    [Test]
    static void AR40_AGiantLog_ComesApartIn25To40Swings()
    {
        var counts = new List<string>();
        bool all = true;
        foreach (int look in new[] { 1, 2 })
        {
            WoodLog log = Old(Furnish(), look);
            Room.Equip("wooden_axe");
            Vector3 at = Drawn(log).center;
            int swings = 0, took = 0;
            while (swings < 60 && log.pieces.Count(p => p.gameObject.activeSelf) == 1)
            {
                Room.StandAndAim(at, 1.4f);
                double before = Seen(log);
                Room.SwingOnce(1f);
                swings++;
                double grams = (before - Seen(log)) * Pine * 1000;
                if (grams >= 1) took++;
            }
            counts.Add($"look {look}: {swings} swings, {took} took wood, split {log.pieces.Count(p => p.gameObject.activeSelf) > 1}");
            all &= swings >= 25 && swings <= 40;
        }
        T.Note(string.Join("; ", counts));
        T.Check(all, string.Join("; ", counts));
    }

    // ---- the logs in the Wooden Room: two ordinary ones, and an old giant copy of each ----

    /// <summary>A room of its own with a floor, the Wooden Room's logs placed on it by the builder's own code (the study's x and y as x and z), playing.</summary>
    internal static WoodLog[] Furnish(bool play = true)
    {
        Room.Build(play: false);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0f, -0.5f, 100f);
        floor.transform.localScale = new Vector3(20f, 1f, 20f);
        WoodLog[] logs = WoodContent.PlaceLogs(null, (x, y) => new Vector3(x, 0f, 100f + y));
        string[] names = logs.Select(l => l.name).ToArray();
        if (!play) return logs;
        Room.Play();
        return names.Select(n => Sim.Find(n).GetComponent<WoodLog>()).ToArray();
    }

    /// <summary>Exactly where its surface is (a renderer's own bounds grow when it is turned).</summary>
    static Bounds Drawn(WoodLog log)
    {
        Transform t = log.pieces[0].transform;
        Vector3[] v = log.pieces[0].GetComponent<MeshFilter>().sharedMesh.vertices.Select(t.TransformPoint).ToArray();
        var b = new Bounds(v[0], Vector3.zero);
        foreach (Vector3 p in v) b.Encapsulate(p);
        return b;
    }

    [Test]
    static void AR23_TheWoodenRoomHasTwoLogs_OfTheirRealSizeAndWeight()
    {
        WoodLog[] logs = Furnish();
        T.Check(logs.Count(l => l.look == 0) == 2, "two ordinary logs");
        WoodLog big = logs.Single(l => l.look == 0 && l.itemId == "wd_big_log"), small = logs.Single(l => l.look == 0 && l.itemId == "wd_small_log");
        T.Near(big.Mass, 54f, 3f, "the big one, kg");
        T.Near(small.Mass, 14f, 1.5f, "the small one, kg");
        Bounds lying = Drawn(big), standing = Drawn(small);
        T.Check(lying.size.y < 0.36f && Mathf.Max(lying.size.x, lying.size.z) > 1.1f, "it lies down: " + lying.size);
        T.Near(standing.size.y, 0.45f, 0.01f, "it stands on end");
        foreach (Bounds b in new[] { lying, standing }) T.Near(b.min.y, 0.002f, 0.004f, "it touches the floor, not sunk in or floating");
        Vector3[] rest = { big.pieces[0].transform.position, small.pieces[0].transform.position };
        Sim.Run(1f);
        T.Check(Vector3.Distance(rest[0], big.pieces[0].transform.position) < 0.01f && Vector3.Distance(rest[1], small.pieces[0].transform.position) < 0.01f, "they stay put");
        T.Check(big.pieces[0].GetComponent<Renderer>().sharedMaterial.shader.name == "RageRoom/WoodLog", "in their own material");
    }

    [Test]
    static void AR24_TheLogsStandInOpenFloor_AndLeaveTheLayoutAlone()
    {
        WoodLog[] logs = Furnish();
        string layout = System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, "Assets/_Project/Rooms/Wooden/layout.json"));
        T.Check(!layout.Contains("_log"), "the logs have their own file");
        var spots = System.Text.RegularExpressions.Regex.Matches(layout, "\"x\": ([-\\d.eE]+),\\s*\"y\": ([-\\d.eE]+),").Cast<System.Text.RegularExpressions.Match>()
            .Select(m => new Vector3(Number(m, 1), 0f, 100f + Number(m, 2))).ToArray();
        T.Check(spots.Length > 30, $"{spots.Length} things");
        foreach (WoodLog log in logs.Where(l => l.look == 0))
        {
            Bounds b = Drawn(log);
            float nearest = spots.Min(s => new Vector3(Mathf.Max(0f, Mathf.Abs(s.x - b.center.x) - b.extents.x), 0f, Mathf.Max(0f, Mathf.Abs(s.z - b.center.z) - b.extents.z)).magnitude);
            T.Check(nearest > 0.5f, $"{log.itemId} is {nearest:F2} m from something");
            T.Check(b.min.x > -2.8f && b.max.x < 2.8f && Vector3.Distance(b.center, new Vector3(0f, 0.2f, 101.2f)) > 1.5f, "room to walk round it, and away from where you start");
        }
        for (int i = 0; i < logs.Length; i++)
            for (int k = 0; k < i; k++) T.Check(!Drawn(logs[i]).Intersects(Drawn(logs[k])), $"{logs[i].name} and {logs[k].name} apart");
    }

    static float Number(System.Text.RegularExpressions.Match m, int g) => float.Parse(m.Groups[g].Value, System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    static void AR25_TheLogsShowInTheEditor_AndInTheRoomsReflections()
    {
        // The reflections are baked before Play makes the real surface.
        foreach (WoodLog log in Furnish(play: false))
        {
            Mesh mesh = log.pieces[0].GetComponent<MeshFilter>().sharedMesh;
            T.Check(mesh != null && mesh.vertexCount > 500 && mesh.vertexCount < 3000, $"{log.name}: a light stand-in ({(mesh == null ? 0 : mesh.vertexCount)} vertices), it is saved in the scene");
            T.Near((float)Measured(mesh.vertices, mesh.triangles, log.name), Mathf.PI * log.radius * log.radius * log.length, Mathf.Max(0.012f, 0.08f * Mathf.PI * log.radius * log.radius * log.length), "about the log's size");
        }
    }

    [Test]
    static void AR26_TheirTexturesAreInTheProject_AndCredited()
    {
        Furnish(play: false);
        Material m = WoodContent.EnsureMaterial();
        foreach (string slot in new[] { "_BarkMap", "_BarkNormal", "_WoodMap", "_WoodNormal", "_EndMap" }) T.Check(m.GetTexture(slot) != null, slot);
        string credits = System.IO.File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, "Assets/_Project/Data/credits.json"));
        foreach (string id in new[] { "bark_brown_01", "white_maple_veneer", "barnaslingan_01" }) T.Check(credits.Contains($"\"{id}\""), "credited: " + id);
    }

    [Test]
    static void AR27_EveryWoodSoundIsThere()
    {
        Furnish(play: false);
        WoodProfile p = WoodContent.EnsureProfile();
        T.Check(p.chop.HasClips && p.crack.HasClips && p.shatter.HasClips && p.breakInTwo.HasClips && p.chipLands.HasClips && p.knock.HasClips, "all six have clips");
        T.Check(p.splinterEffect != null, "a puff of splinters");
        T.Check(ReferenceEquals(p, WoodContent.EnsureProfile()), "made once; tuning it in the Inspector is kept");
    }

    static WoodLog Old(WoodLog[] logs, int look) => logs.Single(l => l.look == look);

    [Test]
    static void AR35_TheOldLogsAreTheFirstTwo_ThreeAndFourTimesAsLarge()
    {
        WoodLog[] logs = Furnish();
        T.Check(logs.Length == 4, $"{logs.Length} logs");
        foreach (var (look, times) in new[] { (1, 3f), (2, 4f) })
        {
            WoodLog old = Old(logs, look), first = logs.Single(l => l.look == 0 && l.itemId == old.itemId);
            T.Near(old.radius, times * first.radius, 1e-4f, "radius");
            T.Near(old.length, times * first.length, 1e-4f, "length");
            T.Near(old.Mass / first.Mass, times * times * times, 0.05f * times * times * times, "the same wood, so its weight goes with its volume");
            T.Check(old.lies == first.lies && ReferenceEquals(old.profile, first.profile) && old.pieces.Length == first.pieces.Length, "it lies or stands, and is tuned, like the first");
            T.Near(old.pieces[0].GetComponents<MeshCollider>().Length, old.length / WoodPiece.BlockLength, 0.5f, "a collider block every 10 cm");
            T.Check(old.pieces[0].Mesh.vertexCount < 65536, "16-bit indices");
            int triangles = WoodField.IndexCount(old.Bark.Angles, old.Bark.Rows) / 3;
            T.Check(triangles <= 50_000, $"{triangles:N0} triangles: an old log leaves the phone room for it chopped");
            T.Check(old.pieces[0].GetComponentsInChildren<Rigidbody>(true).Length == 1 && old.pieces[0].twigs.GetComponent<Collider>() == null, "twigs are only to look at");
            Vector3 rest = old.pieces[0].transform.position;
            Sim.Run(1f);
            T.Check(Vector3.Distance(rest, old.pieces[0].transform.position) < 0.01f, "it stays put");
        }
        T.Check(logs.Where(l => l.look == 0).All(l => l.Twigs == null && l.Bark.Angles == 128), "the first two are as they were");
    }

    [Test]
    static void AR36_ATwigGoesWithTheWoodUnderIt_AndResetBringsItBack()
    {
        WoodLog log = Old(Furnish(), 1);
        WoodPiece piece = log.pieces[0];
        uint all = piece.TwigsHeld;
        T.Check(all == (1u << log.Twigs.Count) - 1u && log.Twigs.Count >= 10, $"every twig is on: {log.Twigs.Count}");
        var into = new ushort[log.Twigs.Indices.Length];
        T.Check(log.Twigs.Write(all, into) == into.Length, "all of their triangles");
        // chop at the foot of the first twig until it goes
        int first = log.Twigs.Indices[0], blows = 0;
        Vector3 foot = log.Twigs.Vertices[first].position, outward = new Vector3(foot.x, 0f, foot.z).normalized;
        while ((piece.TwigsHeld & 1u) != 0 && blows < 6)
        {
            Vector3 at = piece.transform.TransformPoint(foot + outward * 0.2f), way = piece.transform.TransformDirection(-outward);
            Vector3 half = piece.transform.TransformDirection(Vector3.Cross(outward, Vector3.up)) * 0.056f;
            piece.Strike(at - half, at + half, way, at + way * 0.17f, 242f);
            blows++;
        }
        T.Check((piece.TwigsHeld & 1u) == 0, "its wood is chopped away, and it went too");
        T.Check(System.Numerics.BitOperations.PopCount(piece.TwigsHeld) >= log.Twigs.Count - 3, "the others stay");
        RoomReset.Run();
        T.Check(piece.TwigsHeld == all, "Reset room brings it back");
    }

    [Test]
    static void AR37_WhenAnOldLogBreaksOrSplits_EachTwigIsOnOnePieceAtMost()
    {
        foreach (bool split in new[] { false, true })
        {
            var bark = new WoodBark(0.51f, 3.6f, 192, 240, 11, true, 1);
            var twigs = new WoodTwigs(bark, 14, 11, true);
            WoodField f = Whole(bark), other = new WoodField(bark);
            uint all = twigs.Held(f);
            if (split) f.SplitAlong(0.6f, 0.8f, 0.05f, other, 0.0025f); else f.BreakAt(100, other, 0.016f);
            uint a = twigs.Held(f), b = twigs.Held(other);
            T.Check((a & b) == 0, "never on both");
            T.Check(a != 0 && b != 0 && System.Numerics.BitOperations.PopCount(a | b) >= twigs.Count - 3, $"shared out: {Convert.ToString(a, 2)} and {Convert.ToString(b, 2)} of {Convert.ToString(all, 2)}");
        }
    }

    [Test]
    static void AR38_ChipsOfAnOldLogKeepItsLook()
    {
        foreach (int look in new[] { 0, 1, 2 })
            foreach (bool sawn in new[] { false, true })
            {
                uint n = WoodVertex.Pack(Vector3.up, sawn, look);
                T.Check(WoodVertex.LookOf(n) == look && WoodVertex.IsSawnEnd(n) == sawn, $"look {look}, sawn {sawn}");
            }
        WoodLog log = Old(Furnish(), 1);
        T.Check(Down(log.pieces[0], 0.1f).result != WoodResult.None, "a blow lands");
        WoodChip chip = WoodDebris.Existing.Chips.First();
        T.Check(Enumerable.Range(0, chip.vertexCount).All(i => WoodVertex.LookOf(chip.vertices[i].normal) == 1), "its chip is old wood too");
    }

    static List<string> Heard() { var names = FakeMedia.Sounds.Select(x => x.clip.name).ToList(); FakeMedia.Sounds.Clear(); return names; }

    [Test]
    static void AR28_EachKindOfHitHasItsOwnSound()
    {
        WoodLog big = Furnish()[0];
        WoodProfile p = big.profile;
        WoodPiece piece = big.pieces[0];
        Room.StandAndAim(piece.transform.position, 1f); // near enough to hear
        Sim.Run(0.5f);
        void Expect(SoundSet set, string what)
        {
            var heard = Heard();
            T.Check(heard.Count(n => set.clips.Any(c => c.name == n)) == 1, $"{what}: heard {string.Join(", ", heard)}");
            Sim.Run(0.4f);
            Heard();
        }
        Heard();
        T.Check(Down(piece, 0f).result == WoodResult.Chip, "a chip"); Expect(p.chop, "a chop");
        T.Check(Down(piece, 0.57f).result == WoodResult.Crack, "a crack"); Expect(p.crack, "a crack");
        T.Check(Down(piece, 0.57f).result == WoodResult.Shatter, "a shatter"); Expect(p.shatter, "a shatter");
        for (int k = 0; k < 60 && big.PiecesInUse == 1; k++) { Sim.Run(1.2f); Heard(); Down(piece, 0f, aside: (k % 3 - 1) * 0.05f, lean: k % 2 == 0 ? 0.35f : -0.35f); }
        T.Check(big.PiecesInUse == 2, "in two"); Expect(p.breakInTwo, "a snap");
        Sim.Run(1f);
        Heard();
        Collider block = piece.GetComponents<MeshCollider>().First(c => c.enabled), ground = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Collider>();
        void Land(float speed) => FakePhysics.SendCollisionEnter(block, ground, piece.transform.position, Vector3.up, Vector3.up * speed, Vector3.up * speed * 20f);
        Land(0.2f);
        T.Check(Heard().Count == 0, "resting is silent");
        Land(3f);
        T.Check(Heard().Any(n => p.knock.clips.Any(c => c.name == n)), "a log that drops knocks");
    }

    [Test]
    static void AR29_AChopIsHeardOnce_AndOnlyASnapSlowsTime()
    {
        WoodLog log = Furnish()[0];
        WoodPiece piece = log.pieces[0];
        Room.Equip("wooden_axe");
        Room.StandAndAim(piece.transform.position + Vector3.up * 0.16f, 0.95f);
        Heard();
        Room.SwingOnce(1.2f);
        var chops = Room.Swing.Current.chopSounds.clips.Concat(Room.Swing.Current.voice.chop.clips).Concat(log.profile.chop.clips).Select(c => c.name).Distinct().ToArray();
        T.Check(Heard().Count(n => chops.Contains(n)) == 1, "one thunk a swing");
        T.Check(FeelSummary(new MeleeHit { chipped = true, strength = 0.7f, impulse = 26f }) == false, "a chip does not slow time");
        T.Check(FeelSummary(new MeleeHit { broke = true, snappedOff = true, strength = 1f, impulse = 26f }) == false, "nor does a shattered edge");
        T.Check(FeelSummary(new MeleeHit { broke = true, snappedOff = true, strength = 1f, impulse = 26f, brokenMass = 25f }), "a log falling in two does");
    }

    /// <summary>Feels one hit; true if it started slow motion.</summary>
    static bool FeelSummary(MeleeHit hit)
    {
        Sim.Run(9f); // past the cool-down
        hit.blocked = true;
        var feel = Sim.FindAll<ImpactFeel>().Single();
        T.Check(feel != null, "the room has impact feel");
        feel.BeginSwing();
        feel.Feel(hit);
        Sim.Run(0.25f);
        return TimeControl.InSlowMotion;
    }

    [Test]
    static void AR30_TheAxeIsKeen_AndABluntBladeBitesLess()
    {
        Furnish();
        Room.Equip("wooden_axe");
        T.Near(Room.Swing.Current.GetComponent<Blade>().sharpness, 1f, 1e-4f, "the axe");
        foreach (string id in new[] { "antique_katana_01", "chef_knife", "machete", "wooden_handle_saber" })
        {
            Room.Equip(id);
            float s = Room.Swing.Current.GetComponent<Blade>().sharpness;
            T.Check(s >= 0.5f && s < 1f, $"{id}: {s}");
        }
    }

    [Test]
    static void AR31_TheAxeHasAPolishedEdge_AndShowsTheRoom()
    {
        Room.Build(play: false);
        Room.Play();
        Room.Equip("wooden_axe");
        Renderer look = Room.Swing.Current.GetComponentsInChildren<Renderer>().First(r => r.sharedMaterial != null && r.sharedMaterial.GetTexture("_MetallicGlossMap") != null);
        Material m = look.sharedMaterial;
        T.Check(m.IsKeywordEnabled("_METALLICSPECGLOSSMAP") && m.IsKeywordEnabled("_NORMALMAP"), "the maps are switched on");
        T.Check(m.GetTexture("_BaseMap") != null && m.GetTexture("_BumpMap") != null, "its own paint and relief");
        T.Near(m.GetFloat("_Smoothness"), 1f, 1e-4f, "as smooth as the map says");
        T.Check(look.reflectionProbeUsage == ReflectionProbeUsage.BlendProbesAndSkybox, "it reflects the room");
        var mask = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath("Assets/_Project/Art/Axe/Axe_Mask.png");
        T.Check(!mask.sRGBTexture, "a mask is data, not colour");
        T.Check(((UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath("Assets/_Project/Art/Axe/Axe_Normal.jpg")).textureType == UnityEditor.TextureImporterType.NormalMap, "a normal map");
    }

    sealed class Motor : IHapticsBackend
    {
        public readonly System.Collections.Generic.List<HapticPulse> Played = new System.Collections.Generic.List<HapticPulse>();
        public bool LowPower { get; set; }
        public void Prepare() { }
        public void Play(in HapticPulse pulse) => Played.Add(pulse);
        public void Tick(float realDeltaTime) { }
        public void Stop() { }
    }

    [Test]
    static void AR32_YourHandsFeelAChop_AndASnapHarder()
    {
        WoodLog log = Furnish()[0];
        Room.Equip("wooden_axe");
        Room.StandAndAim(log.pieces[0].transform.position + Vector3.up * 0.16f, 0.95f);
        IHapticsBackend before = Haptics.Backend;
        var motor = new Motor();
        try
        {
            Haptics.Backend = motor;
            Room.SwingOnce(1.2f);
            T.Check(motor.Played.Count == 1, $"one buzz a chop: {motor.Played.Count}");
            float chop = motor.Played[0].intensity, seconds = motor.Played[0].seconds;
            T.Near(seconds, 0.04f, 1e-4f, "a solid blow's length");
            Sim.Run(1f);
            motor.Played.Clear();
            FeelSummary(new MeleeHit { broke = true, snappedOff = true, strength = 1f, impulse = 26f, brokenMass = 25f });
            T.Check(motor.Played.Count == 1 && motor.Played[0].intensity > chop && motor.Played[0].seconds > seconds, "a snap is felt harder and longer");
        }
        finally { Haptics.Backend = before; }
    }
}
