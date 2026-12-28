namespace RageRoom
{
    /// <summary>How two materials behave where they touch (spec §6.13): friction, bounce and rolling resistance.</summary>
    public struct ContactPair
    {
        /// <summary>Friction before sliding starts.</summary>
        public float staticFriction;

        /// <summary>Friction while sliding. Never above <see cref="staticFriction"/>.</summary>
        public float dynamicFriction;

        /// <summary>Coefficient of restitution: rebound speed over impact speed.</summary>
        public float bounce;

        /// <summary>C_rr: the torque against rolling is C_rr × normal force × radius.</summary>
        public float rollingResistance;

        public ContactPair(float staticFriction, float dynamicFriction, float bounce, float rollingResistance)
        {
            this.staticFriction = staticFriction;
            this.dynamicFriction = dynamicFriction;
            this.bounce = bounce;
            this.rollingResistance = rollingResistance;
        }
    }
}
