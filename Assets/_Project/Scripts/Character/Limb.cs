using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One arm or leg: two bones that reach a point, bending towards a side. The roll along the upper bone is shared with its
    /// twist bone, so shoulder and thigh never wring like a cloth.
    /// </summary>
    public sealed class Limb
    {
        readonly BodyRig _rig;
        readonly int _upper, _upperTwist, _lower, _end;
        readonly Vector3 _u0, _f0;              // resting directions of both bones
        readonly Quaternion _fromUpper, _fromLower;
        /// <summary>Lengths of the two bones, metres.</summary>
        public readonly float upperLength, lowerLength;

        /// <summary>How far the joint can reach.</summary>
        public float Reach => (upperLength + lowerLength) * 0.995f;

        /// <summary>The joint in the middle (elbow, knee), after <see cref="Solve"/>.</summary>
        public Vector3 Middle { get; private set; }

        /// <summary>The way the lower bone points, after <see cref="Solve"/>.</summary>
        public Vector3 LowerWay { get; private set; }

        /// <summary>'hinge' is the axis the middle joint turns about at rest; zero takes it from the resting bend.</summary>
        public Limb(BodyRig rig, string upper, string upperTwist, string lower, string end, Vector3 hinge)
        {
            _rig = rig;
            _upper = rig.Index(upper);
            _upperTwist = rig.Index(upperTwist);
            _lower = rig.Index(lower);
            _end = rig.Index(end);
            Vector3 u = rig.rest[_lower] - rig.rest[_upper], f = rig.rest[_end] - rig.rest[_lower];
            upperLength = u.magnitude;
            lowerLength = f.magnitude;
            _u0 = u.normalized;
            _f0 = f.normalized;
            if (hinge == Vector3.zero) hinge = Vector3.Cross(_u0, _f0).normalized;
            _fromUpper = Quaternion.Inverse(Quaternion.LookRotation(_u0, hinge));
            _fromLower = Quaternion.Inverse(Quaternion.LookRotation(_f0, hinge));
        }

        /// <summary>The resting direction of the lower bone.</summary>
        public Vector3 LowerRest => _f0;

        /// <summary>
        /// Turns the limb so its end lies on 'target' (or as near as it reaches). 'side' is the way the middle joint should
        /// point. The bones above must be solved; the end bone's own turn is left alone.
        /// </summary>
        public void Solve(Vector3 target, Vector3 side)
        {
            int p = _rig.parent[_upper];
            _rig.own[_upper] = Quaternion.identity;
            _rig.SolveOne(_upper);
            Vector3 a = _rig.at[_upper], to = target - a;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.02f, Reach);
            Vector3 x = to.sqrMagnitude > 1e-10f ? to.normalized : Vector3.down;
            side -= x * Vector3.Dot(side, x);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(x, Mathf.Abs(x.x) < 0.9f ? Vector3.right : Vector3.up);
            side.Normalize();
            float cos = Mathf.Clamp((upperLength * upperLength + d * d - lowerLength * lowerLength) / (2f * upperLength * d), -1f, 1f);
            Vector3 middle = a + x * (upperLength * cos) + side * (upperLength * Mathf.Sqrt(1f - cos * cos));
            Vector3 u = (middle - a).normalized, f = (a + x * d - middle).normalized, hinge = Vector3.Cross(side, x);
            Middle = middle;
            LowerWay = f;

            // swing the upper bone there first; what is left over is roll about its own length
            Quaternion above = _rig.turn[p], back = Quaternion.Inverse(above);
            Quaternion full = Quaternion.LookRotation(u, hinge) * _fromUpper;
            Quaternion swing = Quaternion.FromToRotation(_u0, back * u);
            float roll = RollAbout(_u0, Quaternion.Inverse(swing) * back * full);
            _rig.own[_upper] = swing * Quaternion.AngleAxis(roll * 0.35f, _u0);
            _rig.SolveOne(_upper);
            if (_upperTwist >= 0)
            {
                _rig.own[_upperTwist] = Quaternion.AngleAxis(roll * 0.65f, _u0);
                _rig.SolveOne(_upperTwist);
            }
            _rig.TurnTo(_lower, Quaternion.LookRotation(f, hinge) * _fromLower);
            _rig.SolveOne(_lower);
        }

        /// <summary>The part of a turn that goes round 'axis', in degrees (-180 to 180).</summary>
        public static float RollAbout(Vector3 axis, Quaternion q)
        {
            float d = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            float degrees = 2f * Mathf.Atan2(d, q.w) * Mathf.Rad2Deg;
            return degrees > 180f ? degrees - 360f : degrees < -180f ? degrees + 360f : degrees;
        }
    }
}
