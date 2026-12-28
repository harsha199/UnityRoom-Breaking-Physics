using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What a thrown thing sounds like, from its <see cref="WeaponVoice"/>: the hand letting go, the air round it as it flies
    /// (louder and higher the faster it goes, with it all the way), and every time it lands. The first touch ends the flight.
    /// Only the two newest have a flight sound, so a handful of stones can't take every loop. A thing that rolls gets its
    /// rolling sounds for <see cref="RollingSounds"/>. ThrowController adds one to itself.
    /// </summary>
    [AddComponentMenu("Rage Room/Thrown Voice")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ThrowController))]
    public sealed class ThrownVoice : MonoBehaviour
    {
        /// <summary>Flight sounds at once.</summary>
        public const int Flights = 2;

        /// <summary>A flight starts and stops this fast (s).</summary>
        const float FlightFade = 0.04f;

        /// <summary>Slower than this (m/s) nothing is heard in the air.</summary>
        const float Still = 0.5f;

        struct Flight
        {
            public ThrownSound thing; // null = free
            public int loop, order;
        }

        readonly Flight[] _flights = new Flight[Flights];
        ThrowController _throws;
        int _order;

        void Awake() => _throws = GetComponent<ThrowController>();

        void OnEnable() => _throws.Thrown += OnThrown;

        void OnDisable()
        {
            _throws.Thrown -= OnThrown;
            for (int i = 0; i < Flights; i++) End(i);
        }

        void OnThrown(Rigidbody body, WeaponDef def)
        {
            if (body == null || def == null) return;
            WeaponVoice voice = def.VoiceFor(body.TryGetComponent(out Throwable thrown) ? thrown.Variant : 0);
            if (voice == null) return;
            if (!body.TryGetComponent(out ThrownSound thing)) thing = body.gameObject.AddComponent<ThrownSound>();
            thing.Arm(body, voice);

            float power = Mathf.Clamp01(body.linearVelocity.magnitude / voice.flightSpeed);
            ImpactAudio.Play(voice.release, body.position, 0.3f + 0.7f * power);
            if (voice.flight == null || !voice.flight.HasClips) return;

            int slot = 0; // a free one, else the oldest; the same thing thrown again takes its own
            for (int i = 0; i < Flights; i++)
            {
                if (_flights[i].thing == thing) { slot = i; break; }
                if (_flights[i].thing == null || (_flights[slot].thing != null && _flights[i].order < _flights[slot].order)) slot = i;
            }
            End(slot);
            _flights[slot] = new Flight { thing = thing, loop = -1, order = ++_order };
            Hear(ref _flights[slot]);
        }

        void Update()
        {
            for (int i = 0; i < Flights; i++)
            {
                if (_flights[i].thing == null) continue;
                if (!_flights[i].thing.Flying || !_flights[i].thing.isActiveAndEnabled) End(i);
                else Hear(ref _flights[i]);
            }
        }

        static void Hear(ref Flight flight)
        {
            WeaponVoice voice = flight.thing.Voice;
            Rigidbody body = flight.thing.Body;
            float speed = body.linearVelocity.magnitude * Time.timeScale, ofFull = speed / voice.flightSpeed; // slow motion is a slow throw, paused is silent
            float volume = speed < Still ? 0f : WeaponVoice.Loudness(ofFull), pitch = WeaponVoice.FlightPitch(ofFull);
            if (flight.loop < 0) flight.loop = ImpactAudio.RequestLoop(flight.thing, voice.flight, body.position, volume, pitch, FlightFade);
            else ImpactAudio.UpdateLoop(flight.loop, body.position, volume, pitch);
        }

        void End(int i)
        {
            if (_flights[i].thing != null && _flights[i].loop >= 0) ImpactAudio.ReleaseLoop(_flights[i].loop, FlightFade);
            _flights[i] = default;
        }
    }

    /// <summary>On a thrown thing: tells when it stops flying, and sounds its landings. <see cref="ThrownVoice"/> arms it at every throw.</summary>
    [DisallowMultipleComponent]
    public sealed class ThrownSound : MonoBehaviour
    {
        const float Listens = 10f;       // s after the throw: later it is a thing on the floor like any other
        const float Quietest = 0.6f;     // m/s into what it meets: below it is settling, not landing
        const float OnAnItem = 0.6f;     // on a thing with a sound of its own, that leads

        public WeaponVoice Voice { get; private set; }
        public Rigidbody Body { get; private set; }

        /// <summary>Thrown, and nothing touched yet.</summary>
        public bool Flying { get; private set; }

        float _until;

        internal void Arm(Rigidbody body, WeaponVoice voice)
        {
            Body = body;
            Voice = voice;
            Flying = true;
            _until = Time.time + Listens;
            if (!body.TryGetComponent(out RealBody real) || !real.rolls) return;
            if ((real.rollLoop == null || !real.rollLoop.HasClips) && voice.roll.HasClips) real.rollLoop = voice.roll;
            if ((real.rollThump == null || !real.rollThump.HasClips) && voice.rollThump.HasClips) real.rollThump = voice.rollThump;
            if (real.rollLoop != null && real.rollLoop.HasClips) _ = RollingSounds.Instance; // there before the first roll
        }

        void OnDisable() => Flying = false;

        void OnCollisionEnter(Collision collision)
        {
            if (Voice == null || collision.contactCount == 0) return;
            Collider other = collision.collider;
            if (other == null || (RageRoomLayers.PlayerMask & (1 << other.gameObject.layer)) != 0) return;
            Flying = false;
            if (Time.time > _until || SoftSurface.Of(other) != null) return; // cloth and foam thump by themselves
            ContactPoint contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (speed < Quietest || !ImpactAudio.TryClaim(this)) return;
            float loudness = Mathf.Clamp01(0.25f + 0.75f * speed / Voice.flightSpeed) * Mathf.Clamp01(speed / 2f);
            ImpactAudio.Play(Voice.land, contact.point, Breakable.Of(other) != null ? OnAnItem * loudness : loudness, transform);
        }
    }
}
