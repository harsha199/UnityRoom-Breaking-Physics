namespace RageRoom
{
    /// <summary>One vibration: how strong (0..1), how crisp, how long, and for a shatter a second short one after a gap.</summary>
    public struct HapticPulse
    {
        public float intensity, sharpness, seconds, echoDelay, echoSeconds, echoIntensity;
    }
}
