using UnityEngine;

namespace RageRoom
{
    /// <summary>Chooses a graphics level for a device the first time the game runs.</summary>
    public static class AutoLevel
    {
        /// <summary>
        /// By memory: under 3000 MB Low, under 4500 Medium, under 7000 High, otherwise Ultra, but Ultra only on a computer
        /// or an iPad Pro. A phone, Pro or not, starts at High: Ultra's physics rate and shadows would heat it. Fewer than 4 cores steps one level down, and a computer with
        /// under 2 GB of graphics memory is held to Medium. 'deviceClass' is empty for a computer, "Android" for Android, or
        /// the Apple generation name ("iPhone15Pro", "iPadPro11Inch4Gen") on iOS.
        /// </summary>
        public static GraphicsLevel Pick(int systemMemoryMB, int graphicsMemoryMB, int cores, string deviceClass)
        {
            if (systemMemoryMB <= 0) return GraphicsLevel.Low;
            GraphicsLevel level = systemMemoryMB < 3000 ? GraphicsLevel.Low
                : systemMemoryMB < 4500 ? GraphicsLevel.Medium
                : systemMemoryMB < 7000 ? GraphicsLevel.High
                : GraphicsLevel.Ultra;
            bool computer = string.IsNullOrEmpty(deviceClass);
            bool pro = !computer && deviceClass.StartsWith("iPadPro", System.StringComparison.OrdinalIgnoreCase);
            if (level == GraphicsLevel.Ultra && !computer && !pro) level = GraphicsLevel.High;
            if (computer && graphicsMemoryMB > 0 && graphicsMemoryMB < 2000 && level > GraphicsLevel.Medium) level = GraphicsLevel.Medium;
            if (cores < 4 && level > GraphicsLevel.Low) level--;
            return level;
        }

        /// <summary>What kind of device this is, for <see cref="Pick"/>.</summary>
        public static string DeviceClass()
        {
#if UNITY_IOS
            return UnityEngine.iOS.Device.generation.ToString();
#elif UNITY_ANDROID
            return "Android";
#else
            return Application.isMobilePlatform ? SystemInfo.deviceModel : "";
#endif
        }
    }
}
