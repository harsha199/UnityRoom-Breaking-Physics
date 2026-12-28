using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What a hit did to an item's glue.</summary>
    public enum BreakKind
    {
        /// <summary>No bond broke.</summary>
        None,
        /// <summary>Bonds broke but the item is still one piece.</summary>
        Crack,
        /// <summary>Small bits came off.</summary>
        Chip,
        /// <summary>It came apart into a few big parts.</summary>
        Split,
        /// <summary>It burst into many parts.</summary>
        Shatter
    }

    public struct HitOutcome
    {
        public int bondsBroken;
        /// <summary>The most health (0–1) any one bond lost to this hit, broken or not: where a hairline crack shows.</summary>
        public float worstHealthLoss;
        public int groupsBefore;
        public int groupsAfter;
        public BreakKind kind;
    }

    /// <summary>
    /// The glue solver (spec §6.2): each bond has a capacity; a hit loads nearby bonds, damage adds up,
    /// broken bonds pass part of their load on as a crack, and union-find tells which pieces still hold
    /// together. Pure C#, no allocation per hit.
    /// </summary>
    public sealed class BondSolver
    {
        const int CrackRounds = 3;
        const float MinCrackWeight = 0.1f;
        const float PlaneParallel = 0.7f;       // two faces this parallel (|n·n'|) can be one crack surface
        const float ChipVolumeShare = 0.1f;     // new groups together under this share of the volume: a chip
        const int ShatterNewGroups = 4;         // this many new groups or more: a shatter...
        const float ShatterLargestShare = 0.5f; // ...or when the largest part left holds less than this

        readonly BreakGraph graph;
        readonly GlueParams glue;

        // Bonds: the graph's, then the halves of faces that blade cuts split between two sliced pieces (spec §6.3).
        int bondCount;
        readonly int graphBonds, bondCapacity;
        readonly float[] builtCapacity;
        readonly Vector3[] bondNormal;
        readonly float[] bondArea;

        // Pieces: the graph's, then the halves blade cuts add (spec §6.3). The graph is a shared asset, so this item's own
        // copy of every piece lives here; cuts add pieces into room reserved up front, so a cut never allocates.
        int pieceCount;
        readonly int graphPieces, pieceCapacity;
        readonly Vector3[] pieceCentroid;
        readonly float[] pieceVolume, pieceMassFraction;
        readonly bool[] pieceAnchor;
        readonly int[] pieceDepth;

        // The cut in progress: which pieces it has split (splitIn == cutNumber), each one's other half, and the share
        // of the old piece the lower half took.
        int cutNumber = 1;
        readonly int[] splitIn, otherHalf;
        readonly int[] cutWidest;      // per piece, during a cut: its widest bond the cut would part
        readonly bool[] cutKeepsGlue;  // per piece, during a cut: some bond of it survives the cut
        readonly float[] lowerShare;

        readonly Vector3[] bondCentroid;
        readonly int[] bondA, bondB;
        readonly float[] capacity;
        readonly float[] health;
        readonly bool[] broken;
        readonly int[] brokenInHit;     // which hit broke the bond: cracks run through this hit's breaks, never across older gaps
        int hitNumber;
        readonly float totalCapacity;

        // Neighbours of each bond, flattened: bonds sharing a piece with it, then the bonds beside it in the same
        // crack surface (inPlane: their pieces are glued pairwise and their faces are parallel).
        readonly int[] neighbourStart;
        readonly int[] neighbours;
        readonly bool[] inPlane;

        // Crack-growth scratch.
        readonly int[] frontier, nextFrontier;
        readonly float[] frontierLoad, nextLoad;
        readonly float[] incoming;
        readonly bool[] touchedMark;
        readonly int[] touched;

        readonly UnionFind sets;
        int brokenBonds;
        float brokenCapacity;
        int groupCount;

        // Groups: dense ids 0..groupCount-1, assigned in piece order.
        readonly int[] groupOf, previousGroupOf, rootToGroup;
        readonly float[] groupVolume, largestChildVolume;
        readonly int[] largestChild;
        readonly float totalVolume;
        float volumeScale = 1f;
        readonly List<PieceGroupInfo> pool = new List<PieceGroupInfo>();

        public BondSolver(BreakGraph g, GlueParams glue)
        {
            graph = g;
            this.glue = glue;
            graphPieces = g.pieces == null ? 0 : g.pieces.Length;
            pieceCount = graphPieces;
            pieceCapacity = graphPieces + SpareFor(graphPieces);
            pieceCentroid = new Vector3[pieceCapacity];
            pieceVolume = new float[pieceCapacity];
            pieceMassFraction = new float[pieceCapacity];
            pieceAnchor = new bool[pieceCapacity];
            pieceDepth = new int[pieceCapacity];
            splitIn = new int[pieceCapacity];
            cutWidest = new int[pieceCapacity];
            cutKeepsGlue = new bool[pieceCapacity];
            otherHalf = new int[pieceCapacity];
            lowerShare = new float[pieceCapacity];
            graphBonds = g.bonds == null ? 0 : g.bonds.Length;
            bondCount = graphBonds;
            bondCapacity = graphBonds + SpareFor(graphBonds);

            bondCentroid = new Vector3[bondCapacity];
            bondNormal = new Vector3[bondCapacity];
            bondArea = new float[bondCapacity];
            bondA = new int[bondCapacity];
            bondB = new int[bondCapacity];
            capacity = new float[bondCapacity];
            builtCapacity = new float[graphBonds];
            health = new float[bondCapacity];
            broken = new bool[bondCapacity];
            brokenInHit = new int[bondCapacity];
            bool itemIsGlass = g.material == RealMaterial.Glass;
            for (int i = 0; i < bondCount; i++)
            {
                BreakGraph.Bond b = g.bonds[i];
                bondCentroid[i] = b.centroid;
                bondA[i] = b.a;
                bondB[i] = b.b;
                float c = glue.strength * b.area;
                if (b.betweenChunks) c *= glue.betweenChunkFactor;
                if (!itemIsGlass && (g.pieces[b.a].material == RealMaterial.Glass || g.pieces[b.b].material == RealMaterial.Glass)) c *= glue.glassBondFactor;
                builtCapacity[i] = c;
                totalCapacity += c;
            }

            // A crack is a surface: from a broken bond it can hop through a shared piece (the bonds touching it), or
            // run sideways through its own surface to a bond whose pieces sit beside this bond's pieces, glued to
            // them, with a face turned the same way. Built once, O(bonds × degree²).
            var plane = new List<int>[bondCount];
            int total = 0;
            for (int i = 0; i < bondCount; i++)
            {
                plane[i] = new List<int>();
                Vector3 n = g.bonds[i].normal;
                var la = g.BondsOf(bondA[i]);
                var lb = g.BondsOf(bondB[i]);
                for (int ka = 0; ka < la.Count; ka++)
                {
                    int a2 = Other(la[ka], bondA[i]);
                    if (a2 == bondB[i]) continue;
                    for (int kb = 0; kb < lb.Count; kb++)
                    {
                        int b2 = Other(lb[kb], bondB[i]);
                        if (b2 == bondA[i] || b2 == a2) continue;
                        int j = BondBetween(g, a2, b2);
                        if (j < 0 || j == i || plane[i].Contains(j)) continue;
                        if (Mathf.Abs(Vector3.Dot(n.normalized, g.bonds[j].normal.normalized)) < PlaneParallel) continue;
                        plane[i].Add(j);
                    }
                }
                total += la.Count - 1 + lb.Count - 1 + plane[i].Count;
            }
            neighbourStart = new int[bondCapacity + 1];
            neighbours = new int[total];
            inPlane = new bool[total];
            for (int i = 0, w = 0; i < bondCount; i++)
            {
                neighbourStart[i] = w;
                var la = g.BondsOf(bondA[i]);
                for (int k = 0; k < la.Count; k++) if (la[k] != i) neighbours[w++] = la[k];
                var lb = g.BondsOf(bondB[i]);
                for (int k = 0; k < lb.Count; k++) if (lb[k] != i) neighbours[w++] = lb[k];
                for (int k = 0; k < plane[i].Count; k++) { inPlane[w] = true; neighbours[w++] = plane[i][k]; }
            }
            // Bonds cuts add have no crack neighbours: a crack stops at a cut face's glue.
            for (int i = bondCount; i <= bondCapacity; i++) neighbourStart[i] = total;

            frontier = new int[bondCapacity];
            nextFrontier = new int[bondCapacity];
            frontierLoad = new float[bondCapacity];
            nextLoad = new float[bondCapacity];
            incoming = new float[bondCapacity];
            touchedMark = new bool[bondCapacity];
            touched = new int[bondCapacity];
            sets = new UnionFind(pieceCapacity);
            groupOf = new int[pieceCapacity];
            previousGroupOf = new int[pieceCapacity];
            rootToGroup = new int[pieceCapacity];
            groupVolume = new float[pieceCapacity];
            largestChildVolume = new float[pieceCapacity];
            largestChild = new int[pieceCapacity];
            for (int i = 0; i < graphPieces; i++) totalVolume += g.pieces[i].volume;
            Reset();
        }

        /// <summary>Room for what blade cuts add: two more per piece (or bond), and a few for items with very few.</summary>
        static int SpareFor(int count) => 2 * count + 16;

        public BreakGraph Graph => graph;
        public GlueParams Glue => glue;
        public int BrokenBonds => brokenBonds;
        public int GroupCount => groupCount;

        /// <summary>The group a piece is in now (0..GroupCount-1). Ids are reassigned whenever a bond breaks.</summary>
        public int GroupOf(int piece) => groupOf[piece];

        /// <summary>Pieces now: the graph's, plus the halves blade cuts have added.</summary>
        public int PieceCount => pieceCount;

        /// <summary>How many more pieces cuts can still add.</summary>
        public int SparePieces => pieceCapacity - pieceCount;

        /// <summary>A piece's centroid (item space).</summary>
        public Vector3 PieceCentroid(int piece) => pieceCentroid[piece];

        /// <summary>A piece's volume (m³).</summary>
        public float PieceVolume(int piece) => pieceVolume[piece];

        /// <summary>A piece's share of the item's mass.</summary>
        public float PieceMassFraction(int piece) => pieceMassFraction[piece];

        /// <summary>How many cuts the piece's lineage has been through (0 = as built).</summary>
        public int PieceDepth(int piece) => pieceDepth[piece];

        /// <summary>
        /// How much of the item's glue is used up: each bond counts by the health it has lost, weighted by its
        /// capacity (0 = pristine, 1 = every bond gone). Repeated taps that crack but don't break show here.
        /// </summary>
        public float Damage01
        {
            get
            {
                if (bondCount == 0) return 0f;
                bool weighted = totalCapacity > 0f && !float.IsInfinity(totalCapacity);
                float lost = 0f, total = 0f;
                for (int i = 0; i < bondCount; i++)
                {
                    float w = weighted ? capacity[i] : 1f;
                    lost += w * (1f - Mathf.Clamp01(health[i]));
                    total += w;
                }
                return total > 0f ? lost / total : 0f;
            }
        }

        public float Capacity(int bond) => capacity[bond];
        /// <summary>The material (m³) that takes the blows: the pieces' volume unless <see cref="SetMaterialVolume"/> said otherwise.</summary>
        public float MaterialVolume => totalVolume * volumeScale;

        /// <summary>
        /// The share of the pieces' shape that is material (at most 1): a closed jug or a bin is mostly air inside.
        /// A cut through a thin-walled thing parts about this share of the shape's section.
        /// </summary>
        public float MaterialShare => Mathf.Min(1f, volumeScale);

        /// <summary>
        /// The item's real material volume (m³), its mass ÷ density: a stand-in shape (a solid box for a hollow bottle)
        /// then takes a blow as the real thing would (test N29). Scales every piece's volume alike.
        /// </summary>
        public void SetMaterialVolume(float volume)
            => volumeScale = volume > 0f && totalVolume > 0f && !float.IsInfinity(volume) ? volume / totalVolume : 1f;

        /// <summary>The bond's glued face (m²).</summary>
        public float Area(int bond) => bondArea[bond];

        /// <summary>
        /// The stress (N·s/m²) one N·s at <paramref name="localPoint"/> puts on a bond right there, with the material's λ.
        /// </summary>
        public float StressPerImpulse(Vector3 localPoint, float contactRadius, int onlyGroup = -1)
            => StressPerImpulseOver(localPoint, glue.falloff, glue.falloff * glue.falloff + contactRadius * contactRadius, onlyGroup);

        /// <summary>
        /// A hit is a stress on the material around it: the impulse over the material it has to move through there,
        /// V_w / λ, with V_w the piece volume weighted by the hit's falloff (a wider contact takes in more of it) and λ
        /// the material's reach. Each bond takes that stress over its own face, so how finely an item was cut doesn't
        /// change how hard it is (test N26).
        /// </summary>
        float StressPerImpulseOver(Vector3 localPoint, float reach, float spread, int onlyGroup, bool soft = false)
        {
            if (!(spread > 0f)) spread = 1e-12f;
            float near = 0f, struck = 0f, nearest = float.PositiveInfinity;
            for (int p = 0; p < pieceCount; p++)
            {
                if (onlyGroup >= 0 && groupOf[p] != onlyGroup) continue;
                float distance = (pieceCentroid[p] - localPoint).magnitude;
                near += pieceVolume[p] * Mathf.Exp(-distance * distance / spread);
                float outside = distance - Mathf.Pow(0.2387f * pieceVolume[p], 1f / 3f); // a sphere of its volume
                if (outside < nearest) { nearest = outside; struck = pieceVolume[p]; }
            }
            // A blow can land far from the middle of every big piece, and almost no material then counts as taking it,
            // so the stress has no upper limit. A hard blow may have that: it takes the whole item apart. A soft one
            // counts the piece it lands on as if its middle were one reach away, and only chips it (test BB01).
            if (soft) near = Mathf.Max(near, struck * 0.368f);
            return (reach > 0f ? reach : Mathf.Sqrt(spread)) / Mathf.Max(near * volumeScale, 1e-12f);
        }
        public float Health(int bond) => health[bond];
        public bool IsBroken(int bond) => broken[bond];

        /// <summary>Every bond whole again, and every piece back as built (the halves cuts added are gone).</summary>
        public void Reset()
        {
            pieceCount = graphPieces;
            for (int i = 0; i < graphPieces; i++)
            {
                BreakGraph.Piece piece = graph.pieces[i];
                pieceCentroid[i] = piece.centroid;
                pieceVolume[i] = piece.volume;
                pieceMassFraction[i] = piece.massFraction;
                pieceAnchor[i] = piece.anchor;
                pieceDepth[i] = 0;
            }
            for (int i = 0; i < pieceCapacity; i++) splitIn[i] = 0;
            cutNumber = 1;
            bondCount = graphBonds;
            for (int i = 0; i < graphBonds; i++)
            {
                BreakGraph.Bond b = graph.bonds[i];
                bondA[i] = b.a;
                bondB[i] = b.b;
                bondCentroid[i] = b.centroid;
                bondNormal[i] = b.normal.normalized;
                bondArea[i] = b.area;
                capacity[i] = builtCapacity[i];
            }
            for (int i = 0; i < bondCount; i++) { health[i] = 1f; broken[i] = false; brokenInHit[i] = 0; incoming[i] = 0f; touchedMark[i] = false; }
            hitNumber = 0;
            brokenBonds = 0;
            brokenCapacity = 0f;
            RebuildGroups();
        }

        /// <summary>
        /// A hit at <paramref name="localPoint"/> (item space, metres) with impulse <paramref name="impulse"/> (N·s)
        /// over a contact of radius <paramref name="contactRadius"/> (m).
        /// </summary>
        public HitOutcome ApplyHit(Vector3 localPoint, float impulse, float contactRadius) => ApplyHit(localPoint, impulse, contactRadius, -1);

        /// <summary>
        /// As <see cref="ApplyHit(Vector3, float, float)"/>, but only the bonds of group <paramref name="onlyGroup"/>
        /// take the load (-1 = every group). A hit on a part that has flown off must not load bonds that would sit
        /// near the hit point in the item's frame but are now somewhere else in the room.
        /// </summary>
        public HitOutcome ApplyHit(Vector3 localPoint, float impulse, float contactRadius, int onlyGroup)
            => ApplyHit(localPoint, impulse, contactRadius, onlyGroup, glue.falloff);

        /// <summary>
        /// As <see cref="ApplyHit(Vector3, float, float, int)"/>, with the load reaching <paramref name="falloff"/> (m)
        /// instead of the material's λ: a blade's edge concentrates the load along its line (spec §6.3).
        /// </summary>
        /// <param name="wear">A heavy blow's wear (0 = none): the share of its health every joint of the struck piece
        /// loses, whatever the stress on it, so repeated blows knock a part free (test AN01).</param>
        /// <param name="wearInner">The share of <paramref name="wear"/> that bonds inside a chunk take: under 1, joints give first.</param>
        public HitOutcome ApplyHit(Vector3 localPoint, float impulse, float contactRadius, int onlyGroup, float falloff,
            float wear = 0f, float wearInner = 1f, bool soft = false)
        {
            var outcome = new HitOutcome { groupsBefore = groupCount, groupsAfter = groupCount };
            if (!(impulse > 0f) || bondCount == 0) return outcome;

            float lambda2 = falloff * falloff;
            float spread = lambda2 + contactRadius * contactRadius;
            if (!(spread > 0f)) spread = 1e-12f;

            float peak = impulse * StressPerImpulseOver(localPoint, falloff, spread, onlyGroup, soft);

            int brokenBefore = brokenBonds;
            hitNumber++;
            worstLoss = 0f;
            int count = 0;
            for (int i = 0; i < bondCount; i++)
            {
                if (onlyGroup >= 0 && groupOf[bondA[i]] != onlyGroup) continue;
                float stress = peak * Mathf.Exp(-(bondCentroid[i] - localPoint).sqrMagnitude / spread);
                if (broken[i])
                {
                    // A crack already there: a blow on it gathers at its tips and drives it on into the whole glue
                    // around it, the way a cracked pane gives way to a tap that a sound one shrugs off.
                    if (stress * bondArea[i] >= glue.noEffectFraction * capacity[i]) { frontier[count] = i; frontierLoad[count] = stress; count++; }
                    continue;
                }
                if (Load(i, stress, out float left)) { frontier[count] = i; frontierLoad[count] = left; count++; }
            }

            for (int round = 0; round < CrackRounds && count > 0 && glue.crackShare > 0f; round++)
                count = GrowCracks(localPoint, count);

            if (wear > 0f) Wear(localPoint, onlyGroup, wear, wearInner);

            outcome.bondsBroken = brokenBonds - brokenBefore;
            outcome.worstHealthLoss = worstLoss;
            if (outcome.bondsBroken > 0) RebuildGroups();
            outcome.groupsAfter = groupCount;
            outcome.kind = Classify(outcome);
            return outcome;
        }

        float worstLoss; // the hit in progress: the most health one bond has lost to it

        const float WornOut = 1e-3f; // health this low is gone (three blows of a third each must add up to one)

        /// <summary>
        /// The struck piece's own bonds lose health. The stress of a blow fades within centimetres on wood and metal,
        /// while a big item's bonds are farther apart than that: without this no number of blows would ever add up.
        /// The struck piece is the one the point is in or nearest: by centroid, less the piece's own radius.
        /// </summary>
        void Wear(Vector3 localPoint, int onlyGroup, float wear, float wearInner)
        {
            int struck = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i]) continue; // only a piece still held by something
                if (onlyGroup >= 0 && groupOf[bondA[i]] != onlyGroup) continue;
                for (int end = 0; end < 2; end++)
                {
                    int p = end == 0 ? bondA[i] : bondB[i];
                    float radius = Mathf.Pow(0.2387f * pieceVolume[p], 1f / 3f); // a sphere of its volume
                    float d = (pieceCentroid[p] - localPoint).magnitude - radius;
                    if (d < nearest) { nearest = d; struck = p; }
                }
            }
            if (struck < 0) return;

            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i] || (bondA[i] != struck && bondB[i] != struck)) continue;
                bool joint = i < graphBonds && graph.bonds[i].betweenChunks;
                float loss = Mathf.Min(joint ? wear : wear * wearInner, health[i]);
                if (loss > worstLoss) worstLoss = loss;
                health[i] -= loss;
                if (health[i] > WornOut) continue;
                health[i] = 0f;
                broken[i] = true;
                brokenInHit[i] = hitNumber;
                brokenBonds++;
                brokenCapacity += capacity[i];
            }
        }

        /// <summary>
        /// A hole: the pieces of group <paramref name="onlyGroup"/> (-1 = any) within <paramref name="radius"/> of the
        /// point, and the nearest one whatever its distance, lose every bond. Anchored pieces stay (laminated glass stays
        /// in its frame).
        /// </summary>
        public HitOutcome BreakAround(Vector3 localPoint, float radius, int onlyGroup = -1)
        {
            var outcome = new HitOutcome { groupsBefore = groupCount, groupsAfter = groupCount };
            int nearest = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i] || (onlyGroup >= 0 && groupOf[bondA[i]] != onlyGroup)) continue;
                for (int end = 0; end < 2; end++)
                {
                    int p = end == 0 ? bondA[i] : bondB[i];
                    float d = (pieceCentroid[p] - localPoint).sqrMagnitude;
                    if (!pieceAnchor[p] && d < best) { best = d; nearest = p; }
                }
            }
            if (nearest < 0) return outcome;

            hitNumber++;
            int before = brokenBonds;
            float r2 = radius * radius;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i] || (onlyGroup >= 0 && groupOf[bondA[i]] != onlyGroup)) continue;
                if (!InHole(bondA[i], nearest, localPoint, r2) && !InHole(bondB[i], nearest, localPoint, r2)) continue;
                health[i] = 0f;
                broken[i] = true;
                brokenInHit[i] = hitNumber;
                brokenBonds++;
                brokenCapacity += capacity[i];
            }
            outcome.bondsBroken = brokenBonds - before;
            if (outcome.bondsBroken > 0) RebuildGroups();
            outcome.groupsAfter = groupCount;
            outcome.kind = Classify(outcome);
            return outcome;
        }

        bool InHole(int piece, int nearest, Vector3 point, float radiusSquared)
            => piece == nearest || (!pieceAnchor[piece] && (pieceCentroid[piece] - point).sqrMagnitude <= radiusSquared);

        /// <summary>Every bond breaks at once (Breakable.Break: explosions, scripted events).</summary>
        public HitOutcome BreakAll()
        {
            var outcome = new HitOutcome { groupsBefore = groupCount };
            hitNumber++;
            int before = brokenBonds;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i]) continue;
                health[i] = 0f;
                broken[i] = true;
                brokenInHit[i] = hitNumber;
                brokenBonds++;
                brokenCapacity += capacity[i];
            }
            outcome.bondsBroken = brokenBonds - before;
            if (outcome.bondsBroken > 0) RebuildGroups();
            outcome.groupsAfter = groupCount;
            outcome.kind = Classify(outcome);
            return outcome;
        }

        /// <summary>Steps 3 and 4: the floor, then damage. True when the bond broke.</summary>
        /// <summary>A stress (N·s/m²) on one bond's face; true if it broke.</summary>
        /// <remarks>
        /// <paramref name="left"/> is the stress still driving the crack once this bond has broken. With crack arrest
        /// (GlueParams.crackArrest) what it took to break it is spent there and the crack runs on with what is left
        /// over (Griffith): a blow just over the limit cracks a bond and stops, a hard one runs on. Without it the
        /// whole stress runs on, which is right for a small item and all-or-nothing for a wide plate.
        /// </remarks>
        bool Load(int bond, float stress, out float left)
        {
            left = 0f;
            float cap = capacity[bond];
            float load = stress * bondArea[bond];
            if (!(load >= glue.noEffectFraction * cap)) return false;
            float had = health[bond];
            float loss = Mathf.Min(load / cap, had);
            if (loss > worstLoss) worstLoss = loss;
            health[bond] -= load / cap;
            if (health[bond] > 0f) return false;
            left = stress * Mathf.Clamp01(1f - glue.crackArrest * had * cap / load);
            broken[bond] = true;
            brokenInHit[bond] = hitNumber;
            brokenBonds++;
            brokenCapacity += cap;
            return true;
        }

        /// <summary>One round of crack growth from the bonds in <see cref="frontier"/>; returns the next frontier's size.</summary>
        int GrowCracks(Vector3 hitPoint, int count)
        {
            int touchedCount = 0;
            for (int f = 0; f < count; f++)
            {
                int b = frontier[f];
                Vector3 c = bondCentroid[b];
                Vector3 u = (c - hitPoint).normalized;
                // The best-aligned neighbour takes the full crack share; the rest take less by alignment.
                // (Dividing by the sum instead would thin the crack with every extra neighbour, so finely cut
                // items — 10–20 neighbours a bond — would never crack at all.)
                float best = 0f;
                for (int n = neighbourStart[b]; n < neighbourStart[b + 1]; n++)
                {
                    int nb = neighbours[n];
                    if (Open(nb)) best = Mathf.Max(best, Weight(u, c, n));
                }
                if (!(best > 0f)) continue;
                float share = glue.crackShare * frontierLoad[f] / best;
                for (int n = neighbourStart[b]; n < neighbourStart[b + 1]; n++)
                {
                    int nb = neighbours[n];
                    if (!Open(nb)) continue;
                    incoming[nb] += share * Weight(u, c, n);
                    if (!touchedMark[nb]) { touchedMark[nb] = true; touched[touchedCount++] = nb; }
                }
            }

            int next = 0;
            for (int t = 0; t < touchedCount; t++)
            {
                int nb = touched[t];
                float load = incoming[nb];
                incoming[nb] = 0f;
                touchedMark[nb] = false;
                // A bond this hit already broke is part of the crack: the load runs on through it.
                float left = load;
                bool runsOn = broken[nb] ? load * bondArea[nb] >= glue.noEffectFraction * capacity[nb] : Load(nb, load, out left);
                if (runsOn && left > 0f) { nextFrontier[next] = nb; nextLoad[next] = left; next++; }
            }
            for (int i = 0; i < next; i++) { frontier[i] = nextFrontier[i]; frontierLoad[i] = nextLoad[i]; }
            return next;
        }

        /// <summary>A crack can run into the bond: it's whole, or this same hit broke it.</summary>
        bool Open(int bond) => !broken[bond] || brokenInHit[bond] == hitNumber;

        /// <summary>
        /// The weight of neighbour entry <paramref name="entry"/>: w = 0.1 + max(0, û·v̂)², so cracks prefer to keep
        /// running away from the hit; a bond beside this one in the same crack surface takes the full 1.1.
        /// </summary>
        float Weight(Vector3 u, Vector3 from, int entry)
        {
            if (inPlane[entry]) return MinCrackWeight + 1f;
            float d = Vector3.Dot(u, (bondCentroid[neighbours[entry]] - from).normalized);
            return d > 0f ? MinCrackWeight + d * d : MinCrackWeight;
        }

        int Other(int bond, int piece) => bondA[bond] == piece ? bondB[bond] : bondA[bond];

        static int BondBetween(BreakGraph g, int a, int b)
        {
            var list = g.BondsOf(a);
            for (int k = 0; k < list.Count; k++)
            {
                BreakGraph.Bond bond = g.bonds[list[k]];
                if ((bond.a == a && bond.b == b) || (bond.a == b && bond.b == a)) return list[k];
            }
            return -1;
        }

        void RebuildGroups()
        {
            sets.Reset(pieceCount);
            for (int i = 0; i < bondCount; i++)
                if (!broken[i]) sets.Union(bondA[i], bondB[i]);
            for (int i = 0; i < pieceCount; i++) { previousGroupOf[i] = groupOf[i]; rootToGroup[i] = -1; groupVolume[i] = 0f; }
            int groups = 0;
            for (int i = 0; i < pieceCount; i++)
            {
                int root = sets.Find(i);
                if (rootToGroup[root] < 0) rootToGroup[root] = groups++;
                groupOf[i] = rootToGroup[root];
                groupVolume[groupOf[i]] += pieceVolume[i];
            }
            groupCount = groups;
        }

        /// <summary>
        /// Which kind of break this hit made, checking in order: None, Crack, Chip, Shatter, Split.
        /// Groups only ever split, so each group before the hit lives on as its largest part; the other parts are new.
        /// </summary>
        BreakKind Classify(HitOutcome o)
        {
            if (o.bondsBroken == 0) return BreakKind.None;
            if (o.groupsAfter == o.groupsBefore) return BreakKind.Crack;

            for (int g = 0; g < o.groupsBefore; g++) { largestChild[g] = -1; largestChildVolume[g] = -1f; }
            float largest = 0f;
            for (int i = 0; i < pieceCount; i++)
            {
                int g = groupOf[i], parent = previousGroupOf[i];
                if (largestChild[parent] == g) continue;
                if (groupVolume[g] > largestChildVolume[parent]) { largestChild[parent] = g; largestChildVolume[parent] = groupVolume[g]; }
            }
            float kept = 0f;
            for (int g = 0; g < o.groupsBefore; g++)
                if (largestChild[g] >= 0) kept += largestChildVolume[g];
            for (int g = 0; g < groupCount; g++) largest = Mathf.Max(largest, groupVolume[g]);

            float newVolume = totalVolume - kept;
            int newGroups = o.groupsAfter - o.groupsBefore;
            if (newVolume < ChipVolumeShare * totalVolume) return BreakKind.Chip;
            if (newGroups >= ShatterNewGroups || largest < ShatterLargestShare * totalVolume) return BreakKind.Shatter;
            return BreakKind.Split;
        }

        // ---------------- Blade cuts (spec §6.3) ----------------

        /// <summary>
        /// Splits <paramref name="piece"/> in two along a plane (item space). The piece keeps the half on the side the
        /// normal points to; a new piece (the returned index) takes the other, with <paramref name="belowShare"/> of the
        /// volume and mass. Each of the piece's bonds goes with the half its centroid is on; the anchor stays with the half
        /// that holds the piece's old centroid. -1 when there's no room left for another piece.
        /// </summary>
        public int SplitPiece(int piece, Vector3 localPoint, Vector3 localNormal, float belowShare, Vector3 aboveCentroid, Vector3 belowCentroid)
        {
            if (pieceCount >= pieceCapacity || piece < 0 || piece >= pieceCount) return -1;
            belowShare = Mathf.Clamp01(belowShare);
            int twin = pieceCount++;
            bool anchorBelow = Vector3.Dot(pieceCentroid[piece] - localPoint, localNormal) < 0f;
            pieceVolume[twin] = pieceVolume[piece] * belowShare;
            pieceVolume[piece] -= pieceVolume[twin];
            pieceMassFraction[twin] = pieceMassFraction[piece] * belowShare;
            pieceMassFraction[piece] -= pieceMassFraction[twin];
            pieceCentroid[twin] = belowCentroid;
            pieceCentroid[piece] = aboveCentroid;
            pieceAnchor[twin] = pieceAnchor[piece] && anchorBelow;
            pieceAnchor[piece] = pieceAnchor[piece] && !anchorBelow;
            pieceDepth[piece]++;
            pieceDepth[twin] = pieceDepth[piece];
            splitIn[piece] = splitIn[twin] = cutNumber;
            otherHalf[piece] = twin;
            otherHalf[twin] = piece;
            lowerShare[piece] = lowerShare[twin] = belowShare;
            groupOf[twin] = groupOf[piece];
            previousGroupOf[twin] = groupOf[piece];
            for (int i = 0; i < bondCount; i++)
            {
                if (bondA[i] != piece && bondB[i] != piece) continue;
                if (Vector3.Dot(bondCentroid[i] - localPoint, localNormal) >= 0f) continue;
                if (bondA[i] == piece) bondA[i] = twin;
                else bondB[i] = twin;
            }
            return twin;
        }

        /// <summary>A cut through the whole item: <see cref="CutBonds(Vector3, Vector3, int)"/> with every group.</summary>
        public int CutBonds(Vector3 localPoint, Vector3 localNormal) => CutBonds(localPoint, localNormal, -1);

        /// <summary>
        /// Removes every whole bond of group <paramref name="onlyGroup"/> (-1 = every group) whose two pieces' centroids
        /// lie on opposite sides of the plane (item space): the blade went through that part, so that is the cut's
        /// footprint. Groups are recomputed. Returns how many bonds went.
        /// </summary>
        public int CutBonds(Vector3 localPoint, Vector3 localNormal, int onlyGroup) => CutBonds(localPoint, localNormal, onlyGroup, null);

        /// <summary>
        /// As above, but only bonds with both pieces in <paramref name="region"/> (from <see cref="CutRegion"/>, plus the
        /// halves this cut made): the blade parts the section it went into, not every place its plane would cross.
        /// </summary>
        public int CutBonds(Vector3 localPoint, Vector3 localNormal, int onlyGroup, bool[] region)
        {
            SplitCutFaces(localPoint, localNormal);
            hitNumber++;
            int before = brokenBonds;
            // A small piece (under 2% of the item, like a stem the plane grazes) that the cut would leave with no glue
            // at all stays glued by its widest bond: no cut leaves a part that small (spec §6.3).
            for (int i = 0; i < pieceCount; i++) { cutWidest[i] = -1; cutKeepsGlue[i] = false; }
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i]) continue;
                int a = bondA[i], b = bondB[i];
                if (!Parts(i, localPoint, localNormal, onlyGroup, region)) { cutKeepsGlue[a] = cutKeepsGlue[b] = true; continue; }
                if (cutWidest[a] < 0 || bondArea[i] > bondArea[cutWidest[a]]) cutWidest[a] = i;
                if (cutWidest[b] < 0 || bondArea[i] > bondArea[cutWidest[b]]) cutWidest[b] = i;
            }
            float small = MinCutPartShare * totalVolume;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i] || !Parts(i, localPoint, localNormal, onlyGroup, region)) continue;
                int a = bondA[i], b = bondB[i];
                if ((!cutKeepsGlue[a] && cutWidest[a] == i && pieceVolume[a] < small) ||
                    (!cutKeepsGlue[b] && cutWidest[b] == i && pieceVolume[b] < small)) continue;
                health[i] = 0f;
                broken[i] = true;
                brokenInHit[i] = hitNumber;
                brokenBonds++;
                brokenCapacity += capacity[i];
            }
            RebuildGroups();
            cutNumber++;
            return brokenBonds - before;
        }

        /// <summary>A cut's smallest part, as a share of the item's volume (spec §6.3: each half at least 2%).</summary>
        public const float MinCutPartShare = 0.02f;

        /// <summary>Would the cut part bond <paramref name="i"/>: in scope, its pieces' centroids on opposite sides of the plane.</summary>
        bool Parts(int i, Vector3 localPoint, Vector3 localNormal, int onlyGroup, bool[] region)
        {
            if (onlyGroup >= 0 && groupOf[bondA[i]] != onlyGroup) return false;
            if (region != null && !(region[bondA[i]] && region[bondB[i]])) return false;
            float a = Vector3.Dot(pieceCentroid[bondA[i]] - localPoint, localNormal);
            float b = Vector3.Dot(pieceCentroid[bondB[i]] - localPoint, localNormal);
            return (a >= 0f) != (b >= 0f);
        }

        /// <summary>
        /// Where the plane crosses a face glued between two pieces this cut split, each pair of halves keeps its share of
        /// that face: the bond stays with the halves its centroid is with, and a new bond glues the other two, taking the
        /// lower halves' share (or the upper's) of the area and capacity, at the same health. Without it, one slab of
        /// halves would come out with no glue between its own pieces. No room for another bond: that half-face goes.
        /// </summary>
        void SplitCutFaces(Vector3 localPoint, Vector3 localNormal)
        {
            int existing = bondCount;
            for (int i = 0; i < existing; i++)
            {
                if (broken[i]) continue;
                int a = bondA[i], b = bondB[i];
                if (splitIn[a] != cutNumber || splitIn[b] != cutNumber) continue;
                if (Mathf.Abs(Vector3.Dot(bondNormal[i], localNormal)) > 0.99f) continue; // a face parallel to the cut isn't crossed by it
                if (bondCount >= bondCapacity) break;
                bool above = Vector3.Dot(bondCentroid[i] - localPoint, localNormal) >= 0f;
                float lower = 0.5f * (lowerShare[a] + lowerShare[b]);
                float share = above ? lower : 1f - lower; // the other halves' part of the face
                int j = bondCount++;
                bondA[j] = otherHalf[a];
                bondB[j] = otherHalf[b];
                bondNormal[j] = bondNormal[i];
                bondArea[j] = bondArea[i] * share;
                bondArea[i] -= bondArea[j];
                capacity[j] = capacity[i] * share;
                capacity[i] -= capacity[j];
                health[j] = health[i];
                broken[j] = false;
                brokenInHit[j] = 0;
                incoming[j] = 0f;
                touchedMark[j] = false;
                bondCentroid[j] = 0.5f * (pieceCentroid[bondA[j]] + pieceCentroid[bondB[j]]);
                bondCentroid[i] = 0.5f * (pieceCentroid[a] + pieceCentroid[b]);
            }
        }

        /// <summary>
        /// The part of a cut's plane (item space) the blade actually goes into: <paramref name="seed"/> (the piece it
        /// strikes) and every piece joined to it across the plane, through a bond between two pieces the plane crosses
        /// (<paramref name="crossed"/>) or a glued face the plane runs along (its pieces on either side, the face within
        /// its own size of the plane). Elsewhere the plane may cross other parts, like a chair's other legs: separate
        /// sections the blade never reaches in this swing. Marks <paramref name="region"/> (at least PieceCount long).
        /// Each pass is one sweep of the bonds; passes stop when the region stops growing, at most its width in pieces.
        /// </summary>
        public void CutRegion(Vector3 localPoint, Vector3 localNormal, int onlyGroup, bool[] crossed, int seed, bool[] region)
        {
            for (int i = 0; i < pieceCount; i++) region[i] = false;
            if (seed < 0 || seed >= pieceCount) return;
            region[seed] = true;
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int i = 0; i < bondCount; i++)
                {
                    if (broken[i]) continue;
                    int a = bondA[i], b = bondB[i];
                    if (region[a] == region[b]) continue;
                    if (onlyGroup >= 0 && groupOf[a] != onlyGroup) continue;
                    if (!(crossed[a] && crossed[b]) && !FaceOnPlane(i, localPoint, localNormal)) continue;
                    region[a] = region[b] = true;
                    grew = true;
                }
            }
        }

        /// <summary>The plane runs along this glued face: its pieces lie on either side, and the face is within its own size of it.</summary>
        bool FaceOnPlane(int bond, Vector3 localPoint, Vector3 localNormal)
        {
            float da = Vector3.Dot(pieceCentroid[bondA[bond]] - localPoint, localNormal);
            float db = Vector3.Dot(pieceCentroid[bondB[bond]] - localPoint, localNormal);
            if ((da >= 0f) == (db >= 0f)) return false;
            return Mathf.Abs(Vector3.Dot(bondCentroid[bond] - localPoint, localNormal)) <= Mathf.Sqrt(bondArea[bond]);
        }

        /// <summary>
        /// The area (m²) of the glued faces a cut would part between pieces it doesn't slice: whole bonds of the group whose
        /// pieces' centroids lie on opposite sides of the plane, each counted by how squarely the plane meets it.
        /// <paramref name="sliced"/> marks the pieces being sliced (their own section is measured from their meshes).
        /// </summary>
        public float GluedSection(Vector3 localPoint, Vector3 localNormal, int onlyGroup, bool[] sliced) => GluedSection(localPoint, localNormal, onlyGroup, sliced, null);

        /// <summary>As above, counting only bonds with both pieces in <paramref name="region"/> (see <see cref="CutRegion"/>).</summary>
        public float GluedSection(Vector3 localPoint, Vector3 localNormal, int onlyGroup, bool[] sliced, bool[] region)
        {
            float area = 0f;
            for (int i = 0; i < bondCount; i++)
            {
                if (broken[i]) continue;
                int a = bondA[i], b = bondB[i];
                if (onlyGroup >= 0 && groupOf[a] != onlyGroup) continue;
                if (region != null && !(region[a] && region[b])) continue;
                if (sliced != null && (sliced[a] || sliced[b])) continue;
                float da = Vector3.Dot(pieceCentroid[a] - localPoint, localNormal);
                float db = Vector3.Dot(pieceCentroid[b] - localPoint, localNormal);
                if ((da >= 0f) == (db >= 0f)) continue;
                area += bondArea[i] * Mathf.Abs(Vector3.Dot(bondNormal[i], localNormal));
            }
            return area;
        }

        /// <summary>
        /// The share of a weapon hit's momentum that group <paramref name="group"/> takes (spec §6.2.6):
        /// Σ over its pieces of f·m, with f = k·exp(−d²/(λ²+r²)). Over all groups the shares add up to at most 1.
        /// </summary>
        public float GroupShare(int group, Vector3 localPoint, float contactRadius)
        {
            float lambda2 = glue.falloff * glue.falloff;
            float spread = lambda2 + contactRadius * contactRadius;
            if (!(spread > 0f)) spread = 1e-12f;
            float k = lambda2 > 0f ? lambda2 / spread : 1f;
            float share = 0f;
            for (int i = 0; i < pieceCount; i++)
            {
                if (groupOf[i] != group) continue;
                share += pieceMassFraction[i] * k * Mathf.Exp(-(pieceCentroid[i] - localPoint).sqrMagnitude / spread);
            }
            return share;
        }

        /// <summary>
        /// Fills <paramref name="into"/> with one entry per group, heaviest first. The entries are pooled inside the
        /// solver: they stay valid until the next call, and no allocation happens once the pool has grown.
        /// </summary>
        public void CollectGroups(List<PieceGroupInfo> into)
        {
            into.Clear();
            while (pool.Count < groupCount) pool.Add(new PieceGroupInfo(pieceCapacity));
            for (int g = 0; g < groupCount; g++)
            {
                PieceGroupInfo info = pool[g];
                info.id = g;
                info.pieces.Clear();
                info.massFraction = 0f;
                info.volume = 0f;
                info.centroid = Vector3.zero;
                info.anchored = false;
            }
            for (int i = 0; i < pieceCount; i++)
            {
                PieceGroupInfo info = pool[groupOf[i]];
                info.pieces.Add(i);
                info.massFraction += pieceMassFraction[i];
                info.volume += pieceVolume[i];
                info.centroid += pieceCentroid[i] * pieceMassFraction[i];
                info.anchored |= pieceAnchor[i];
            }
            for (int g = 0; g < groupCount; g++)
            {
                PieceGroupInfo info = pool[g];
                if (info.massFraction > 0f) info.centroid /= info.massFraction;
                else
                {
                    // Massless (shouldn't happen once read from a file): fall back to the plain average.
                    for (int k = 0; k < info.pieces.Count; k++) info.centroid += pieceCentroid[info.pieces[k]];
                    info.centroid /= Mathf.Max(1, info.pieces.Count);
                }
                info.dust = info.volume < glue.dustVolume;
                // Insertion sort, heaviest first, ties by id: no delegate, no allocation.
                int at = into.Count;
                into.Add(info);
                while (at > 0 && Heavier(info, into[at - 1])) { into[at] = into[at - 1]; at--; }
                into[at] = info;
            }
        }

        static bool Heavier(PieceGroupInfo a, PieceGroupInfo b)
            => a.massFraction > b.massFraction || (a.massFraction == b.massFraction && a.id < b.id);
    }
}
