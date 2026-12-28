using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The air a swung weapon cuts, heard from how the weapon is moving right now. Every frame it measures the tip's speed
    /// and direction and sets two looping sounds from them (<see cref="ImpactAudio.SwingAir"/>): loudness and pitch rise with
    /// the speed, a blade led by its edge sounds brighter than its flat, and the sound sits at the tip. There is no timing
    /// in it, so any swing speed, arc or curve is in sync by itself, a blocked blow is cut off in the frame it lands, the
    /// hit freeze is silent and slow motion is lower and softer. The two loops are the weapon's own (<see cref="WeaponVoice"/>),
    /// or the shared ones for a weapon that has none. SwingController adds one to itself.
    /// </summary>
    [AddComponentMenu("Rage Room/Swing Voice")]
    [DefaultExecutionOrder(100)] // after SwingController has moved the weapon and landed its hits, before the camera shakes (LateUpdate)
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SwingController))]
    public class SwingVoice : MonoBehaviour
    {
        /// <summary>The tip speed (m/s) at half loudness. A full swing's tip does about 20.</summary>
        public const float HalfLoudSpeed = 12f;

        /// <summary>How much of the air is heard while winding up and while recovering, against the same speed in a swing.</summary>
        public const float WindUpShare = 0.5f, RecoverShare = 0.3f;

        /// <summary>Faster than this (m/s) is no swing: the player was moved.</summary>
        const float TeleportSpeed = 80f;

        SwingController _swing;
        MeleeWeapon _weapon; // the one being followed; null between swings
        Transform _tip;
        Blade _blade;
        float _basePitch;
        WeaponVoice _voice; // the weapon's own air; null = the shared loops
        Vector3 _lastTip, _lastShaft, _lastEdge;

        /// <summary>True if this weapon's air can be played live. Otherwise it plays its one whoosh recording instead.</summary>
        public static bool Hears(MeleeWeapon weapon) => (weapon != null && weapon.voice != null && weapon.voice.Swings) || Available;

        /// <summary>True if the two shared loops are in the project.</summary>
        public static bool Available
        {
            get
            {
                SoftSoundBank bank = SoftSounds.Bank;
                return bank != null && bank.swingLow != null && bank.swingLow.HasClips && bank.swingEdge != null && bank.swingEdge.HasClips;
            }
        }

        /// <summary>The tip's speed through the air as last heard (m/s).</summary>
        public float Speed { get; private set; }

        /// <summary>Loudness 0..1 at a tip speed: always louder when faster, so the loudest moment is the fastest one.</summary>
        public static float Loudness(float speed) => speed * speed / (speed * speed + HalfLoudSpeed * HalfLoudSpeed);

        /// <summary>The pitch at a tip speed, before the weapon's own: faster air sings higher.</summary>
        public static float Pitch(float speed) => 0.7f + 0.6f * speed / (speed + HalfLoudSpeed);

        /// <summary>The share of the sound (0..1) that is bright. 'edgeLed' is 1 for a blade moving edge first, 0 for its flat or a blunt tool.</summary>
        public static float Brightness(float speed, float edgeLed) => Mathf.Clamp01(0.1f + 0.45f * Loudness(speed) + 0.35f * edgeLed);

        void Awake() => _swing = GetComponent<SwingController>();

        void OnDisable() => Silence();

        void Update()
        {
            MeleeWeapon weapon = _swing.Current;
            if (weapon == null || !_swing.IsBusy || !Hears(weapon))
            {
                Silence();
                return;
            }
            if (weapon != _weapon) Follow(weapon);

            Vector3 tip = _tip.position, shaft = Shaft(), edge = _blade != null ? _blade.WorldEdge : Vector3.zero;
            float dt = Time.unscaledDeltaTime; // what the ear hears is real time: slow motion is a slow weapon
            Vector3 velocity = dt > 0f && Time.deltaTime > 0f ? (tip - _lastTip) / dt : Vector3.zero;
            // The way the weapon pointed half way through the frame: a fast swing turns it 40 degrees or more in one.
            Vector3 along = (shaft + _lastShaft).normalized;
            Vector3 across = velocity - along * Vector3.Dot(velocity, along);
            float edgeLed = Mathf.Abs(Vector3.Dot(across.normalized, (edge + _lastEdge).normalized));
            _lastTip = tip;
            _lastShaft = shaft;
            _lastEdge = edge;

            float speed = velocity.magnitude;
            if (speed > TeleportSpeed) speed = 0f;
            Speed = speed;

            float share = weapon.IsStriking ? 1f : _swing.IsCharging ? WindUpShare : RecoverShare;
            if (_voice != null)
            {
                float ofFull = speed / _voice.fullSpeed, loud = WeaponVoice.Loudness(ofFull) * share;
                float bright = _voice.Brightness(ofFull, _blade != null ? WeaponVoice.Led(edgeLed) : 1f) * Mathf.PI * 0.5f;
                ImpactAudio.SwingAir(_voice.airBody, _voice.airBright, tip, loud * Mathf.Cos(bright), loud * Mathf.Sin(bright), WeaponVoice.SwingPitch(ofFull));
                SoundLog.Air(tip, weapon.IsStriking);
                return;
            }
            float loudness = Loudness(speed) * share;
            // Split so the two together keep the same power: the mix changes the colour, never the loudness.
            float mix = Brightness(speed, edgeLed) * Mathf.PI * 0.5f;
            SoftSoundBank bank = SoftSounds.Bank;
            ImpactAudio.SwingAir(bank.swingLow, bank.swingEdge, tip, loudness * Mathf.Cos(mix), loudness * Mathf.Sin(mix), _basePitch * Pitch(speed));
            SoundLog.Air(tip, weapon.IsStriking);
        }

        void Follow(MeleeWeapon weapon)
        {
            _weapon = weapon;
            _blade = weapon.GetComponent<Blade>();
            _tip = weapon.transform;
            Vector3 hand = Hand();
            float farthest = 0f;
            for (int i = 0; i < weapon.strikePoints.Length; i++)
            {
                Transform point = weapon.strikePoints[i];
                if (point == null) continue;
                float distance = (point.position - hand).sqrMagnitude;
                if (distance > farthest) { farthest = distance; _tip = point; }
            }
            _voice = weapon.voice != null && weapon.voice.Swings ? weapon.voice : null;
            _basePitch = BasePitch(weapon);
            _lastTip = _tip.position;
            _lastShaft = Shaft();
            _lastEdge = _blade != null ? _blade.WorldEdge : Vector3.zero;
        }

        Vector3 Hand() => _weapon.grip != null ? _weapon.grip.position : _weapon.transform.position;

        Vector3 Shaft()
        {
            Vector3 shaft = _tip.position - Hand();
            return shaft.sqrMagnitude > 1e-6f ? shaft.normalized : _weapon.transform.up;
        }

        /// <summary>The middle of the pitch range the weapon's whoosh was given for its size (a sledgehammer low, a knife high).</summary>
        static float BasePitch(MeleeWeapon weapon)
        {
            SoundSet set = weapon.whoosh != null && weapon.whoosh.heavy != null && weapon.whoosh.heavy.HasClips ? weapon.whoosh.heavy : weapon.swingSounds;
            return set != null && set.HasClips ? Mathf.Clamp((set.pitchRange.x + set.pitchRange.y) * 0.5f, 0.5f, 2f) : 1f;
        }

        void Silence()
        {
            if (_weapon == null) return;
            _weapon = null;
            Speed = 0f;
            ImpactAudio.StopSwingAir();
            SoundLog.AirEnds();
        }
    }
}
