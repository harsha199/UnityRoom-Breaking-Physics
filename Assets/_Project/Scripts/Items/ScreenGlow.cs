using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A screen that is on (spec §6.2: "screens glow and hiss until they break"). While its glass is whole it glows and
    /// hisses. When the glass comes off it flickers for 0.6 s with a burst of sparks, then goes dark and silent for good.
    /// </summary>
    /// <remarks>
    /// The glow is a shared material swapped into the screen's slot: no instance gets a material copy of its own, so every
    /// monitor still batches. The glass is the graph's pieces of Glass; the rest of the pieces are the casing.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Breakable))]
    public sealed class ScreenGlow : MonoBehaviour
    {
        public enum State { Lit, Flickering, Dark }

        [Tooltip("The renderer holding the screen, and which of its material slots is the screen.")]
        public Renderer screenRenderer;
        public int screenSlot = -1;

        [Tooltip("The shared lit and unlit materials for that slot.")]
        public Material litMaterial;
        public Material darkMaterial;

        [Tooltip("The hiss of a screen that is on (a loop), and the crackle of one that gives out.")]
        public SoundSet hiss = new SoundSet();
        public SoundSet crackle = new SoundSet();

        [Tooltip("The burst of sparks.")]
        public ParticleSystem sparks;

        [Range(0f, 1f)] public float hissVolume = 0.1f;
        [Range(0.5f, 3f)] public float hissPitch = 2f;

        [Tooltip("How long it flickers before it goes dark, seconds.")]
        [Min(0.05f)] public float flickerSeconds = 0.6f;

        /// <summary>The flicker's on and off phase, seconds.</summary>
        const float FlickerPhase = 0.06f;

        /// <summary>The hiss is only worth a voice within this many metres of the listener (it is a faint sound).</summary>
        public const float HissRange = 4f;

        /// <summary>How often the listener's distance is looked at, seconds.</summary>
        const float RangeCheck = 0.25f;

        Breakable _breakable;
        float _flickerStart;
        bool _glowing = true;

        public State Current { get; private set; } = State.Lit;

        /// <summary>The screen is showing its glow (it is off for half of a flicker).</summary>
        public bool IsGlowing => _glowing;

        /// <summary>The screen is making its hiss (whether or not it has a voice to play it on: out of earshot it holds none).</summary>
        public bool IsHissing => _hissWanted;

        /// <summary>The loop voice carrying the hiss, or -1.</summary>
        public int LoopHandle { get; private set; } = -1;

        /// <summary>Bursts of sparks made so far.</summary>
        public int SparkBursts { get; private set; }

        bool _hissWanted = true;
        float _nextRangeCheck;

        void Awake() => _breakable = GetComponent<Breakable>();

        void OnEnable()
        {
            if (_breakable == null) _breakable = GetComponent<Breakable>();
            _breakable.Separated += OnSeparated;
            _breakable.Broken += OnBroken;
            SetGlow(true);
        }

        void OnDisable()
        {
            if (_breakable != null)
            {
                _breakable.Separated -= OnSeparated;
                _breakable.Broken -= OnBroken;
            }
            ReleaseHiss();
        }

        void OnSeparated(Breakable breakable, BreakEvent e)
        {
            if (Current == State.Lit && GlassCameOff(breakable.Solver)) Fail();
        }

        void OnBroken(Breakable breakable, ImpactInfo info)
        {
            if (Current == State.Lit) Fail();
        }

        void Fail()
        {
            Current = State.Flickering;
            _flickerStart = Time.time;
            SparkBursts++;
            if (sparks != null) FxPool.Play(sparks, transform.position + transform.up * 0.3f, transform.rotation);
            ImpactAudio.Play(crackle, transform.position, 1f);
        }

        void Update()
        {
            if (Current == State.Lit)
            {
                // Loop voices are few (six): a screen across the room doesn't hold one, only one near the listener does.
                if (Time.time >= _nextRangeCheck)
                {
                    _nextRangeCheck = Time.time + RangeCheck;
                    Transform listener = PlayerView.Ears;
                    bool near = listener != null && (listener.position - transform.position).sqrMagnitude <= HissRange * HissRange;
                    if (near && LoopHandle < 0) LoopHandle = ImpactAudio.RequestLoop(this, hiss, transform.position, hissVolume, hissPitch);
                    else if (!near && LoopHandle >= 0)
                    {
                        ImpactAudio.ReleaseLoop(LoopHandle);
                        LoopHandle = -1;
                    }
                }
                return;
            }
            if (Current != State.Flickering) return;
            float t = Time.time - _flickerStart;
            if (t >= flickerSeconds)
            {
                Current = State.Dark;
                SetGlow(false);
                ReleaseHiss();
                return;
            }
            SetGlow(Mathf.FloorToInt(t / FlickerPhase) % 2 == 1); // dark first, then lit, and so on: it stutters
        }

        void SetGlow(bool on)
        {
            _glowing = on;
            if (screenRenderer == null || screenSlot < 0) return;
            Material[] slots = screenRenderer.sharedMaterials;
            if (screenSlot >= slots.Length) return;
            Material want = on ? litMaterial : darkMaterial;
            if (want == null || slots[screenSlot] == want) return;
            slots[screenSlot] = want;
            screenRenderer.sharedMaterials = slots;
        }

        void ReleaseHiss()
        {
            _hissWanted = false;
            if (LoopHandle >= 0) ImpactAudio.ReleaseLoop(LoopHandle);
            LoopHandle = -1;
        }

        /// <summary>
        /// Has any piece of the item's glass come away from its casing? True when a Glass piece is no longer in the same
        /// group as the biggest piece that isn't glass.
        /// </summary>
        public static bool GlassCameOff(BondSolver solver)
        {
            if (solver == null) return false;
            BreakGraph graph = solver.Graph;
            int casing = -1;
            for (int i = 0; i < graph.pieces.Length; i++)
            {
                if (graph.pieces[i].hasMaterial && graph.pieces[i].material == RealMaterial.Glass) continue;
                if (casing < 0 || graph.pieces[i].volume > graph.pieces[casing].volume) casing = i;
            }
            if (casing < 0) return false;
            int home = solver.GroupOf(casing);
            for (int i = 0; i < graph.pieces.Length; i++)
                if (graph.pieces[i].hasMaterial && graph.pieces[i].material == RealMaterial.Glass && solver.GroupOf(i) != home) return true;
            return false;
        }
    }
}
