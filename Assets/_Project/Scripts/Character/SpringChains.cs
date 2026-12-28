using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The things on her that swing by themselves: the long hair, the hem of the shirt, the sleeves. Each is a chain of bones
    /// pulled back to its resting shape by springs and kept outside solid shapes (head, neck, shoulders, back, thighs). It runs
    /// in the world in small steps of fixed length, so it looks the same at 30 and at 120 frames a second.
    /// </summary>
    public sealed class SpringChains
    {
        sealed class Chain
        {
            public int[] bones;
            public Vector3[] rest;      // the joints and the free end, model space
            public Vector3[] now, was;  // the same in the world
            public Vector3[] hang;      // where they would hang at rest right now, world
            public float[] leash;       // how far (m) from there each may swing
            public float[] length, pull, upright;
            public float drag, carry;
            public int[] solids;
            public float[,] clear;      // how near each joint may come to each solid
            public bool low;
            public bool hair;
        }

        struct Solid
        {
            public int bone;
            public Vector3 a, b;        // at rest, model space
            public Vector3 a0, b0, a1, b1, aNow, bNow; // world: last frame, this frame, this step
        }

        const float Step = 1f / 120f;
        const int MostSteps = 8;
        const int Rounds = 4;
        const float Margin = 0.014f;    // half the thickness of the hair
        const float TopSpeed = 4f;      // m/s: a flick of the mouse must not whip it round her neck
        const float FarthestSwing = 0.17f; // m: the ends never leave where they would hang by more
        const float Grip = 0.06f;       // share of its speed that hair touching her loses, each round of each step

        readonly BodyRig _rig;
        readonly Chain[] _chains;
        readonly Solid[] _solids;
        readonly int _head, _chest;
        Vector3 _rootWas;
        Quaternion _rootTurn = Quaternion.identity, _headWas = Quaternion.identity, _uprightWas = Quaternion.identity;
        Vector3[] _anchorWas;
        float _left;
        bool _started;

        public SpringChains(BodyRig rig, BodyFacts facts)
        {
            _rig = rig;
            _head = rig.Index("Head");
            _chest = rig.Index("UpperChest");
            _solids = new Solid[facts.solids.Length];
            for (int i = 0; i < _solids.Length; i++)
            {
                BodyFacts.Solid s = facts.solids[i];
                _solids[i] = new Solid { bone = rig.Index(s.bone), a = BodyFacts.V(s.a), b = BodyFacts.V(s.b) };
            }
            _chains = new Chain[facts.chains.Length];
            _anchorWas = new Vector3[_chains.Length];
            for (int c = 0; c < _chains.Length; c++) _chains[c] = Make(facts, facts.chains[c]);
        }

        Chain Make(BodyFacts facts, BodyFacts.Chain from)
        {
            int n = from.bones.Length;
            bool hair = from.kind == "hair";
            var chain = new Chain
            {
                bones = new int[n], rest = new Vector3[n + 1], now = new Vector3[n + 1], was = new Vector3[n + 1],
                hang = new Vector3[n + 1], leash = new float[n + 1],
                length = new float[n + 1], pull = new float[n + 1], upright = new float[n + 1],
                drag = hair ? 4.5f : 7f, carry = hair ? 0.80f : 0.85f, low = from.low, hair = hair,
            };
            for (int i = 0; i < n; i++) { chain.bones[i] = _rig.Index(from.bones[i]); chain.rest[i] = _rig.rest[chain.bones[i]]; }
            chain.rest[n] = BodyFacts.V(from.end);
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                chain.length[i] = (chain.rest[i] - chain.rest[i - 1]).magnitude;
                // stiff at the head, a free pendulum at the ends (its own swing, sqrt(g / length), is about 5 per second)
                float w = hair ? Mathf.Lerp(17f, 6.5f, Mathf.Sqrt(t)) : 13f;
                chain.pull[i] = w * w;
                chain.leash[i] = hair ? Mathf.Lerp(0.02f, FarthestSwing, t * t) : 0.035f;
                chain.upright[i] = hair ? Mathf.Clamp01(t * 1.25f - 0.1f) : 0f; // the ends hang down whatever the head does
            }
            int count = 0;
            for (int s = 0; s < facts.solids.Length; s++) if (facts.solids[s].kind == from.kind) count++;
            chain.solids = new int[count];
            chain.clear = new float[count, n + 1];
            count = 0;
            for (int s = 0; s < facts.solids.Length; s++)
            {
                if (facts.solids[s].kind != from.kind) continue;
                chain.solids[count] = s;
                for (int i = 0; i <= n; i++)
                {
                    // never further out than where the hair lies at rest, or it would be pushed off her back standing still
                    float d = (chain.rest[i] - Nearest(_solids[s].a, _solids[s].b, chain.rest[i])).magnitude;
                    chain.clear[count, i] = Mathf.Min(facts.solids[s].radius + (hair ? Margin : 0.004f), d - 0.0005f);
                }
                count++;
            }
            return chain;
        }

        /// <summary>Hangs everything at rest again (the start, a reset, a jump).</summary>
        public void Settle() => _started = false;

        /// <summary>
        /// One frame, after the body's pose is solved. 'root' and 'rootTurn' place the model in the world. The bones' turns are
        /// written into the rig. With 'low' only the chains the light hair hangs on move.
        /// </summary>
        public void Run(float dt, Vector3 root, Quaternion rootTurn, bool low)
        {
            _rootTurn = rootTurn;
            Quaternion head = rootTurn * _rig.turn[_head];
            Vector3 faces = _rig.turn[_chest] * Vector3.forward;
            faces.y = 0f;
            Quaternion upright = rootTurn * (faces.sqrMagnitude > 0.01f ? Quaternion.LookRotation(faces.normalized, Vector3.up) : Quaternion.identity);
            for (int i = 0; i < _solids.Length; i++)
            {
                ref Solid s = ref _solids[i];
                s.a1 = root + rootTurn * _rig.PointOn(s.bone, s.a);
                s.b1 = root + rootTurn * _rig.PointOn(s.bone, s.b);
                if (!_started) { s.a0 = s.a1; s.b0 = s.b1; }
            }
            if (!_started || (root - _rootWas).sqrMagnitude > 0.25f) Start(root, rootTurn, head, upright);

            _left = Mathf.Min(_left + dt, Step * MostSteps);
            int steps = Mathf.FloorToInt(_left / Step + 1e-4f);
            _left -= steps * Step;
            for (int k = 0; k < steps; k++)
            {
                float t0 = (float)k / steps, t1 = (k + 1f) / steps;
                for (int i = 0; i < _solids.Length; i++)
                {
                    ref Solid s = ref _solids[i];
                    s.aNow = Vector3.Lerp(s.a0, s.a1, t1);
                    s.bNow = Vector3.Lerp(s.b0, s.b1, t1);
                }
                Quaternion h = Quaternion.Slerp(_headWas, head, t1), up = Quaternion.Slerp(_uprightWas, upright, t1);
                Vector3 moved = (root - _rootWas) * (t1 - t0);
                for (int c = 0; c < _chains.Length; c++)
                {
                    Chain chain = _chains[c];
                    if (low && !chain.low) continue;
                    Move(chain, Vector3.Lerp(_anchorWas[c], root + rootTurn * _rig.at[chain.bones[0]], t1), h, up, moved);
                }
                for (int c = 0; c < _chains.Length; c++) if (!low || _chains[c].low) Rein(_chains[c]);
                for (int k0 = 0; k0 < Rounds; k0++)
                {
                    for (int c = 0; c < _chains.Length; c++) if (!low || _chains[c].low) Tie(_chains[c]);
                    KeepTogether(low);
                    for (int c = 0; c < _chains.Length; c++) if (!low || _chains[c].low) KeepOut(_chains[c]);
                }
                // out of the neck may be into a shoulder: once more, so what is drawn is outside both
                for (int c = 0; c < _chains.Length; c++) if (!low || _chains[c].low) { KeepOut(_chains[c]); KeepOut(_chains[c]); }
            }
            if (steps > 0)
            {
                for (int i = 0; i < _solids.Length; i++) { _solids[i].a0 = _solids[i].a1; _solids[i].b0 = _solids[i].b1; }
                for (int c = 0; c < _chains.Length; c++) _anchorWas[c] = root + rootTurn * _rig.at[_chains[c].bones[0]];
                _rootWas = root;
                _headWas = head;
                _uprightWas = upright;
            }
            Quaternion toModel = Quaternion.Inverse(rootTurn);
            for (int c = 0; c < _chains.Length; c++)
                if (!low || _chains[c].low) Write(_chains[c], toModel);
        }

        void Start(Vector3 root, Quaternion rootTurn, Quaternion head, Quaternion upright)
        {
            _started = true;
            _left = 0f;
            _rootWas = root;
            _headWas = head;
            _uprightWas = upright;
            for (int i = 0; i < _solids.Length; i++) { _solids[i].a0 = _solids[i].a1; _solids[i].b0 = _solids[i].b1; }
            for (int c = 0; c < _chains.Length; c++)
            {
                Chain chain = _chains[c];
                _anchorWas[c] = root + rootTurn * _rig.at[chain.bones[0]];
                Vector3 at = _anchorWas[c];
                chain.now[0] = chain.was[0] = at;
                for (int i = 1; i < chain.now.Length; i++)
                {
                    at += Target(chain, i, head, upright);
                    chain.now[i] = chain.was[i] = at;
                }
            }
        }

        /// <summary>From one joint to the next, as the resting shape would have it.</summary>
        Vector3 Target(Chain chain, int i, Quaternion head, Quaternion upright)
        {
            Vector3 way = chain.rest[i] - chain.rest[i - 1];
            if (!chain.hair) return _rootTurn * (_rig.turn[_rig.parent[chain.bones[0]]] * way);
            Vector3 a = head * way, b = upright * way;
            Vector3 mix = Vector3.Lerp(a, b, chain.upright[i]);
            return mix.sqrMagnitude > 1e-10f ? mix.normalized * chain.length[i] : b;
        }

        /// <summary>One step of free movement: part of her own walking, what it was doing, and the pull back to its resting shape.</summary>
        void Move(Chain chain, Vector3 anchor, Quaternion head, Quaternion upright, Vector3 moved)
        {
            float keep = Mathf.Exp(-chain.drag * Step), most = TopSpeed * Step;
            chain.was[0] = chain.now[0];
            chain.now[0] = chain.hang[0] = anchor;
            for (int i = 1; i < chain.now.Length; i++)
            {
                // part of her own walking is taken along, or a start from standing would blow the hair flat
                Vector3 now = chain.now[i] + moved * chain.carry, was = chain.was[i] + moved * chain.carry;
                Vector3 go = Vector3.ClampMagnitude((now - was) * keep, most);
                Vector3 way = Target(chain, i, head, upright), want = chain.now[i - 1] + way;
                chain.hang[i] = chain.hang[i - 1] + way;
                chain.was[i] = now;
                chain.now[i] = now + go + (want - now) * Mathf.Min(1f, chain.pull[i] * Step * Step);
            }
        }

        /// <summary>
        /// Slows what swings far out, softly from half way, so a start, a stop or a flick of the mouse lifts the hair but never
        /// throws it over her shoulders.
        /// </summary>
        static void Rein(Chain chain)
        {
            for (int i = 1; i < chain.now.Length; i++)
            {
                Vector3 off = chain.now[i] - chain.hang[i];
                float d = off.magnitude, soft = chain.leash[i] * 0.5f;
                if (d <= soft) continue;
                float to = soft + soft * (1f - Mathf.Exp(-(d - soft) / soft));
                chain.now[i] = chain.hang[i] + off * (to / d);
            }
        }

        /// <summary>Keeps the links their length. Each gives and takes: moving only the lower joint would feed the swing until it whips about.</summary>
        static void Tie(Chain chain)
        {
            for (int i = 1; i < chain.now.Length; i++)
            {
                Vector3 way = chain.now[i] - chain.now[i - 1];
                float l = way.magnitude;
                if (l < 1e-6f) continue;
                way *= (l - chain.length[i]) / l;
                if (i == 1) chain.now[1] -= way;
                else { chain.now[i] -= way * 0.5f; chain.now[i - 1] += way * 0.5f; }
            }
        }

        /// <summary>The hair hangs as one: a strand is drawn back when it leaves the one beside it, or comes to lie on it.</summary>
        void KeepTogether(bool low)
        {
            Chain before = null;
            for (int c = 0; c < _chains.Length; c++)
            {
                Chain chain = _chains[c];
                if (!chain.hair || (low && !chain.low)) continue;
                if (before != null)
                {
                    for (int i = 1; i < chain.now.Length; i++)
                    {
                        float rest = (chain.rest[i] - before.rest[i]).magnitude;
                        Vector3 way = chain.now[i] - before.now[i];
                        float l = way.magnitude, wanted = Mathf.Clamp(l, rest * 0.75f, rest * 1.35f);
                        if (l < 1e-5f || l == wanted) continue;
                        way *= (l - wanted) / l * 0.25f;
                        chain.now[i] -= way;
                        before.now[i] += way;
                    }
                }
                before = chain;
            }
        }

        /// <summary>Out of the solid shapes. Hair that lies on her back also drags on it, so it settles instead of sliding about.</summary>
        void KeepOut(Chain chain)
        {
            for (int i = 1; i < chain.now.Length; i++)
            {
                Vector3 p = chain.now[i];
                bool touched = false;
                for (int s = 0; s < chain.solids.Length; s++)
                {
                    ref Solid solid = ref _solids[chain.solids[s]];
                    Vector3 near = Nearest(solid.aNow, solid.bNow, p), off = p - near;
                    float clear = chain.clear[s, i], d = off.sqrMagnitude;
                    if (d >= clear * clear || d < 1e-10f) continue;
                    p = near + off * (clear / Mathf.Sqrt(d));
                    touched = true;
                }
                chain.now[i] = p;
                if (touched) chain.was[i] = Vector3.Lerp(chain.was[i], p, Grip);
            }
        }

        void Write(Chain chain, Quaternion toModel)
        {
            for (int i = 0; i < chain.bones.Length; i++)
            {
                int bone = chain.bones[i], above = _rig.parent[bone];
                Vector3 now = toModel * (chain.now[i + 1] - chain.now[i]);
                Quaternion carried = _rig.turn[above];
                _rig.TurnTo(bone, Quaternion.FromToRotation(carried * (chain.rest[i + 1] - chain.rest[i]), now) * carried);
                _rig.SolveOne(bone);
            }
        }

        static Vector3 Nearest(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float l = ab.sqrMagnitude;
            return l < 1e-10f ? a : a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / l);
        }

        /// <summary>How deep (m) the worst joint of the hair is inside a solid right now, beyond where it lies at rest. For tests.</summary>
        internal float Deepest(bool low)
        {
            float worst = 0f;
            foreach (Chain chain in _chains)
            {
                if (!chain.hair || (low && !chain.low)) continue;
                for (int i = 1; i < chain.now.Length; i++)
                    for (int s = 0; s < chain.solids.Length; s++)
                    {
                        Solid solid = _solids[chain.solids[s]];
                        float room = chain.clear[s, i] - Margin;    // the solid itself, without the hair's own thickness
                        worst = Mathf.Max(worst, room - (chain.now[i] - Nearest(solid.aNow, solid.bNow, chain.now[i])).magnitude);
                    }
            }
            return worst;
        }

        /// <summary>The free ends of the hair, world. For tests.</summary>
        internal int Ends(Vector3[] into, bool low = false)
        {
            int n = 0;
            foreach (Chain chain in _chains) if (chain.hair && (!low || chain.low) && n < into.Length) into[n++] = chain.now[chain.now.Length - 1];
            return n;
        }
    }
}
