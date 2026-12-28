using System.Collections.Generic;

namespace RageRoom
{
    /// <summary>The push a walking player gives.</summary>
    public static class Shove
    {
        /// <summary>
        /// The impulse that brings the touched point up to <paramref name="speed"/>. <paramref name="pointMass"/> is what the
        /// thing weighs there: off its middle it also turns, so it is less than its own weight.
        /// </summary>
        public static float Impulse(float speed, float pointSpeed, float pointMass, float most)
        {
            float shortfall = speed - pointSpeed;
            if (shortfall <= 0f) return 0f;
            float impulse = shortfall * pointMass;
            return impulse < most ? impulse : most;
        }
    }

    /// <summary>One go for each thing in each step, however many things are touched and in whatever order.</summary>
    public sealed class OncePerStep
    {
        readonly HashSet<object> _seen = new HashSet<object>();
        float _step = float.NaN;

        public bool First(object thing, float step)
        {
            if (step != _step)
            {
                _step = step;
                _seen.Clear();
            }
            return _seen.Add(thing);
        }
    }
}
