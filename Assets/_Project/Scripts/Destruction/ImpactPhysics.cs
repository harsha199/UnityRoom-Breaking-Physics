using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Real collision physics for melee strikes.
    ///
    /// Why not just read Collision.impulse? A weapon in your hand is driven by the player (it's "kinematic"),
    /// and physics engines treat kinematic objects as infinitely heavy. A 0.6 kg golf club would then shove
    /// a 35 kg toilet across the room like a bulldozer. Instead we use the two-body collision formula with
    /// the reduced mass:
    ///
    ///     mu = 1 / (1/m_tool + 1/m_target)        reduced mass
    ///     J  = (1 + e) * mu * v_approach          impulse along the contact normal
    ///
    /// A light tool on a heavy target delivers roughly its own momentum and bounces off; a heavy tool keeps
    /// going. That's why a sledgehammer cracks porcelain that a golf club can't, with no special-case rules.
    /// </summary>
    public static class ImpactPhysics
    {
        /// <summary>
        /// 1 / effective mass of a rigidbody pushed at 'point' along 'direction', including rotation:
        /// an off-centre hit makes an object spin instead of fly, so it "feels" lighter.
        /// Returns 0 for things that can't move (no rigidbody, or kinematic).
        /// </summary>
        public static float InverseEffectiveMass(Rigidbody body, Vector3 point, Vector3 direction)
        {
            if (body == null || body.isKinematic) return 0f;
            float inverse = 1f / Mathf.Max(body.mass, 1e-4f);

            Vector3 lever = point - body.worldCenterOfMass;
            Vector3 torqueAxis = Vector3.Cross(lever, direction);
            // Rotate into the principal-axes frame, where the inertia tensor is just three numbers.
            Quaternion toPrincipal = Quaternion.Inverse(body.rotation * body.inertiaTensorRotation);
            Vector3 u = toPrincipal * torqueAxis;
            Vector3 inertia = body.inertiaTensor;
            inverse += SafeDivide(u.x * u.x, inertia.x) + SafeDivide(u.y * u.y, inertia.y) + SafeDivide(u.z * u.z, inertia.z);
            return inverse;
        }

        /// <summary>
        /// Reduced mass of two bodies: the mass that "takes part" in a collision between them.
        /// Pass float.PositiveInfinity for anything that can't move (floor, wall, a bolted-down object).
        /// </summary>
        public static float ReducedMass(float a, float b)
        {
            bool aFixed = float.IsPositiveInfinity(a);
            bool bFixed = float.IsPositiveInfinity(b);
            if (aFixed && bFixed) return 0f;
            if (aFixed) return b;
            if (bFixed) return a;
            return a + b > 0f ? a * b / (a + b) : 0f;
        }

        /// <summary>
        /// Impulse that a striker of 'strikerMass' kg, moving at 'strikerVelocity', delivers to 'target' at 'point'.
        /// 'normal' is the target's outward surface normal. Returns false if the striker isn't moving into the surface.
        /// </summary>
        public static bool ComputeStrike(
            float strikerMass, Vector3 strikerVelocity, Rigidbody target, Vector3 point, Vector3 normal,
            float restitution, float friction, out Vector3 impulseOnTarget, out float normalImpulse)
        {
            return ComputeStrike(strikerMass, strikerVelocity, target, InverseEffectiveMass(target, point, normal),
                point, normal, restitution, friction, out impulseOnTarget, out normalImpulse);
        }

        /// <summary>
        /// As above, but you supply 1 / (effective mass of the target). Use this when the target is backed by more
        /// than its own rigidbody, like a chair leg that is still jointed to the rest of the chair.
        /// </summary>
        public static bool ComputeStrike(
            float strikerMass, Vector3 strikerVelocity, Rigidbody target, float inverseTargetMass, Vector3 point, Vector3 normal,
            float restitution, float friction, out Vector3 impulseOnTarget, out float normalImpulse)
        {
            impulseOnTarget = Vector3.zero;
            normalImpulse = 0f;

            Vector3 targetVelocity = (target != null && !target.isKinematic) ? target.GetPointVelocity(point) : Vector3.zero;
            Vector3 relative = strikerVelocity - targetVelocity;
            float approachSpeed = -Vector3.Dot(relative, normal); // positive when moving into the surface
            if (approachSpeed <= 0f) return false;

            float reducedMass = 1f / (1f / Mathf.Max(strikerMass, 1e-4f) + Mathf.Max(inverseTargetMass, 0f));
            normalImpulse = (1f + restitution) * reducedMass * approachSpeed;

            // Coulomb friction: a glancing blow drags the target sideways, up to friction x the normal impulse.
            Vector3 tangential = relative + normal * approachSpeed;
            float tangentialSpeed = tangential.magnitude;
            Vector3 frictionImpulse = Vector3.zero;
            if (tangentialSpeed > 1e-4f)
            {
                float magnitude = Mathf.Min(friction * normalImpulse, reducedMass * tangentialSpeed);
                frictionImpulse = tangential * (magnitude / tangentialSpeed);
            }

            impulseOnTarget = -normal * normalImpulse + frictionImpulse;
            return true;
        }

        /// <summary>
        /// Scales damage by how hard the striking surface is compared with the struck one.
        /// A softer striker spreads the impact over a longer time, so the peak force is lower:
        /// a bottle dropped on a rubber gym mat survives; thrown at the steel wall, it shatters.
        /// Peak force goes as contact stiffness^0.4 (Hertz), and the hardness scale reads as stiffness^(1/5)
        /// (steel 1 ≈ 200 GPa, porcelain 0.85 ≈ 90 GPa, wood 0.6 ≈ 16 GPa), so the factor is the ratio squared.
        /// </summary>
        public static float HardnessFactor(float strikerHardness, float targetHardness)
        {
            float ratio = Mathf.Clamp01(strikerHardness / Mathf.Max(targetHardness, 0.01f));
            return ratio * ratio;
        }

        /// <summary>
        /// The damage a blow does to something brittle (N·s, scaled to a 1 kg body at 1 m/s). Brittle things break at a
        /// peak force, not a total impulse: in a Hertz contact the blow lasts t ∝ m^(2/5)·v^(−1/5), so the peak force J/t
        /// goes as J·v^(1/5)·m^(−2/5). A fast, light bat swing peaks harder than a slow, heavy drop carrying twice the
        /// impulse (spec §6.13, tests A04 and X10–X11). A slow push is never gentler than its impulse (speeds under 1 m/s
        /// count as 1), and <paramref name="reducedMass"/> is infinite or 0 when nothing in the blow can move.
        /// </summary>
        public static float FractureImpulse(float impulse, float reducedMass, float speed)
        {
            float v = Mathf.Pow(Mathf.Max(speed, 1f), 0.2f);
            float m = reducedMass > 0f && !float.IsInfinity(reducedMass) ? Mathf.Pow(Mathf.Max(reducedMass, 0.01f), -0.4f) : 1f;
            return impulse * v * m;
        }

        static float SafeDivide(float a, float b) => b > 1e-8f ? a / b : 0f;
    }
}
