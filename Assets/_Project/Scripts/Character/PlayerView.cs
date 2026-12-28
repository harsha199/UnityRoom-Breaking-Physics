using UnityEngine;
#if RAGEROOM_URP
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom
{
    /// <summary>
    /// First or third person. The eye stays where it always was: every swing, throw and grab is aimed and made from it, in
    /// both views, so both hit the same thing just as hard. In third person a second camera looks over the right shoulder and
    /// the eye turns to whatever lies under that camera's crosshair. Changing over takes a quarter of a second and the
    /// crosshair stays on what it was on. With a wall close behind you the camera goes to the eye by itself.
    /// </summary>
    [AddComponentMenu("Rage Room/Player View")]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)] // its LateUpdate comes after the shake (-200) and before the hands take hold (0)
    public sealed class PlayerView : MonoBehaviour
    {
        /// <summary>Where the camera stands from the eye in third person (m): to the right, up, and back along the view.</summary>
        public const float Beside = 0.52f, Above = 0.12f, Behind = 2.25f;

        /// <summary>Seconds from one view to the other.</summary>
        public const float SwitchSeconds = 0.25f;

        /// <summary>The camera keeps this far (m) from walls; more than its near plane's corners need.</summary>
        public const float Clearance = 0.16f;

        const float Far = 30f;              // nothing under the crosshair: the eye looks at a point this far away
        const float Nearest = 0.45f;        // and never crosses its eyes on anything nearer than this
        const float TightIn = 0.50f, TightOut = 0.75f; // less room behind than this: to the eye; more: back out
        const float GlideOut = 3.5f;        // m/s the camera moves away from a wall it has left (towards one: at once)
        const float LagSeconds = 0.06f;     // what is drawn follows the eye this much later, so a jump of the aim is a turn
        const float HeadBehindEye = 0.08f, HeadClear = 0.27f; // nearer to her head than this: drawn from her own eyes
        const float Aside = 0.62f, Over = 0.66f; // she stands at most this far from the middle of the picture (of the way to its edge)
        const float HandsNear = 0.33f, HandsFar = 1.10f; // m from her eye: while the view changes, the weapon goes over to its place before the camera between these
        const float HeldTurnRate = 240f;    // degrees/s the eye may turn to a new point while a loose thing hangs before it
        const float BigThing = 0.8f;        // m: loose things smaller than this don't push the camera

        /// <summary>The view of the one player in the room, or null.</summary>
        public static PlayerView Current { get; private set; }

        /// <summary>Where the player hears from: her own head in both views, so everything sounds the same in both. Null without a camera.</summary>
        public static Transform Ears
        {
            get
            {
                if (Current != null && Current.Eye != null) return Current.Eye.transform;
                Camera cam = Camera.main;
                return cam != null ? cam.transform : null;
            }
        }

        /// <summary>The camera at the player's eyes: where aiming starts, in both views. Drawn from in first person.</summary>
        public Camera Eye { get; private set; }

        /// <summary>The camera over the shoulder; on only while it is drawn from.</summary>
        public Camera Outside { get; private set; }

        /// <summary>0 at the eye, 1 over the shoulder.</summary>
        public float Share { get; private set; }

        /// <summary>The player is drawn as others would see her: whole, with nothing right before the camera.</summary>
        public bool SeenFromOutside { get; private set; }

        /// <summary>The way the body should face (degrees, world), following what the eye looks at.</summary>
        public float BodyYaw { get; private set; }

        /// <summary>How far up or down she looks (degrees, + is down).</summary>
        public float Pitch { get; private set; }

        /// <summary>The point under the crosshair (third person only).</summary>
        public Vector3 Target { get; private set; }

        /// <summary>How the weapon is carried when she is seen from outside, and how her body goes with it.</summary>
        public HeldSway Sway => _sway;

        PlayerController _player;
        Transform _pivot, _node;
        HeldSway _sway;
        bool _tight, _moved;
        float _wide = 1f, _high = 0.7f; // half the picture's width and height, a metre before the camera
        float _side = 1f, _room = Behind;
        float _offYaw, _offPitch;       // from the way the camera looks to the way the eye looks
        float _seenYaw, _seenPitch;     // the same as drawn, a moment later
        float _lookYaw, _lookPitch;
        Vector3 _at, _fromEye;          // where the camera stands, and that from the eye, as last drawn
        static RaycastHit[] s_hits = new RaycastHit[32]; // grows when a query fills it: a hit that doesn't fit could be the wall

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
            if (Outside != null) Outside.enabled = false;
            if (Eye != null) Eye.enabled = true;
        }

        /// <summary>The camera of the picture on screen right now.</summary>
        public Camera Shown => Outside != null && Outside.enabled ? Outside : Eye;

        /// <summary>Called once by the player as it wakes up.</summary>
        public void Set(PlayerController player)
        {
            _player = player;
            Eye = player.viewCamera;
            _pivot = player.cameraPivot;
            _node = Eye != null && Eye.transform.parent != _pivot ? Eye.transform.parent : null; // Camera Shake
            _sway = new HeldSway(player.swing, player.GetComponent<ThrowController>(), player.grabber != null ? player.grabber : player.GetComponent<Grabber>());
            BodyYaw = _lookYaw = player.transform.eulerAngles.y;
            if (Eye == null || _pivot == null) { enabled = false; return; }
            MakeOutside();
            Share = GameSettings.ThirdPerson ? 1f : 0f; // the room opens in the view you left it in
        }

        void MakeOutside()
        {
            var go = new GameObject("Third Person Camera") { tag = "MainCamera" };
            go.transform.SetParent(transform, false);
            Outside = go.AddComponent<Camera>();
            Outside.enabled = false;
            Outside.CopyFrom(Eye);
            Outside.enabled = false;
            Outside.nearClipPlane = 0.05f;
#if RAGEROOM_URP
            UniversalAdditionalCameraData from = Eye.GetUniversalAdditionalCameraData(), to = Outside.GetUniversalAdditionalCameraData();
            to.renderPostProcessing = from.renderPostProcessing;
            to.antialiasing = from.antialiasing;
            to.antialiasingQuality = from.antialiasingQuality;
            to.dithering = from.dithering;
            to.stopNaN = from.stopNaN;
            to.volumeLayerMask = from.volumeLayerMask;
            to.requiresColorTexture = false;
#endif
        }

        /// <summary>The other view (the V key and the phone's button). Remembered.</summary>
        public static void Toggle() => GameSettings.ThirdPerson = !GameSettings.ThirdPerson;

        // ---- before the weapon moves: where the camera stands and what the eye looks at -----------------------------------

        /// <summary>
        /// Called by the player once it has read the input and moved: turns the eye. 'yaw' and 'pitch' are the way the camera
        /// on screen looks; they change here only while the view changes over.
        /// </summary>
        public void Aim(ref float yaw, ref float pitch)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _high = Mathf.Tan(Eye.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _wide = _high * Eye.aspect;
            if (!GameSettings.ThirdPerson && Share <= 0f)
            {
                _offYaw = _offPitch = _seenYaw = _seenPitch = 0f;
                _tight = false;
                _room = Behind;
                _side = 1f;
                _fromEye = Vector3.zero;
                _lookYaw = yaw;
                _lookPitch = pitch;
                _pivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                return;
            }
            Measure(yaw, pitch, dt);
            _tight = _room < (_tight ? TightOut : TightIn);
            float goal = GameSettings.ThirdPerson && !_tight ? 1f : 0f;
            if (Share != goal)
            {
                // the camera moves, and turns so that the crosshair stays where it is
                Vector3 seen = Under(yaw, pitch, EyeAt + Quaternion.Euler(0f, yaw - _lookYaw, 0f) * _fromEye);
                Share = Mathf.MoveTowards(Share, goal, Mathf.Min(Time.unscaledDeltaTime, SwitchSeconds) / SwitchSeconds); // in time also when pictures are slow
                for (int k = 0; k < 4; k++)
                {
                    Vector3 way = seen - Place(yaw, pitch);
                    if (way.sqrMagnitude < 0.01f) break;
                    pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(way.y / way.magnitude, -1f, 1f)) * Mathf.Rad2Deg, -_player.maxPitch, _player.maxPitch);
                    if (way.x * way.x + way.z * way.z > 1e-4f) yaw += Mathf.DeltaAngle(yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
                }
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            _at = Place(yaw, pitch);
            Target = Under(yaw, pitch, _at);
            Converge(yaw, pitch, dt);
            _lookYaw = yaw;
            _lookPitch = pitch;
            _pivot.localRotation = Quaternion.Euler(Mathf.Clamp(pitch + _offPitch, -89f, 89f), _offYaw, 0f);
        }

        Vector3 EyeAt => _pivot.position;

        /// <summary>Turns the eye to the point under the crosshair. Not during a swing: a jump of the aim would add speed to the blow.</summary>
        void Converge(float yaw, float pitch, float dt)
        {
            if (_player.swing != null && _player.swing.IsSwinging) return;
            Vector3 way = Target - EyeAt;
            float level = Mathf.Sqrt(way.x * way.x + way.z * way.z);
            if (way.sqrMagnitude < 1e-4f) return;
            float offYaw = level > 0.02f ? Mathf.DeltaAngle(yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg) : 0f;
            float offPitch = -Mathf.Atan2(way.y, level) * Mathf.Rad2Deg - pitch;
            bool holding = _player.grabber != null && _player.grabber.Held != null;
            float most = holding ? HeldTurnRate * dt : 360f;
            _offYaw = Mathf.MoveTowards(_offYaw, offYaw, most);
            _offPitch = Mathf.MoveTowards(_offPitch, offPitch, most);
        }

        static Vector3 Ahead(float yaw, float pitch) => Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;

        /// <summary>The shoulder the camera looks over, from the eye. With a wall on the right it is higher and nearer the middle.</summary>
        Vector3 Shoulder(float yaw) => Quaternion.Euler(0f, yaw, 0f) * new Vector3(Beside * _side, Above + 0.36f * (1f - _side), 0f);

        /// <summary>How much room there is beside and behind the player. Walls pull the camera in at once and let it out slowly.</summary>
        void Measure(float yaw, float pitch, float dt)
        {
            Quaternion flat = Quaternion.Euler(0f, yaw, 0f);
            Vector3 eye = EyeAt, beside = flat * new Vector3(Beside, Above, 0f);
            float side = Free(eye, beside.normalized, beside.magnitude) / beside.magnitude;
            _side = side < _side ? side : Mathf.MoveTowards(_side, side, dt * GlideOut);
            Vector3 shoulder = Shoulder(yaw);
            float reach = shoulder.magnitude, up = reach > 1e-4f ? Free(eye, shoulder / reach, reach) / reach : 1f;
            float room = Free(eye + shoulder * up, -Ahead(yaw, pitch), Behind);
            _room = room < _room ? room : Mathf.MoveTowards(_room, room, dt * GlideOut);
        }

        /// <summary>
        /// Where the camera stands now. Always reached from the eye through free space, and never further beside or above her
        /// than it stands behind her, or she would be out of the picture with only her weapon left in it.
        /// </summary>
        Vector3 Place(float yaw, float pitch)
        {
            if (Share <= 0f) return EyeAt;
            Vector3 eye = EyeAt, away = -Ahead(yaw, pitch), full = Shoulder(yaw) * Smooth(Mathf.Clamp01(Share * 1.6f)), from = eye;
            float far = _room * Smooth(Share);
            for (int tries = 0; tries < 3; tries++)
            {
                Vector3 shoulder = InPicture(full, far);
                float reach = shoulder.magnitude;
                if (reach > 1e-4f) shoulder *= Free(eye, shoulder / reach, reach) / reach;
                from = eye + shoulder;
                float free = Free(from, away, far);
                if (free >= far - 0.01f) break;
                far = free;
            }
            return from + away * far;
        }

        /// <summary>The way from the eye to the shoulder, cut to what keeps her in the picture from this far behind.</summary>
        Vector3 InPicture(Vector3 shoulder, float behind)
        {
            var level = new Vector2(shoulder.x, shoulder.z);
            float most = Aside * _wide * behind, aside = level.magnitude;
            if (aside > most) level *= most / aside;
            return new Vector3(level.x, Mathf.Min(shoulder.y, Over * _high * behind), level.y);
        }

        /// <summary>How far a ball the size of the camera's clearance can go this way before something it must not enter.</summary>
        float Free(Vector3 from, Vector3 way, float far)
        {
            if (far <= 1e-4f) return 0f;
            int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask & ~RageRoomLayers.DebrisMask;
            int n;
            while ((n = Physics.SphereCastNonAlloc(from, Clearance, way, s_hits, far, mask, QueryTriggerInteraction.Ignore)) == s_hits.Length) s_hits = new RaycastHit[n * 2];
            float free = far;
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].distance >= free) continue;
                Collider c = s_hits[i].collider;
                if (c.transform.root == transform.root) continue;
                Rigidbody body = c.attachedRigidbody;
                if (body != null && !body.isKinematic)
                {
                    Vector3 size = c.bounds.size;
                    if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < BigThing) continue; // a bottle passes before the camera, a cupboard doesn't
                }
                if (s_hits[i].distance <= 0f && s_hits[i].point == Vector3.zero && Overlooked(c, from, way)) continue;
                free = Mathf.Max(0f, s_hits[i].distance);
            }
            return free;
        }

        /// <summary>The ball already touches this as it sets off (a shelf at head height): only a way deeper into it is barred.</summary>
        static bool Overlooked(Collider c, Vector3 from, Vector3 way)
        {
            var mesh = c as MeshCollider;
            Vector3 near = mesh != null && !mesh.convex ? c.bounds.ClosestPoint(from) : c.ClosestPoint(from);
            Vector3 to = near - from;
            return to.sqrMagnitude > 1e-6f && Vector3.Dot(to, way) <= 0f;
        }

        /// <summary>What lies under the crosshair: the first thing beyond the player's own eyes.</summary>
        Vector3 Under(float yaw, float pitch, Vector3 camera)
        {
            MeleeWeapon weapon = _player.swing != null ? _player.swing.Current : null;
            int mask = weapon != null ? (int)weapon.hitMask : Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask & ~RageRoomLayers.DebrisMask;
            return Beyond(new Ray(camera, Ahead(yaw, pitch)), mask, QueryTriggerInteraction.Ignore);
        }

        Vector3 Beyond(Ray ray, int mask, QueryTriggerInteraction triggers)
        {
            Vector3 from = ray.origin + ray.direction * Mathf.Max(0f, Vector3.Dot(EyeAt - ray.origin, ray.direction));
            Rigidbody held = _player.grabber != null ? _player.grabber.Held : null;
            float far = Far;
            if (held == null)
            {
                if (Physics.Raycast(from, ray.direction, out RaycastHit hit, Far, mask, triggers)) far = hit.distance;
            }
            else
            {
                int n;
                while ((n = Physics.RaycastNonAlloc(from, ray.direction, s_hits, Far, mask, triggers)) == s_hits.Length) s_hits = new RaycastHit[n * 2];
                for (int i = 0; i < n; i++)
                    if (s_hits[i].distance < far && s_hits[i].rigidbody != held) far = s_hits[i].distance;
            }
            return from + ray.direction * Mathf.Max(far, Nearest);
        }

        /// <summary>
        /// The ray from the eye to what is at this place of the screen (a tap, or E at the middle): what you reach for is
        /// what you see there, and your reach is measured from yourself in both views.
        /// </summary>
        public Ray Reaching(Vector2 screenPosition, int mask, QueryTriggerInteraction triggers)
        {
            Ray ray = Shown.ScreenPointToRay(screenPosition);
            if (Share <= 0f) return ray;
            Vector3 eye = EyeAt;
            return new Ray(eye, (Beyond(ray, mask, triggers) - eye).normalized);
        }

        /// <summary>
        /// Physics steps run before the next update, while the held things still are where they were drawn. What pulls and
        /// sprays in them (a grabbed thing, the extinguisher) must start from the eye itself, as in first person.
        /// </summary>
        void FixedUpdate()
        {
            if (!_moved) return;
            _moved = false;
            _node.localPosition = Vector3.zero;
            _node.localRotation = Quaternion.identity;
        }

        // ---- after everything has moved: what is drawn --------------------------------------------------------------------

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _sway.Step(Time.deltaTime);
            if (Visor.Main != null) Visor.Main.Covered = Share > 0f;
            if (Share <= 0f)
            {
                SeenFromOutside = false;
                BodyYaw = _lookYaw;
                Pitch = _lookPitch;
                if (Outside.enabled || !Eye.enabled) Draw(Eye, Outside);
                return;
            }
            // the eye as drawn: where it looks now, a moment later
            float ease = 1f - Mathf.Exp(-dt / LagSeconds);
            _seenYaw = Mathf.Lerp(_seenYaw, _offYaw, ease);
            _seenPitch = Mathf.Lerp(_seenPitch, _offPitch, ease);
            BodyYaw = _lookYaw + Mathf.Clamp(_seenYaw, -25f, 25f);
            Pitch = _lookPitch + _seenPitch;

            Quaternion shake = _node != null ? _node.localRotation : Quaternion.identity, look = Quaternion.Euler(_lookPitch, _lookYaw, 0f);
            Vector3 shaken = _node != null ? _node.localPosition : Vector3.zero;
            _at = Place(_lookYaw, _lookPitch); // the player may have moved since
            _fromEye = _at - EyeAt;
            Outside.transform.SetPositionAndRotation(_at + look * shaken, look * shake);
            Outside.fieldOfView = Eye.fieldOfView;
            if (!Outside.enabled || Eye.enabled) Draw(Outside, Eye);

            Vector3 head = EyeAt - Quaternion.Euler(0f, BodyYaw, 0f) * new Vector3(0f, 0f, HeadBehindEye);
            SeenFromOutside = IsBefore(Outside.transform, head, SeenFromOutside ? HeadClear : HeadClear + 0.04f, SeenFromOutside ? 0.98f : 0.92f);
            if (_node == null) return;
            _moved = true;
            // what hangs from the eye (weapon, hands) is drawn where it belongs; the shake's node goes back to rest before the next update
            Vector3 there = Outside.transform.position;
            Quaternion turned = Outside.transform.rotation;
            float hers = 0f;
            if (SeenFromOutside) hers = Mathf.Lerp(Smooth(Mathf.Clamp01((_fromEye.magnitude - HandsNear) / (HandsFar - HandsNear))), 1f, Smooth(Mathf.Clamp01(Share * 4f - 3f)));
            if (hers > 0f)
            {
                float pitch = _lookPitch + _seenPitch, yaw = _lookYaw + _seenYaw;
                pitch *= 1f - HeldSway.Level * _sway.Free;
                there = Vector3.Lerp(there, EyeAt + Quaternion.Euler(0f, yaw, 0f) * _sway.Offset, hers);
                turned = Quaternion.Slerp(turned, Quaternion.Euler(pitch, yaw, 0f), hers);
            }
            _node.SetPositionAndRotation(there, turned);
        }

        /// <summary>Her eye is in the picture (this share of the way to its edges) and her head this far from the camera.</summary>
        bool IsBefore(Transform cam, Vector3 head, float clear, float share)
        {
            if ((cam.position - head).sqrMagnitude < clear * clear) return false;
            Vector3 eye = Quaternion.Inverse(cam.rotation) * (EyeAt - cam.position);
            return eye.z > 0f && Mathf.Abs(eye.x) < eye.z * _wide * share && Mathf.Abs(eye.y) < eye.z * _high * share;
        }

        static void Draw(Camera on, Camera off)
        {
            off.enabled = false;
            on.enabled = true;
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
