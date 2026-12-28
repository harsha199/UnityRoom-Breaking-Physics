using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// A machine's wheels on their shafts. One shaft's angle turns every wheel by its tooth count: no motors, and no teeth
    /// pushing teeth. A knock, or the machine's own road wheels, turns that shaft; it coasts to a stop. Knock a wheel out
    /// and every wheel after it stops, while the ones before it go on. A leg or a wing swings with one of the wheels.
    /// </summary>
    /// <remarks>
    /// The item builder fills it from the "machine" block of the item's manifest. The wheels are parts of the whole item
    /// while it stands, and the same pieces on its own body once something has come off; a piece that leaves keeps the
    /// place and the spin it had.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Breakable))]
    public sealed class GearTrain : MonoBehaviour
    {
        [System.Serializable]
        public struct Wheel
        {
            [Tooltip("Its mesh in the whole item.")]
            public Transform part;
            [Tooltip("Its piece once the item is in pieces.")]
            public int piece;
            [Tooltip("Where its shaft is and which way it points, in the item's own space.")]
            public Vector3 centre, axis;
            [Tooltip("Teeth. A crank or a pulley on a shaft has none.")]
            public int teeth;
            [Tooltip("The wheel that turns it, which must come before it in the list. -1 = it is on the driving shaft.")]
            public int drivenBy;
            [Tooltip("On the same shaft as the wheel that turns it, rather than meshing with it.")]
            public bool sameShaft;
            [Tooltip("The machine stands on it and rolls.")]
            public bool onFloor;
        }

        /// <summary>A part that swings to and fro as a wheel goes round: a leg, a wing.</summary>
        [System.Serializable]
        public struct Swing
        {
            [Tooltip("Its mesh in the whole item.")]
            public Transform part;
            [Tooltip("The pieces it is made of once the item is in pieces.")]
            public int[] pieces;
            [Tooltip("Where its hinge is and which way it points, in the item's own space, as it was modelled.")]
            public Vector3 centre, axis;
            [Tooltip("The wheel that swings it.")]
            public int drivenBy;
            [Tooltip("The swinging part that carries it, which must come before it in the list (a shin on a thigh). -1 = the item itself.")]
            public int carriedBy;
            [Tooltip("How far it stands from where it was modelled, in degrees, at even steps through one turn of its wheel.")]
            public float[] angles;
        }

        public Wheel[] wheels = new Wheel[0];
        public Swing[] swings = new Swing[0];

        [Tooltip("How fast a knock sets the driving shaft turning: degrees a second for every m/s the machine is knocked by. 0 = knocks don't turn it.")]
        [Min(0f)] public float joltSpin;

        [Tooltip("How quickly it runs down, degrees a second lost every second.")]
        [Min(1f)] public float slowing = 120f;

        [Tooltip("The machine runs on road wheels of this radius, in metres, fixed to the driving shaft: moving it turns the shaft. 0 = it doesn't.")]
        [Min(0f)] public float roadWheelRadius;

        /// <summary>The fastest a knock can turn the driving shaft, degrees a second.</summary>
        public const float MaxSpin = 720f;

        Breakable _breakable;
        FragmentSet _set;              // its pieces, once something has come off
        float[] _ratio = new float[0]; // turns of each wheel for one turn of the driving shaft
        float[] _angle = new float[0];
        bool[] _runs = new bool[0];
        bool[] _told = new bool[0], _toldSwing = new bool[0]; // stands where it was told to (a clock's hands), not where the wheels put it
        Vector3[] _restPosition = new Vector3[0];
        Quaternion[] _restRotation = new Quaternion[0];
        bool[] _swinging = new bool[0];
        float[] _bend = new float[0];           // how far each swinging part stands from where it was modelled, degrees
        Vector3[] _swingPosition = new Vector3[0], _swingRest = new Vector3[0];
        Quaternion[] _swingRotation = new Quaternion[0], _swingRestRotation = new Quaternion[0];
        double _turned, _shown;        // the driving shaft, degrees since the start
        float _spin, _roadSpin;        // degrees a second: from knocks, and from rolling along
        Vector3 _velocity;

        /// <summary>How far the driving shaft has turned since the start, in degrees.</summary>
        public double Turned => _turned;

        /// <summary>How fast the driving shaft turns now, degrees a second.</summary>
        public float Speed => _spin + _roadSpin;

        /// <summary>How far wheel <paramref name="i"/> stands from where it was modelled, in degrees.</summary>
        public float AngleOf(int i) => _angle[i];

        /// <summary>Whether wheel <paramref name="i"/> is still in place, and so is every wheel between it and the driving shaft.</summary>
        public bool Runs(int i) => _runs[i];

        /// <summary>Whether swinging part <paramref name="i"/> still moves with its wheel.</summary>
        public bool Swings(int i) => _swinging[i];

        /// <summary>How far swinging part <paramref name="i"/> stands from where it was modelled, in degrees.</summary>
        public float BendOf(int i) => _bend[i];

        /// <summary>It still stands on every wheel it had on the floor.</summary>
        public bool OnItsWheels
        {
            get
            {
                bool any = false;
                for (int i = 0; i < wheels.Length; i++)
                {
                    if (!wheels[i].onFloor) continue;
                    if (_set != null && !Here(_set.PieceAt(wheels[i].piece))) return false;
                    any = true;
                }
                return any;
            }
        }

        /// <summary>Turns of wheel <paramref name="i"/> for one turn of the driving shaft; negative = the other way round.</summary>
        public float Ratio(int i) => _ratio[i];

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            int n = wheels.Length;
            _ratio = new float[n];
            _angle = new float[n];
            _runs = new bool[n];
            _told = new bool[n];
            _restPosition = new Vector3[n];
            _restRotation = new Quaternion[n];
            Quaternion toItem = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < n; i++)
            {
                Wheel w = wheels[i];
                _runs[i] = true;
                _ratio[i] = 1f;
                if (w.drivenBy >= 0)
                {
                    Wheel d = wheels[w.drivenBy];
                    float same = Vector3.Dot(w.axis, d.axis) < 0f ? -1f : 1f;
                    _ratio[i] = _ratio[w.drivenBy] * same * (w.sameShaft ? 1f : -(float)d.teeth / Mathf.Max(1, w.teeth));
                }
                if (w.part == null) continue;
                _restPosition[i] = transform.InverseTransformPoint(w.part.position);
                _restRotation[i] = toItem * w.part.rotation;
            }
            int s = swings.Length;
            _swinging = new bool[s];
            _toldSwing = new bool[s];
            _bend = new float[s];
            _swingPosition = new Vector3[s];
            _swingRotation = new Quaternion[s];
            _swingRest = new Vector3[s];
            _swingRestRotation = new Quaternion[s];
            for (int i = 0; i < s; i++)
            {
                _swinging[i] = true;
                _swingRotation[i] = Quaternion.identity;
                if (swings[i].part == null) continue;
                _swingRest[i] = transform.InverseTransformPoint(swings[i].part.position);
                _swingRestRotation[i] = toItem * swings[i].part.rotation;
            }
        }

        void OnEnable()
        {
            _breakable.InPieces += OnInPieces;
            _breakable.Separated += OnSeparated;
            _breakable.Restored += OnRestored;
        }

        void OnDisable()
        {
            _breakable.InPieces -= OnInPieces;
            _breakable.Separated -= OnSeparated;
            _breakable.Restored -= OnRestored; // Reset room switches it on again first
        }

        /// <summary>Turns the driving shaft by this much, now.</summary>
        public void Turn(double degrees) => _turned += degrees;

        /// <summary>Sets the driving shaft going; it coasts to a stop.</summary>
        public void Spin(float degreesPerSecond) => _spin = Mathf.Clamp(_spin + degreesPerSecond, -MaxSpin, MaxSpin);

        /// <summary>Puts wheel <paramref name="i"/> this far from where it was modelled, in degrees, whatever the wheels do (at the next <see cref="Show"/>).</summary>
        internal void Tell(int i, float degrees) { _told[i] = true; _angle[i] = degrees; }

        /// <summary>The same for swinging part <paramref name="i"/>.</summary>
        internal void TellSwing(int i, float degrees) { _toldSwing[i] = true; _bend[i] = degrees; }

        /// <summary>Turns the driving shaft so that wheel <paramref name="i"/> stands this far from where it was modelled, and shows everything.</summary>
        internal void ShowWith(int i, double degrees)
        {
            _turned = degrees / _ratio[i];
            Show();
        }

        void FixedUpdate()
        {
            Rigidbody body = _breakable.Body;
            _roadSpin = 0f;
            if (body == null || body.isKinematic || body.IsSleeping()) { _velocity = Vector3.zero; return; }
            Vector3 velocity = body.linearVelocity;
            float dt = Time.fixedDeltaTime;
            if (joltSpin > 0f)
            {
                // The frame is knocked and the wheels lag behind. Falling, or the floor stopping a fall that has only just begun, is no knock.
                Vector3 change = velocity - _velocity;
                float knock = change.magnitude - Physics.gravity.magnitude * dt * 1.1f;
                if (knock > 0f) Spin(knock * joltSpin * (Vector3.Dot(change, transform.right) < 0f ? -1f : 1f));
            }
            if (roadWheelRadius > 0f)
            {
                _roadSpin = Vector3.Dot(velocity, transform.forward) / roadWheelRadius * Mathf.Rad2Deg;
                _turned += _roadSpin * dt;
            }
            _velocity = velocity;
        }

        void Update()
        {
            if (_spin != 0f)
            {
                _turned += _spin * Time.deltaTime;
                _spin = Mathf.MoveTowards(_spin, 0f, slowing * Time.deltaTime);
            }
            if (_turned != _shown) Show();
        }

        void Show()
        {
            _shown = _turned;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!_runs[i]) continue; // stands where it stopped
                if (!_told[i]) _angle[i] = (float)(_turned * _ratio[i] % 360.0);
                Quaternion turn = Quaternion.AngleAxis(_angle[i], wheels[i].axis);
                Vector3 centre = wheels[i].centre;
                if (_set != null)
                {
                    Fragment f = _set.PieceAt(wheels[i].piece);
                    if (f != null) f.MoveTo(centre + turn * (f.AuthoredPosition - centre), turn * f.AuthoredRotation);
                }
                else if (wheels[i].part != null)
                {
                    wheels[i].part.SetPositionAndRotation(transform.TransformPoint(centre + turn * (_restPosition[i] - centre)),
                                                          transform.rotation * (turn * _restRotation[i]));
                }
            }
            for (int i = 0; i < swings.Length; i++) ShowSwing(i);
        }

        void ShowSwing(int i)
        {
            Swing s = swings[i];
            if (_swinging[i] && !_toldSwing[i]) _bend[i] = Bend(s.angles, _angle[s.drivenBy]);
            // Its own swing about its hinge, then whatever the part that carries it does.
            Quaternion turn = Quaternion.AngleAxis(_bend[i], s.axis);
            Vector3 move = s.centre - turn * s.centre;
            if (s.carriedBy >= 0)
            {
                move = _swingRotation[s.carriedBy] * move + _swingPosition[s.carriedBy];
                turn = _swingRotation[s.carriedBy] * turn;
            }
            _swingPosition[i] = move;
            _swingRotation[i] = turn;
            if (_set == null)
            {
                if (s.part != null)
                    s.part.SetPositionAndRotation(transform.TransformPoint(move + turn * _swingRest[i]), transform.rotation * (turn * _swingRestRotation[i]));
                return;
            }
            for (int k = 0; k < s.pieces.Length; k++)
            {
                Fragment f = _set.PieceAt(s.pieces[k]);
                if (Here(f)) f.MoveTo(move + turn * f.AuthoredPosition, turn * f.AuthoredRotation);
            }
        }

        static float Bend(float[] angles, float wheelAngle)
        {
            if (angles == null || angles.Length == 0) return 0f;
            float at = Mathf.Repeat(wheelAngle / 360f, 1f) * angles.Length;
            int k = Mathf.Min((int)at, angles.Length - 1);
            return Mathf.Lerp(angles[k], angles[(k + 1) % angles.Length], at - k);
        }

        /// <summary>Still part of the machine, not a loose piece.</summary>
        bool Here(Fragment f) => f != null && f.Group == null && f.transform.parent == transform;

        void OnInPieces(FragmentSet set)
        {
            _set = set;
            Show(); // its pieces are where they were modelled; the machine has turned since
        }

        void OnSeparated(Breakable whole, BreakEvent e)
        {
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!_runs[i]) continue;
                Fragment f = _set != null ? _set.PieceAt(wheels[i].piece) : null;
                bool here = Here(f);
                _runs[i] = here && (wheels[i].drivenBy < 0 || _runs[wheels[i].drivenBy]);
                if (here || f == null || f.Group == null || f.Group.Body.isKinematic) continue;
                f.Group.Body.angularVelocity += f.Group.transform.rotation * wheels[i].axis * (Speed * _ratio[i] * Mathf.Deg2Rad); // it goes on turning
            }
            for (int i = 0; i < swings.Length; i++)
            {
                Swing s = swings[i];
                if (!_swinging[i]) continue;
                bool any = false;
                for (int k = 0; k < s.pieces.Length && !any; k++) any = _set != null && Here(_set.PieceAt(s.pieces[k]));
                _swinging[i] = any && _runs[s.drivenBy] && (s.carriedBy < 0 || _swinging[s.carriedBy]);
            }
        }

        void OnRestored(Breakable whole)
        {
            _set = null;
            _turned = 0.0;
            _spin = _roadSpin = 0f;
            _velocity = Vector3.zero;
            for (int i = 0; i < _runs.Length; i++) _runs[i] = true;
            for (int i = 0; i < _swinging.Length; i++) _swinging[i] = true;
            Show();
        }
    }
}
