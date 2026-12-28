using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The real-world forces PhysX leaves out (spec §6.13): quadratic air drag, rolling resistance, and the lift and
    /// turning force that make a sheet of paper sway and glide. Pure functions: nothing here touches a body or allocates.
    /// </summary>
    public static class RealForces
    {
        /// <summary>Air at room temperature, kg/m³.</summary>
        public const float AirDensity = 1.2f;

        /// <summary>
        /// Spin cap for bodies that flutter (rad/s). A tumbling sheet's rotational lift grows with its spin; above
        /// about 2 turns a second a 1/60 s physics step overshoots and the sheet would gain energy instead of losing it.
        /// </summary>
        public const float PlateMaxSpin = 12f;

        /// <summary>
        /// The air a plate carries along when it moves broadside: ρ·π·(chord/2)²·span. A 5 g A4 sheet carries about
        /// 12 g of air, so a fluttering body gets this as extra inertia, while gravity pulls only on the sheet itself.
        /// </summary>
        public static float PlateAddedMass(float chord, float span) => AirDensity * Mathf.PI * 0.25f * chord * chord * span;

        /// <summary>
        /// The carried air's moment of inertia when the plate turns about an in-plane axis: (π/128)·ρ·across⁴·along,
        /// with <paramref name="across"/> the plate's size across that axis and <paramref name="along"/> its size along it.
        /// </summary>
        public static float PlateAddedInertia(float across, float along)
        {
            float a2 = across * across;
            return Mathf.PI / 128f * AirDensity * a2 * a2 * along;
        }

        /// <summary>Quadratic drag −½·ρ·C_d·A·|v|·v. Exactly zero at rest.</summary>
        public static Vector3 QuadraticDrag(Vector3 velocity, float dragCoefficient, float area)
        {
            float speed = velocity.magnitude;
            if (speed <= 0f || dragCoefficient <= 0f || area <= 0f) return Vector3.zero;
            return velocity * (-0.5f * AirDensity * dragCoefficient * area * speed);
        }

        /// <summary>
        /// The couple against rolling: magnitude C_rr·N·r, opposing the part of the spin that rolls (perpendicular to
        /// the contact normal). Twisting about the normal isn't rolling and gets nothing. Apply it through
        /// <see cref="ClampToStop"/> so it can't reverse a slow roll.
        /// </summary>
        public static Vector3 RollingResistanceTorque(Vector3 angularVelocity, Vector3 contactNormal, float normalForce, float radius, float crr)
        {
            if (normalForce <= 0f || radius <= 0f || crr <= 0f) return Vector3.zero;
            Vector3 n = contactNormal.normalized;
            Vector3 rolling = angularVelocity - n * Vector3.Dot(angularVelocity, n);
            float spin = rolling.magnitude;
            if (spin < 1e-6f) return Vector3.zero;
            return rolling * (-crr * normalForce * radius / spin);
        }

        /// <summary>
        /// Caps a resisting torque so that one step of length <paramref name="dt"/> can at most stop the spin it works
        /// against: |τ| ≤ I·ω/dt, with ω the spin opposite the torque. A torque that doesn't oppose the spin returns zero.
        /// </summary>
        public static Vector3 ClampToStop(Vector3 torque, Vector3 angularVelocity, float inertia, float dt)
        {
            float magnitude = torque.magnitude;
            if (magnitude <= 0f || dt <= 0f || inertia <= 0f) return Vector3.zero;
            Vector3 direction = torque / magnitude;
            float opposed = -Vector3.Dot(angularVelocity, direction);
            if (opposed <= 0f) return Vector3.zero;
            float max = inertia * opposed / dt;
            return magnitude > max ? direction * max : torque;
        }

        /// <summary>
        /// Air force and torque on a thin plate such as a sheet of paper: the quasi-steady model of Andersen, Pesavento
        /// and Wang (2005). With α the angle between the velocity and the plate:
        /// drag ½ρA|v|²(0.1·cos²α + 2.0·sin²α) against the motion; lift ½ρA|v|²·sin2α across it; the centre of pressure
        /// 0.25·chord·cosα ahead of the centre along the chord; and rotational damping
        /// −0.1·ρ·A·chord²·(|v| + chord·|ω|)·ω.
        /// </summary>
        public static void ThinPlate(Vector3 velocity, Vector3 angularVelocity, Vector3 plateNormal, float area, float chord, out Vector3 force, out Vector3 torque)
        {
            force = Vector3.zero;
            torque = Vector3.zero;
            if (area <= 0f || chord <= 0f) return;
            Vector3 n = plateNormal.normalized;
            float speed = velocity.magnitude;
            if (speed > 1e-4f)
            {
                Vector3 along = velocity / speed;
                float vn = Vector3.Dot(along, n);
                float sinA = Mathf.Min(1f, Mathf.Abs(vn));
                Vector3 inPlane = along - n * vn; // points to the leading edge; its length is cos α
                float cosA = inPlane.magnitude;
                float dynamic = 0.5f * AirDensity * area * speed * speed;

                Vector3 drag = along * (-dynamic * (0.1f * cosA * cosA + 2.0f * sinA * sinA));
                // Lift lies across the motion, on the side the air is deflected from: the face the air hits.
                Vector3 facing = vn > 0f ? -n : n;
                Vector3 across = facing - along * Vector3.Dot(facing, along); // length cos α
                Vector3 lift = Vector3.zero;
                if (cosA > 1e-6f) lift = across * (dynamic * 2f * sinA * cosA / cosA);
                // Rotational lift: a plate turning about its span sheds circulation C_R·ω·chord²/2 (C_R = π), the
                // Magnus-like force ρ·(π/2)·chord·A·(ω_span × v). It is what turns a steady drop into a sway.
                Vector3 spanSpin = angularVelocity - n * Vector3.Dot(angularVelocity, n);
                if (cosA > 1e-6f)
                {
                    Vector3 spanAxis = Vector3.Cross(n, inPlane / cosA);
                    spanSpin = spanAxis * Vector3.Dot(angularVelocity, spanAxis);
                }
                Vector3 rotational = Vector3.Cross(spanSpin, velocity) * (0.5f * Mathf.PI * AirDensity * chord * area);
                force = drag + lift + rotational;

                if (cosA > 1e-6f)
                {
                    Vector3 centreOfPressure = inPlane * (0.25f * chord); // (inPlane / cos α) · 0.25·chord·cos α
                    torque = Vector3.Cross(centreOfPressure, force);
                }
            }
            float flow = speed + chord * angularVelocity.magnitude;
            torque += angularVelocity * (-0.1f * AirDensity * area * chord * chord * flow);
        }
    }
}
