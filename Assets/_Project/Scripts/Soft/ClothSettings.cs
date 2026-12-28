using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The numbers one cloth is simulated with (spec §6.4, §6.13). Compliances are XPBD's inverse stiffness in m/N: 0 is
    /// rigid, larger is softer.
    /// </summary>
    public sealed class ClothSettings
    {
        public Vector3 gravity = new Vector3(0f, -9.81f, 0f);
        public int substeps = 3;
        /// <summary>Fraction of velocity lost per second (internal friction of the fabric).</summary>
        public float damping = 0.02f;
        /// <summary>How far, in metres, a particle stays off any surface.</summary>
        public float thickness = 0.01f;
        public float friction = 0.4f;
        public float airDensity = 1.2f;
        public float dragCoefficient = 1.0f;
        public float liftCoefficient = 0.4f;
        public float maxSpeed = 30f;
        /// <summary>A link stretched past this many times its rest length tears.</summary>
        public float tearStretch = 1.8f;
        /// <summary>The most one point of the cloth holds up (N) before its tether lets go and its links take the load (and tear past tearStretch).</summary>
        public float tearForce = 30f;
        /// <summary>How long (s) a link must stay past tearStretch before it tears: a hanging load does, a dropped piece's
        /// landing (a solver transient) doesn't.</summary>
        public float tearTime = 0.1f;
        public float sleepSpeed = 0.01f;
        public float sleepTime = 1f;
        /// <summary>Below this speed everywhere (m/s) the cloth is calm, and restDamping (1/s) is added so the last
        /// centimetres of a swing die out the way fabric's own friction does; quadratic air drag alone never gets there.</summary>
        public float restSpeed = 0.1f;
        public float restDamping = 4f;
        public float stretchCompliance = 1e-7f;
        public float shearCompliance = 1e-6f;
        /// <summary>Compliance of stretch and shear links while they are shorter than rest: woven fabric buckles instead of
        /// pushing back, and a sheet that lands in its own plane would otherwise jam against the floor.</summary>
        public float compressCompliance = 1f;
        public float bendCompliance = 10f;
        public float pegCompliance = 1e-7f;
        /// <summary>XPBD compliance of a closed shape's volume (m³/N): how far a pillow gives under a load.</summary>
        public float pressureCompliance = 1e-6f;

        public float ComplianceFor(LinkKind kind)
        {
            switch (kind)
            {
                case LinkKind.Shear: return shearCompliance;
                case LinkKind.Bend: return bendCompliance;
                case LinkKind.Peg: return pegCompliance;
                default: return stretchCompliance;
            }
        }
    }
}
