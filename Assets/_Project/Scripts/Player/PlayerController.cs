using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RageRoom
{
    /// <summary>
    /// First-person walking and looking for a small room.
    /// Desktop: WASD/arrows to walk, mouse to look (click to capture the cursor, Esc to release),
    /// 1-5 to switch weapons, V to change between first and third person, E to take the weapon you're looking at off the rack, or to pick up anything loose (E again drops it).
    /// Touch: drag on the left half to walk (a virtual stick that starts where your thumb lands),
    /// drag on the right half to look, quick-tap the right half to grab a weapon from the rack.
    /// Walking into loose objects shoves them, as a person would.
    /// </summary>
    [AddComponentMenu("Rage Room/Player Controller")]
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-10)] // move the camera before the weapon sweeps its hits
    public class PlayerController : MonoBehaviour
    {
        [Tooltip("Child that holds the camera; it tilts up and down.")]
        public Transform cameraPivot;

        public Camera viewCamera;
        public SwingController swing;

        [Tooltip("Takes the weapon when you press its number key, turn the wheel or take one off the rack. Leave empty to use only the swing controller's own loadout.")]
        public Arsenal arsenal;

        [Tooltip("Picks up what you look at when you press E (or tap it). Leave empty to only take weapons off the rack.")]
        public Grabber grabber;

        [Tooltip("The weapon menu: while it is open a click is for its cards, so the mouse is not captured again. Optional.")]
        public WeaponMenu menu;

        [Header("Movement")]
        [Min(0f)] public float walkSpeed = 2.75f;

        /// <summary>Scales walking: the pool sets 0.6 while you wade. Only <see cref="Wading"/> writes it.</summary>
        [System.NonSerialized] public float speedMultiplier = 1f;

        public float gravity = -9.81f;

        [Tooltip("Hardest shove (impulse in Ns, per contact) you give a loose object you walk into. 4 is roughly a person leaning on it.")]
        [Min(0f)] public float pushImpulse = 4f;

        [Tooltip("Most force you lean on something with (N). Enough to slide a chair, not enough to overturn a table through it.")]
        [Min(0f)] public float pushForce = 80f;

        [Header("Looking")]
        [Tooltip("Degrees per pixel of mouse movement.")]
        [Min(0f)] public float mouseSensitivity = 0.12f;

        [Tooltip("Degrees per pixel of finger movement, scaled to a 1080-pixel-tall screen.")]
        [Min(0f)] public float touchSensitivity = 0.18f;

        [Range(10f, 89f)] public float maxPitch = 80f;

        [Header("Interaction")]
        [Tooltip("How far you can reach to take a weapon off the rack (m).")]
        [Min(0.1f)] public float reach = 2.5f;

        CharacterController _controller;
        float _yaw;
        float _pitch;
        float _verticalSpeed;
        int _moveFinger = -1;
        int _lookFinger = -1;
        Vector2 _moveOrigin;
        Vector2 _extraLook;
        Vector3 _home;
        float _homeYaw, _homePitch;
        bool _started;
        /// <summary>The one player in the room, for Reset room.</summary>
        public static PlayerController Current { get; private set; }

        const float FallLimit = 3f; // m below the start: nothing in a room is that low
        float _lookStartTime;
        float _lookTravel;
        PlayerView _view;
        PointerEventData _pointerData;
        EventSystem _pointerDataOwner;
        readonly List<RaycastResult> _uiHits = new List<RaycastResult>();

        public bool StickHeld => _moveFinger >= 0;
        public Vector2 StickOrigin => _moveOrigin;
        public Vector2 StickValue { get; private set; }

        /// <summary>Pick up or work whatever is in the middle of the view (the phone's Grab button).</summary>
        public void Interact() => TryInteract(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));

        /// <summary>Turn the view by a finger movement in screen pixels (used by the swing button while it's held).</summary>
        public void AddLook(Vector2 pixels) => _extraLook += pixels;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
            if (RageRoomLayers.Player >= 0) gameObject.layer = RageRoomLayers.Player;
            if (PlayerBody.Attach(this)) _view = GetComponent<PlayerView>(); // rooms built before there was a character get it too
        }

        void OnEnable()
        {
            Current = this;
            EnhancedTouchSupport.Enable();
            PairFriction.Person(GetComponent<CharacterController>()); // you are not an immovable wall to the physics
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            EnhancedTouchSupport.Disable();
        }

        /// <summary>Back to where the room began, facing the same way.</summary>
        public void ReturnToStart()
        {
            if (!_started) return;
            _controller.enabled = false; // or it overrides the move
            transform.position = _home;
            _controller.enabled = true;
            _yaw = _homeYaw;
            _pitch = _homePitch;
            _verticalSpeed = 0f;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        void Start()
        {
            _yaw = transform.eulerAngles.y;
            if (cameraPivot != null)
            {
                float x = cameraPivot.localEulerAngles.x;
                _pitch = x > 180f ? x - 360f : x;
            }
            _home = transform.position;
            _homeYaw = _yaw;
            _homePitch = _pitch;
            _started = true;
        }

        void Update()
        {
            if (_started && transform.position.y < _home.y - FallLimit)
            {
                ReturnToStart();
                return;
            }
            Vector2 move = Vector2.zero;
            Vector2 look = Vector2.zero;
            ReadKeyboardAndMouse(ref move, ref look);
            ReadTouches(ref move, ref look);

            look *= GameSettings.LookSensitivity;
            if (GameSettings.InvertY) look.y = -look.y;
            _yaw += look.x;
            _pitch = Mathf.Clamp(_pitch - look.y, -maxPitch, maxPitch);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (_view == null && cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            Vector3 wish = transform.right * move.x + transform.forward * move.y;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            if (_controller.isGrounded && _verticalSpeed < 0f) _verticalSpeed = -1f;
            _verticalSpeed += gravity * Time.deltaTime;
            _controller.Move((wish * (walkSpeed * speedMultiplier) + Vector3.up * _verticalSpeed) * Time.deltaTime);
            if (_view != null) _view.Aim(ref _yaw, ref _pitch); // in third person your eyes turn to what is under the crosshair
        }

        const float FreeShoveMass = 2f; // kg: up to this a thing moves at your walking pace
        const float SteadyReach = 1.6f; // m
        const float FlickMass = 1f;     // kg: this light, one touch brings it up to speed


        // Unity calls this while the capsule is pressed against something during Move().
        readonly OncePerStep _pushed = new OncePerStep(), _pushedHung = new OncePerStep();

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Rigidbody body = hit.rigidbody;
            if (body == null || body.isKinematic || pushImpulse <= 0f) return;
            if (hit.moveDirection.y < -0.3f) return; // standing on it, not walking into it

            Vector3 direction = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
            if (direction.sqrMagnitude < 1e-4f) return;
            direction.Normalize();

            Breakable thing = Breakable.Of(hit.collider);
            if (thing != null)
            {
                thing.Shoved();
                RealWorldPhysics world = RealWorldPhysics.Instance;
                if (world != null) world.SteadyHeavyNear(hit.point, SteadyReach);
            }

            // Bring it up to speed, never faster, and never with more force than a person can lean. Light things go at
            // walking pace; heavier ones only creep, or leaning on a table would launch it into the wall behind.
            float pace = walkSpeed * speedMultiplier;
            float speed = pace * Mathf.Min(1f, FreeShoveMass / Mathf.Max(body.mass, 0.001f));
            if (body.TryGetComponent(out RealBody real)) speed = Mathf.Max(speed, Mathf.Min(pace, real.wheeledSpeed)); // on wheels it rolls along with you
            // No higher than its middle, so it slides instead of tipping over.
            Vector3 at = hit.point;
            at.y = Mathf.Min(at.y, body.worldCenterOfMass.y);

            // A hung thing is light and free to turn: push the touched point to walking pace, or it spins away. Its new
            // speed only shows after the next physics step, so it gets one push per step.
            bool hung = body.TryGetComponent(out ConfigurableJoint _);
            if (!(hung ? _pushedHung.First(body, Time.fixedTime) : _pushed.First(body, Time.time))) return;
            float most = body.mass <= FlickMass ? pushImpulse : Mathf.Min(pushImpulse, pushForce * Time.deltaTime);
            float impulse = hung
                ? Shove.Impulse(speed, Vector3.Dot(body.GetPointVelocity(at), direction),
                    1f / ImpactPhysics.InverseEffectiveMass(body, at, direction), most)
                : Shove.Impulse(speed, Vector3.Dot(body.linearVelocity, direction), body.mass, most);
            if (impulse <= 0f) return;
            body.AddForceAtPosition(direction * impulse, at, ForceMode.Impulse);
        }

        void ReadKeyboardAndMouse(ref Vector2 move, ref Vector2 look)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1f;

                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                if (keyboard.eKey.wasPressedThisFrame && !MenuState.AnyOpen)
                {
                    if (grabber != null && grabber.Held != null) grabber.Drop(); // E puts down what you hold
                    else TryInteract(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
                }
                if (_view != null && keyboard.vKey.wasPressedThisFrame && !MenuState.AnyOpen) PlayerView.Toggle();
                if (MenuState.AnyOpen) { }
                else if (arsenal != null) ReadNumberKeys(keyboard);
                else if (swing != null) // a scene without an arsenal: keys 1-5 take the first five swung weapons
                {
                    if (keyboard.digit1Key.wasPressedThisFrame) swing.Equip(0);
                    if (keyboard.digit2Key.wasPressedThisFrame) swing.Equip(1);
                    if (keyboard.digit3Key.wasPressedThisFrame) swing.Equip(2);
                    if (keyboard.digit4Key.wasPressedThisFrame) swing.Equip(3);
                    if (keyboard.digit5Key.wasPressedThisFrame) swing.Equip(4);
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse == null || Application.isMobilePlatform) return;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                // Capture the cursor when the click is *released*, so the capturing click doesn't also start a swing.
                if (mouse.leftButton.wasReleasedThisFrame && (menu == null || !menu.IsOpen) && !IsOverUI(mouse.position.ReadValue()))
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                return;
            }
            // Mouse delta is already "pixels moved this frame": don't multiply it by deltaTime.
            look += mouse.delta.ReadValue() * mouseSensitivity;

            // The wheel goes round the arsenal: towards you is the next weapon, away from you the one before.
            float wheel = mouse.scroll.ReadValue().y;
            if (arsenal != null && Mathf.Abs(wheel) > 0.01f) arsenal.Cycle(wheel < 0f ? 1 : -1);
        }

        /// <summary>Keys 1-9 and 0 take the weapons in <see cref="Arsenal.NumberKeyOrder"/>.</summary>
        void ReadNumberKeys(Keyboard keyboard)
        {
            UnityEngine.InputSystem.Controls.KeyControl[] keys = _numberKeys ?? (_numberKeys = new[]
            {
                keyboard.digit1Key, keyboard.digit2Key, keyboard.digit3Key, keyboard.digit4Key, keyboard.digit5Key,
                keyboard.digit6Key, keyboard.digit7Key, keyboard.digit8Key, keyboard.digit9Key, keyboard.digit0Key,
            });
            for (int i = 0; i < keys.Length && i < Arsenal.NumberKeyOrder.Length; i++)
                if (keys[i].wasPressedThisFrame) arsenal.Equip(Arsenal.NumberKeyOrder[i]);
        }

        void ReadTouches(ref Vector2 move, ref Vector2 look)
        {
            float lookScale = touchSensitivity * 1080f / Mathf.Max(1f, Screen.height);

            // Dragging on the swing button also turns the view.
            look += _extraLook * lookScale;
            _extraLook = Vector2.zero;

            if (_moveFinger < 0) StickValue = Vector2.zero;
            if (!EnhancedTouchSupport.enabled) return;
            float stickRadius = Mathf.Max(40f, Screen.height * 0.12f);

            var touches = ETouch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                ETouch touch = touches[i];
                int id = touch.touchId;
                switch (touch.phase)
                {
                    case InputTouchPhase.Began:
                        if (IsOverUI(touch.screenPosition)) break; // the swing button handles its own touches
                        if ((touch.screenPosition.x < Screen.width * 0.5f) != GameSettings.LeftHanded) // the walking thumb is the left one (the right one if left-handed)
                        {
                            if (_moveFinger < 0)
                            {
                                _moveFinger = id;
                                _moveOrigin = touch.screenPosition;
                            }
                        }
                        else if (_lookFinger < 0)
                        {
                            _lookFinger = id;
                            _lookStartTime = Time.unscaledTime;
                            _lookTravel = 0f;
                        }
                        break;

                    case InputTouchPhase.Moved:
                    case InputTouchPhase.Stationary:
                        if (id == _moveFinger)
                        {
                            StickValue = Vector2.ClampMagnitude((touch.screenPosition - _moveOrigin) / stickRadius, 1f);
                            move += StickValue;
                        }
                        else if (id == _lookFinger)
                        {
                            look += touch.delta * lookScale;
                            _lookTravel += touch.delta.magnitude;
                        }
                        break;

                    case InputTouchPhase.Ended:
                    case InputTouchPhase.Canceled:
                        if (id == _moveFinger)
                        {
                            _moveFinger = -1;
                            StickValue = Vector2.zero;
                        }
                        else if (id == _lookFinger)
                        {
                            // A quick tap (not a drag) grabs whatever weapon is under your finger.
                            if (Time.unscaledTime - _lookStartTime < 0.3f && _lookTravel < 20f && (grabber == null || grabber.Held == null)) TryInteract(touch.screenPosition);
                            _lookFinger = -1;
                        }
                        break;
                }
            }
        }

        UnityEngine.InputSystem.Controls.KeyControl[] _numberKeys;

        bool IsOverUI(Vector2 screenPosition)
        {
            EventSystem events = EventSystem.current;
            if (events == null) return false;
            if (_pointerData == null || _pointerDataOwner != events)
            {
                _pointerData = new PointerEventData(events);
                _pointerDataOwner = events;
            }
            _pointerData.position = screenPosition;
            _uiHits.Clear();
            events.RaycastAll(_pointerData, _uiHits);
            return _uiHits.Count > 0;
        }

        void TryInteract(Vector2 screenPosition)
        {
            if (viewCamera == null) return;
            int mask = Physics.DefaultRaycastLayers & ~RageRoomLayers.PlayerMask;
            Ray ray = _view != null ? _view.Reaching(screenPosition, mask, QueryTriggerInteraction.Collide) : viewCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Collide))
            {
                var pickup = hit.collider.GetComponentInParent<WeaponPickup>();
                if (pickup != null)
                {
                    if (arsenal != null) arsenal.Equip(pickup.weaponIndex);
                    else if (swing != null) swing.Equip(pickup.weaponIndex);
                    return;
                }
                var door = hit.collider.GetComponentInParent<DishwasherDoor>();
                if (door != null)
                {
                    door.Open(); // E at the dishwasher's door lets the latch go
                    return;
                }
            }
            if (grabber != null) grabber.TryGrab(ray); // anything else loose and light enough
        }
    }
}
