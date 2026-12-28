using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The hit-feel director: turns every weapon hit into a beat you feel. Each hit gets a weight from 0 to 1
    /// (FeelProfile explains the formula: hard blows that are stopped dead weigh the most), and the weight drives:
    ///  - hit-stop: game time freezes for a few frames (about 40 ms through glass, 90-125 ms for a blow stopped
    ///    dead), with the weapon held where it struck and the thing it hit trembling, while sound, camera and flash
    ///    carry on in real time;
    ///  - the camera: a shake, a knock in the direction the blow pushes back, and a quick zoom punch;
    ///  - a flash of light at the contact point (sparks for metal on metal);
    ///  - a Taptic Engine tap that matches the material (crisp for glass and porcelain, a thud for heavy blows);
    ///  - a low "punch" thump under heavy hits;
    ///  - rarely, slow motion: when one swing breaks something big, or several things at once.
    ///
    /// Hits are collected during the frame and weighed after gameplay (LateUpdate), so when a swing hits several
    /// things at once the hardest one sets the freeze. A swing freezes once, unless a later hit in it is much
    /// harder, so a flurry of hits never stutters. It listens to every MeleeWeapon by itself: put one in the scene
    /// (Create Test Room Scene does) and give it a FeelProfile. The comfort switches in FeelSettings turn each
    /// effect down or off.
    /// </summary>
    [AddComponentMenu("Rage Room/Impact Feel")]
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    public class ImpactFeel : MonoBehaviour
    {
        [Tooltip("All the tuning numbers. Tools > Rage Room > 1. Setup Project makes one (Assets/_Project/ScriptableObjects/Feel). Edit it while playing.")]
        public FeelProfile profile;

        [Tooltip("Camera rig to jolt. Leave empty to use the active one (CameraImpulse.Main).")]
        public CameraImpulse cameraImpulse;

        [Tooltip("Whose wind-up narrows the view. Leave empty to use the one under the camera rig.")]
        public SwingController swing;

        [Tooltip("Most impact flashes started in one frame (a swing through a shelf of glasses).")]
        [Range(1, 4)] public int maxFlashesPerFrame = 2;

        [Tooltip("During the freeze, what was hit trembles along the blow by up to this much (m) on the heaviest hit, like a fighter in hit-stop. Only what you see moves: it is put back before physics or gameplay runs. 0 = off.")]
        [Range(0f, 0.05f)] public float hitTremble = 0.012f;

        /// <summary>One line about the last hit, for the debug readout. Built only when read.</summary>
        public static string LastHitSummary
        {
            get
            {
                if (s_summaryStale)
                {
                    s_summaryStale = false;
                    s_summary = "hit " + s_weight.ToString("0.00") + "  " + s_impulse.ToString("0.0") + " Ns"
                        + (s_blocked ? "  stopped dead" : "") + (s_broke ? "  broke" : "")
                        + (s_stop > 0f ? "  freeze " + Mathf.RoundToInt(s_stop * 1000f) + " ms" : "")
                        + (s_slowed ? "  slow-mo" : "");
                }
                return s_summary;
            }
        }

        static string s_summary = "";
        static bool s_summaryStale, s_blocked, s_broke, s_slowed;
        static float s_weight, s_impulse, s_stop;

        /// <summary>The strongest hit of a frame, at most once a frame: what vibration, shake and the HUD answer.</summary>
        public static event System.Action<HitSignal> Felt;

        /// <summary>Surfaces that always feel crisp, whatever hits them.</summary>
        const float BrittleSharpness = 0.85f;

        struct Thrown
        {
            public MeleeHit hit;
            public bool first;
            public Breakable itself;
        }

        readonly List<Thrown> _thrown = new List<Thrown>(8);
        readonly List<Breakable> _separated = new List<Breakable>(16), _shattered = new List<Breakable>(16);

        /// <summary>A thrown thing landed (ThrownHit). After its first contact only a break is felt.</summary>
        public static void FeelThrown(in MeleeHit hit, bool first, Breakable itself = null)
        {
            if (first) SoundLog.Hit(hit, true);
            if (s_active != null) s_active._thrown.Add(new Thrown { hit = hit, first = first, itself = itself });
        }

        void OnSeparated(Breakable b, BreakEvent e)
        {
            if (e.kind == BreakKind.Split || e.kind == BreakKind.Shatter) _separated.Add(b);
            if (e.kind == BreakKind.Shatter) _shattered.Add(b);
        }

        void OnBroken(Breakable b, ImpactInfo info) => _separated.Add(b);

        /// <summary>
        /// How heavy a hit feels, 0..1:
        /// sqrt(impulse / referenceImpulse) x (1 - resistanceShare + resistanceShare x resistance) + breakBonus if it broke.
        /// </summary>
        public static float Weight(in MeleeHit hit, FeelProfile profile)
        {
            if (profile == null) return 0f;
            float force = Mathf.Sqrt(Mathf.Clamp01(hit.impulse / Mathf.Max(0.1f, profile.referenceImpulse)));
            float resistance = hit.blocked ? 1f : Mathf.Clamp01(hit.resistance);
            float share = profile.resistanceShare;
            float weight = force * (1f - share + share * resistance) + (hit.broke ? profile.breakBonus : 0f);
            return Mathf.Clamp01(weight);
        }

        /// <summary>Freeze (seconds) for a hit of this weight: none below the threshold, then minHitStop to maxHitStop.</summary>
        public static float HitStopFor(float weight, bool broke, FeelProfile profile)
        {
            if (profile == null || weight < profile.hitStopThreshold || profile.maxHitStop <= 0f) return 0f;
            float t = (weight - profile.hitStopThreshold) / Mathf.Max(1e-4f, 1f - profile.hitStopThreshold);
            return Mathf.Lerp(profile.minHitStop, profile.maxHitStop, Mathf.Clamp01(t)) + (broke ? profile.breakCrunch : 0f);
        }

        struct Pending
        {
            public MeleeHit hit;
            public float weight;
            public float brokenMass;
        }

        static ImpactFeel s_active;

        readonly List<Pending> _pending = new List<Pending>(8);
        FeelProfile _fallback;
        bool _searchedSwing;

        // This swing so far.
        bool _stoppedThisSwing;
        float _swingStopWeight;
        float _swingBestWeight;
        float _swingBrokenMass;
        int _swingBreaks;
        bool _slowMoThisSwing;

        // Real (unscaled) times.
        float _lastStopEnd = float.NegativeInfinity;
        float _nextSlowMo = float.NegativeInfinity;

        // The tremble: shown in LateUpdate, taken back before the next FixedUpdate or Update.
        Transform _trembling;
        Vector3 _trembleAxis, _trembleRest;
        float _trembleAmplitude, _trembleStart, _trembleEnd, _trembleSign = 1f;
        bool _trembleShown;

        /// <summary>The profile in use (a default one if none is assigned, so hits still feel like something).</summary>
        public FeelProfile Profile
        {
            get
            {
                if (profile != null) return profile;
                if (_fallback == null) _fallback = ScriptableObject.CreateInstance<FeelProfile>();
                return _fallback;
            }
        }

        /// <summary>Feel a hit. Weapons report theirs automatically; call this for anything else that should land hard.</summary>
        public void Feel(in MeleeHit hit)
        {
            _pending.Add(new Pending
            {
                hit = hit,
                // Weigh what broke now: a broken object may be gone by the end of the frame.
                brokenMass = hit.broke && hit.breakable != null ? hit.breakable.Mass : hit.brokenMass,
            });
        }

        /// <summary>A new swing has started: it may freeze once, and the haptics hardware gets ready.</summary>
        public void BeginSwing()
        {
            _stoppedThisSwing = false;
            _swingStopWeight = 0f;
            _swingBestWeight = 0f;
            _swingBrokenMass = 0f;
            _swingBreaks = 0;
            _slowMoThisSwing = false;
            Haptics.Prepare();
        }

        void OnEnable()
        {
            if (s_active != null && s_active != this)
            {
                Debug.LogWarning($"Smash kit: more than one Impact Feel in the scene; '{name}' is switched off so hits aren't felt twice.", this);
                enabled = false;
                return;
            }
            s_active = this;
            MeleeWeapon.AnyStruck += OnStruck;
            MeleeWeapon.AnyStrikeBegan += OnStrikeBegan;
            Breakable.AnySeparated += OnSeparated;
            Breakable.AnyBroken += OnBroken;
        }

        void OnDisable()
        {
            if (s_active != this) return;
            s_active = null;
            MeleeWeapon.AnyStruck -= OnStruck;
            MeleeWeapon.AnyStrikeBegan -= OnStrikeBegan;
            Breakable.AnySeparated -= OnSeparated;
            Breakable.AnyBroken -= OnBroken;
            _pending.Clear();
            _thrown.Clear();
            _separated.Clear();
            _shattered.Clear();
            HideTremble();
            _trembling = null;
        }

        void OnDestroy()
        {
            if (_fallback != null) Destroy(_fallback);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            s_active = null;
            s_summary = "";
            s_summaryStale = false;
            Felt = null;
        }

        void OnStruck(MeleeHit hit) => Feel(hit);

        void OnStrikeBegan(MeleeWeapon weapon, float power) => BeginSwing();

        // Physics and gameplay always see things where they really are.
        void FixedUpdate() => HideTremble();
        void Update() => HideTremble();

        void LateUpdate()
        {
            CameraImpulse rig = cameraImpulse != null ? cameraImpulse : CameraImpulse.Main;
            if (rig != null)
            {
                SwingController hands = FindSwing(rig);
                rig.SetCharge(hands != null && hands.IsCharging ? hands.Charge01 : 0f);
            }
            bool swung = _pending.Count > 0;
            if (swung) Resolve(Profile, rig);
            if (swung || _thrown.Count > 0) Signal();
            _pending.Clear();
            _thrown.Clear();
            _separated.Clear();
            _shattered.Clear();
            ShowTremble();
        }

        void Resolve(FeelProfile p, CameraImpulse rig)
        {
            // Weigh everything hit this frame; the hardest hit leads.
            int best = 0;
            bool anyBroke = false;
            for (int i = 0; i < _pending.Count; i++)
            {
                Pending entry = _pending[i];
                entry.weight = Weight(entry.hit, p);
                _pending[i] = entry;
                if (entry.weight > _pending[best].weight) best = i;
                if (entry.hit.broke)
                {
                    anyBroke = true;
                    _swingBreaks++;
                    _swingBrokenMass = Mathf.Max(_swingBrokenMass, entry.brokenMass);
                }
            }
            MeleeHit top = _pending[best].hit;
            float weight = _pending[best].weight;
            _swingBestWeight = Mathf.Max(_swingBestWeight, weight);
            float now = Time.unscaledTime;

            // Hit-stop: the freeze frame.
            float stop = 0f;
            if (FeelSettings.HitStopEnabled)
            {
                float wanted = HitStopFor(weight, anyBroke, p);
                if (wanted > 0f && MayFreeze(weight, p, now))
                {
                    stop = wanted;
                    TimeControl.HitStop(stop);
                    _stoppedThisSwing = true;
                    _swingStopWeight = Mathf.Max(_swingStopWeight, weight);
                    _lastStopEnd = Mathf.Max(_lastStopEnd, now + stop);
                    StartTremble(top, weight, now, now + stop);
                }
            }

            // Camera: shake for everything hit, a knock and a zoom punch for the hardest.
            if (rig != null)
            {
                float trauma = p.traumaPerHit * weight;
                for (int i = 0; i < _pending.Count; i++)
                    if (i != best) trauma += p.traumaPerExtraHit * _pending[i].weight;
                rig.AddTrauma(trauma);
                SoundLog.Shake(trauma);
                rig.Kick(KickDirection(top, rig.transform) * (p.kickDegrees * weight), -p.fovPunch * weight);
            }

            // Flashes: the hardest hits, and anything that broke (breaking is the reward, so it always pops).
            int flashes = 0;
            for (int pass = 0; pass < 2 && flashes < maxFlashesPerFrame; pass++)
                for (int i = 0; i < _pending.Count && flashes < maxFlashesPerFrame; i++)
                {
                    if ((pass == 0) != (i == best)) continue; // the leading hit first
                    Pending entry = _pending[i];
                    if (entry.weight < p.flashMinWeight && !entry.hit.broke) continue;
                    float strength = entry.hit.broke ? Mathf.Max(entry.weight, 0.35f) : entry.weight;
                    ImpactFlash.Spawn(entry.hit.point, entry.hit.normal, strength, FlashColor(entry.hit, p));
                    if (IsHardOnHard(entry.hit))
                        FxPool.Play(p.sparkEffect, entry.hit.point,
                            entry.hit.normal.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(entry.hit.normal) : Quaternion.identity);
                    flashes++;
                }

            // A low thump under heavy hits: the "body" of the blow.
            if (weight >= p.punchThreshold) ImpactAudio.Play(p.punchSounds, top.point, weight);

            // Slow motion, rarely: a big break (or several), once per swing, then a cool-down.
            bool slowed = false;
            if (p.slowMotion && FeelSettings.SlowMotionEnabled && !_slowMoThisSwing && now >= _nextSlowMo
                && (_swingBrokenMass >= p.slowMoMinMass || _swingBreaks >= p.slowMoMinBreaks)
                && _swingBestWeight >= p.slowMoMinWeight)
            {
                // Slow motion starts when the freeze ends: freeze, then the slowed aftermath.
                float freezeLeft = Mathf.Max(0f, _lastStopEnd - now);
                TimeControl.SlowMotion(p.slowMoScale, p.slowMoHold + freezeLeft, p.slowMoEaseOut);
                _slowMoThisSwing = true;
                _nextSlowMo = now + p.slowMoCooldown;
                slowed = true;
            }

            s_weight = weight;
            s_impulse = top.impulse;
            s_blocked = top.blocked;
            s_broke = anyBroke;
            s_stop = stop;
            s_slowed = slowed;
            s_summaryStale = true;
        }

        /// <summary>The frame's strongest hit, swung or thrown: vibrate for it and tell the listeners.</summary>
        void Signal()
        {
            HitSignal best = default;
            bool found = false;
            for (int i = 0; i < _pending.Count; i++)
                Consider(_pending[i].hit, false, true, null, ref best, ref found);
            for (int i = 0; i < _thrown.Count; i++)
                Consider(_thrown[i].hit, true, _thrown[i].first, _thrown[i].itself, ref best, ref found);
            if (!found) return;
            Haptics.Hit(best, Profile.hapticMin);
            Felt?.Invoke(best);
        }

        void Consider(in MeleeHit hit, bool thrown, bool first, Breakable itself, ref HitSignal best, ref bool found)
        {
            Breakable target = hit.breakable;
            if (!Contains(_separated, target) && Contains(_separated, itself)) target = itself; // the thrown thing broke, not what it hit
            bool broke = hit.cut || hit.snappedOff || Contains(_separated, target);
            float raw = hit.strength > 0f || thrown || hit.weapon != null
                ? hit.strength : Mathf.Clamp01(hit.impulse / Mathf.Max(0.1f, Profile.referenceImpulse));
            if (!broke && (raw < HitStrength.Touch || (thrown && !first))) return;
            float strength = HitStrength.WithBreak(raw, broke);
            if (found && strength <= best.strength) return;
            found = true;
            best = new HitSignal
            {
                point = hit.point,
                normal = hit.normal,
                impulse = hit.impulse,
                strength = strength,
                sharpness = IsBrittle(hit.collider) ? Mathf.Max(BrittleSharpness, Sharpness(hit)) : Sharpness(hit),
                tier = HitStrength.TierOf(strength, broke),
                broke = broke,
                shattered = Contains(_shattered, target),
                thrown = thrown,
                weapon = hit.weapon,
                breakable = target,
            };
        }

        static bool Contains(List<Breakable> list, Breakable b)
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], b) && !ReferenceEquals(b, null)) return true;
            return false;
        }

        static bool IsBrittle(Collider c)
        {
            if (c == null) return false;
            Rigidbody body = c.attachedRigidbody;
            if (body != null && body.TryGetComponent(out RealBody real)) return Brittle(real.material);
            return c.TryGetComponent(out ImpactSurface surface) && Brittle(surface.material);
        }

        static bool Brittle(RealMaterial m)
            => m == RealMaterial.Glass || m == RealMaterial.Porcelain || m == RealMaterial.Tile || m == RealMaterial.Terracotta;

        /// <summary>
        /// The struck object trembles through the freeze. Only loose or bolted objects (a toilet, a monitor, a mirror):
        /// not static scenery, and not something that just shattered (its pieces hang frozen in the air instead).
        /// </summary>
        void StartTremble(in MeleeHit hit, float weight, float start, float end)
        {
            HideTremble();
            _trembling = null;
            if (hit.broke || hit.collider == null || hitTremble <= 0f) return;
            Rigidbody body = hit.collider.attachedRigidbody;
            if (body == null || body.gameObject.isStatic) return;
            _trembling = body.transform;
            _trembleAxis = hit.normal.sqrMagnitude > 1e-6f ? -hit.normal.normalized : Vector3.forward;
            _trembleAmplitude = hitTremble * weight;
            _trembleStart = start;
            _trembleEnd = end;
            _trembleSign = -1f; // the first frame shows it pushed in, away from the weapon
        }

        void ShowTremble()
        {
            if (_trembling == null) return;
            float now = Time.unscaledTime;
            if (!TimeControl.InHitStop || now >= _trembleEnd)
            {
                _trembling = null; // the freeze is over (and the last offset was already taken back)
                return;
            }
            // Alternate sides every frame, fading out: the classic hit-stop shudder.
            float fade = 1f - Mathf.Clamp01((now - _trembleStart) / Mathf.Max(1e-4f, _trembleEnd - _trembleStart));
            _trembleSign = -_trembleSign;
            _trembleRest = _trembling.position;
            _trembling.position = _trembleRest + _trembleAxis * (_trembleAmplitude * _trembleSign * fade * FeelSettings.ShakeScale);
            _trembleShown = true;
        }

        void HideTremble()
        {
            if (!_trembleShown) return;
            _trembleShown = false;
            if (_trembling != null) _trembling.position = _trembleRest;
        }

        /// <summary>One freeze per swing, unless this hit is much harder; and never two freezes back to back.</summary>
        bool MayFreeze(float weight, FeelProfile p, float now)
        {
            if (_stoppedThisSwing && weight < _swingStopWeight * p.upgradeRatio) return false;
            if (!TimeControl.InHitStop && now - _lastStopEnd < p.minGapBetweenStops) return false;
            return true;
        }

        /// <summary>
        /// Which way (pitch, yaw, roll; unit length) the view is knocked: the way the blow pushes back at you, so a
        /// sideways swing stopped by a wall jolts the view back against the swing, and a chop onto a table bounces
        /// it up. Straight-ahead hits recoil upwards. A little randomness keeps repeated hits from looking canned.
        /// </summary>
        static Vector3 KickDirection(in MeleeHit hit, Transform view)
        {
            Vector3 push = hit.normal.sqrMagnitude > 1e-6f ? view.InverseTransformDirection(hit.normal.normalized) : Vector3.back;
            var euler = new Vector3(-push.y - 0.5f * Mathf.Max(0f, -push.z), push.x, -0.5f * push.x);
            euler += new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(-0.2f, 0.2f), Random.Range(-0.2f, 0.2f));
            return euler.sqrMagnitude > 1e-6f ? euler.normalized : new Vector3(-1f, 0f, 0f);
        }

        /// <summary>The flash colour: sparks for steel on something as hard, the material's own colour, or a warm white.</summary>
        static Color FlashColor(in MeleeHit hit, FeelProfile p)
        {
            BreakableMaterialProfile material = hit.breakable != null ? hit.breakable.profile : null;
            if (material != null && material.impactFlashColor.a > 0f)
            {
                Color own = material.impactFlashColor;
                own.a = 1f;
                return own;
            }
            return IsHardOnHard(hit) ? p.sparkColor : p.neutralFlashColor;
        }

        /// <summary>
        /// Sparks fly when a hard (steel) tool strikes something at least as hard: metal, stone (spec §6.5: the blade
        /// glances off a statue or a trash can with a spark). A wooden bat never sparks.
        /// </summary>
        static bool IsHardOnHard(in MeleeHit hit)
        {
            if (hit.weapon == null || hit.weapon.hardness < 0.9f) return false;
            float surface = hit.breakable != null && hit.breakable.profile != null ? hit.breakable.profile.hardness
                : hit.collider != null ? ImpactSurface.HardnessOf(hit.collider) : 0f;
            return surface >= 0.95f;
        }

        /// <summary>
        /// How crisp the hit feels in the hand, 0..1: the softer of tool and surface (a wooden bat on porcelain is a
        /// thud, a steel pipe on porcelain a crack), or the material's own hardness when it broke (shattering glass
        /// is always crisp).
        /// </summary>
        static float Sharpness(in MeleeHit hit)
        {
            float surface = hit.collider != null ? ImpactSurface.HardnessOf(hit.collider)
                : hit.breakable != null && hit.breakable.profile != null ? hit.breakable.profile.hardness : 0.7f;
            if (hit.broke) return surface;
            return hit.weapon != null ? Mathf.Min(surface, hit.weapon.hardness) : surface;
        }

        SwingController FindSwing(CameraImpulse rig)
        {
            if (swing == null && !_searchedSwing)
            {
                _searchedSwing = true;
                swing = rig.GetComponentInChildren<SwingController>();
            }
            return swing;
        }
    }
}
