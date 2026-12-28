using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RageRoom
{
    /// <summary>
    /// The fire extinguisher (spec §6.7). Hold the button to spray powder: ten seconds of it, a 15 degree cone out to 5 m.
    /// Light things in the cone (paper, a cloth) are blown about; anything over a kilo stays put, and nothing is ever hurt
    /// by it. The powder is one stream from your hand to the crosshair, and up to 24 marks of it stay on what you hit. Once it
    /// is empty, hold and release throws it instead (about 60 J, which a 4.5 kg canister turns into 5.2 m/s); pick it up and it
    /// is full again.
    /// </summary>
    [AddComponentMenu("Rage Room/Extinguisher")]
    [DisallowMultipleComponent]
    public class Extinguisher : MonoBehaviour
    {
        public Arsenal arsenal;
        public Camera viewCamera;
        public Grabber grabber;
        [Tooltip("Your hands: the one on the handle squeezes while it sprays.")]
        public HeldHands hands;

        [Tooltip("Where thrown canisters come back from: picking one up refills the spray.")]
        public ThrowablePool pool;

        [Tooltip("The stream of powder (FX_Powder): a looping effect that blows along its forward axis.")]
        public ParticleSystem powderEffect;

        [Tooltip("The mark powder leaves on what it hits: a flat quad that faces along its forward axis.")]
        public GameObject decalPrefab;

        [Min(0.1f)] public float sprayCapacitySeconds = 10f;
        [Min(0.5f)] public float range = 5f;
        [Range(2f, 45f)] public float coneHalfAngle = 15f;

        [Tooltip("Push (N) on a light thing right at the nozzle; it falls off with the square of the distance.")]
        [Min(0f)] public float pushForce = 6f;

        [Tooltip("Things pushed never go faster than this (m/s).")]
        [Min(1f)] public float maxPushSpeed = 10f;

        [Range(1, 24)] public int maxDecals = 24;

        [Tooltip("Use the left mouse button (desktop and Editor).")]
        public bool mouseInput = true;

        /// <summary>The heaviest thing the powder can move (kg).</summary>
        public const float MaxPushedMass = 1f;

        const float DecalInterval = 0.2f;
        const float NozzleAhead = 0.45f;
        const float MouthAhead = 0.2f;      // the powder leaves this far before the hand on the handle

        /// <summary>Seconds of spray left.</summary>
        public float SprayLeft { get; private set; }

        public bool IsEmpty => SprayLeft <= 0f;
        public bool IsSpraying { get; private set; }

        /// <summary>True while the extinguisher is the weapon in your hands.</summary>
        public bool IsActive => arsenal != null && arsenal.Current != null && arsenal.Current.kind == WeaponKind.Spray;

        const int MaxOverlaps = 1024; // the most colliders one spray looks at
        Collider[] _overlaps = new Collider[64]; // grows when a query fills it: a crowded room must not hide the paper behind a champagne tower
        readonly List<Rigidbody> _pushed = new List<Rigidbody>(16);
        readonly List<GameObject> _decals = new List<GameObject>(24);
        int _nextDecal;
        float _decalTimer;
        ParticleSystem _stream;             // our own copy of the effect: a pool's few copies would run dry in half a second
        ParticleSystem.MinMaxCurve _streamSpeed;
        float _fullReach, _aimAt;           // m: how far the stream goes by itself, and how far away what you spray is

        void Awake()
        {
            SprayLeft = sprayCapacitySeconds;
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
        }

        void Start()
        {
            if (pool != null) pool.Returned += OnReturned;
            if (powderEffect != null)
            {
                _stream = Instantiate(powderEffect, transform);
                ParticleSystem.MainModule main = _stream.main;
                _streamSpeed = main.startSpeed;
                float drag = Mathf.Max(0.1f, _stream.limitVelocityOverLifetime.drag.constant);
                _fullReach = _streamSpeed.constantMax / drag * (1f - Mathf.Exp(-drag * main.startLifetime.constantMax));
                _aimAt = range;
            }
            if (decalPrefab != null)
                for (int i = 0; i < maxDecals; i++) // made now, reused for ever: spraying never creates anything
                {
                    GameObject mark = Instantiate(decalPrefab, transform);
                    mark.SetActive(false);
                    _decals.Add(mark);
                }
        }

        void OnDisable() => EndSpray(); // a stream left on would never end

        void OnDestroy()
        {
            if (pool != null) pool.Returned -= OnReturned;
        }

        void OnReturned(WeaponDef def)
        {
            if (def != null && def.kind == WeaponKind.Spray) Recharge();
        }

        /// <summary>A full canister again.</summary>
        public void Recharge() => SprayLeft = sprayCapacitySeconds;

        /// <summary>
        /// The push on a thing at 'target': away from the nozzle, 'pushForce' x (1 - d / range)^2 x a weight that is 1 on the
        /// axis and 0 at the edge of the cone. Zero for anything over a kilo, outside the cone or beyond the range.
        /// </summary>
        public static Vector3 PushOn(Vector3 nozzle, Vector3 forward, Vector3 target, float mass, float range, float cone, float pushForce)
        {
            if (mass > MaxPushedMass) return Vector3.zero;
            Vector3 away = target - nozzle;
            float d = away.magnitude;
            if (d < 1e-4f || d > range) return Vector3.zero;
            away /= d;
            float angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(forward.normalized, away), -1f, 1f)) * Mathf.Rad2Deg;
            if (angle > cone) return Vector3.zero;
            float weight = Mathf.Cos(angle / cone * Mathf.PI * 0.5f);
            float falloff = 1f - d / range;
            return away * (pushForce * falloff * falloff * weight);
        }

        /// <summary>Start spraying (button pressed). Nothing happens unless it is in your hands and not empty.</summary>
        public void BeginSpray()
        {
            if (IsSpraying || !IsActive || IsEmpty) return;
            if (grabber != null && grabber.Held != null) return;
            IsSpraying = true;
            if (hands != null) hands.Squeeze(true);
            _decalTimer = 0f;
            Emit(0f);                       // look how far it is first: the stream is as strong as that asks for
            if (_stream == null) return;
            HoldStream();
            _stream.Play(true);
        }

        public void EndSpray()
        {
            bool was = IsSpraying;
            IsSpraying = false;
            if (was && _stream != null) _stream.Stop(true, ParticleSystemStopBehavior.StopEmitting); // what is in the air stays there
            if (was && hands != null) hands.Squeeze(false);
        }

        void Update()
        {
            if (mouseInput) ReadMouse();
            if (!IsSpraying) return;
            if (!IsActive) { EndSpray(); return; }
            float dt = Time.deltaTime;
            SprayLeft = Mathf.Max(0f, SprayLeft - dt);
            if (IsEmpty) { EndSpray(); return; }
            Emit(dt);
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) BeginSpray();
            // A release always counts: the cursor can be freed mid-wind-up (Esc, the weapon menu), and the wind-up must still end.
            if (mouse.leftButton.wasReleasedThisFrame) EndSpray();
        }

        Vector3 Nozzle => viewCamera.transform.position + viewCamera.transform.forward * NozzleAhead;

        void Emit(float dt)
        {
            if (viewCamera == null) return;
            Transform view = viewCamera.transform;
            _decalTimer -= dt;
            if (_decalTimer <= 0f)
            {
                _decalTimer = DecalInterval;
                int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask;
                bool met = Physics.Raycast(view.position, view.forward, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore);
                _aimAt = met ? hit.distance : range;
                if (met)
                {
                    PlaceDecal(hit);
                    if (Visor.Main != null) Visor.Main.Powder(hit.distance); // a wall inside a metre dusts the visor (§6.14)
                }
            }
        }

        /// <summary>
        /// The stream comes out of what you hold and goes where the crosshair points, in both views (the push stays the eye's).
        /// It is a cloud with no collisions, so near a wall it is blown gently enough to end there and not behind it.
        /// </summary>
        void HoldStream()
        {
            Transform view = viewCamera.transform;
            Vector3 aim = view.position + view.forward * _aimAt, from = Nozzle;
            if (hands != null && hands.right != null)
            {
                Vector3 hand = hands.right.transform.position;
                from = hand + (aim - hand).normalized * MouthAhead;
            }
            Vector3 way = aim - from;
            if (Vector3.Dot(way, view.forward) < 0.05f) way = view.forward; // it touches the wall
            _stream.transform.SetPositionAndRotation(from, Quaternion.LookRotation(way));
            float share = Mathf.Clamp(way.magnitude / _fullReach, 0.25f, 1f);
            ParticleSystem.MainModule main = _stream.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(_streamSpeed.constantMin * share, _streamSpeed.constantMax * share);
        }

        void LateUpdate()
        {
            if (IsSpraying && _stream != null && viewCamera != null) HoldStream(); // after the hands have moved
        }

        void PlaceDecal(in RaycastHit hit)
        {
            if (_decals.Count == 0) return;
            GameObject mark = _decals[_nextDecal];
            _nextDecal = (_nextDecal + 1) % _decals.Count; // the oldest mark is the one that goes
            mark.transform.SetParent(null, true);
            mark.transform.SetPositionAndRotation(hit.point + hit.normal * 0.003f,
                Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            mark.SetActive(true);
        }

        void FixedUpdate()
        {
            if (!IsSpraying || viewCamera == null) return;
            Transform view = viewCamera.transform;
            Vector3 nozzle = Nozzle;
            Vector3 forward = view.forward;
            ClothWorld cloth = ClothWorld.Existing;
            if (cloth != null) cloth.Spray(nozzle, forward, range, coneHalfAngle, pushForce, maxPushSpeed); // cloth in the cone is blown too
            StuffingPool stuffing = StuffingPool.Existing;
            if (stuffing != null) stuffing.Sim.Spray(nozzle, forward, range, coneHalfAngle, pushForce, maxPushSpeed, Time.fixedDeltaTime); // and loose stuffing
            float radius = range * Mathf.Tan(coneHalfAngle * Mathf.Deg2Rad) + 0.1f;
            int count;
            while (true)
            {
                count = Physics.OverlapBoxNonAlloc(nozzle + forward * (range * 0.5f), new Vector3(radius, radius, range * 0.5f),
                    _overlaps, Quaternion.LookRotation(forward), Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask, QueryTriggerInteraction.Ignore);
                if (count < _overlaps.Length || _overlaps.Length >= MaxOverlaps) break; // not full: it saw everything (or as much as it ever will)
                _overlaps = new Collider[_overlaps.Length * 2];
            }
            _pushed.Clear();
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = _overlaps[i].attachedRigidbody;
                if (body != null && body.isKinematic && body.TryGetComponent(out CandyPiece candy)) candy.Wake(); // frozen sweets in the cone thaw
                if (body == null || body.isKinematic || body.mass > MaxPushedMass || _pushed.Contains(body)) continue;
                _pushed.Add(body);
                Vector3 push = PushOn(nozzle, forward, body.worldCenterOfMass, body.mass, range, coneHalfAngle, pushForce);
                if (push == Vector3.zero) continue;
                // PhysX adds the push in the next step, so judge the speed it will have then, not the one it has now.
                Vector3 after = body.linearVelocity + push * (Time.fixedDeltaTime / body.mass);
                if (after.magnitude > maxPushSpeed) body.linearVelocity = after.normalized * maxPushSpeed;
                else body.AddForce(push, ForceMode.Force);
            }
        }
    }
}
