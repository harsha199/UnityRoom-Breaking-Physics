using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Velocities set by code go through here. The physics engine applies its own limit only at its next step, and each
    /// time a piece broke again it used to gain speed on top of speed until it crossed the room.
    /// </summary>
    public static class SpeedLimit
    {
        public static Vector3 Cap(Vector3 velocity) => Vector3.ClampMagnitude(velocity, BodyAccuracy.MaxSpeed);

        /// <summary>A break's sideways spray: never faster than the blow that made it, nor than the part already was.</summary>
        public static Vector3 Splash(Vector3 velocity, Vector3 push, float approach)
            => Vector3.ClampMagnitude(velocity + push, Mathf.Min(BodyAccuracy.MaxSpeed, Mathf.Max(velocity.magnitude, approach)));
    }
}
