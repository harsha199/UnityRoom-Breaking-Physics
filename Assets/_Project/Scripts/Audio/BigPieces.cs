using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The three heaviest parts of every break are promised a sound the first time they come down, however much else is
    /// playing (<see cref="ImpactAudio.PlayLanding"/> keeps voices for them). The counts are for the tests and the sound log.
    /// </summary>
    public static class BigPieces
    {
        public const int PerBreak = 3;

        /// <summary>Slower than this (m/s) it is settling or being nudged: the promise waits for the real fall.</summary>
        public const float FallSpeed = 0.5f;

        /// <summary>Parts promised a sound, those that came down and were heard, and those that never came down (swept up, or put back).</summary>
        public static int Promised { get; internal set; }
        public static int Heard { get; internal set; }
        public static int NeverFell { get; internal set; }

        /// <summary>The number of the last break: the sound log tells by it which break a piece is from.</summary>
        internal static int Break { get; private set; }

        public static void ResetCounts() => Promised = Heard = NeverFell = Break = 0;

        /// <summary>A promised part came down.</summary>
        internal static void Landed(int number, bool heard, Vector3 point)
        {
            if (heard) Heard++;
            SoundLog.Landed(number, heard, point);
        }

        /// <summary>A promised part is gone and never came down.</summary>
        internal static void Gone(int number)
        {
            NeverFell++;
            SoundLog.NeverFell(number);
        }

        /// <summary>
        /// Marks the heaviest of the parts a break just made. 'kept' is the mass of what stays loose on the item's own body
        /// (0 = that stands fast, or nothing did); true if that is one of the biggest too.
        /// </summary>
        internal static bool Mark(List<PieceGroup> fresh, float kept)
        {
            Break++;
            float least = 0f;
            for (int n = 0; n < PerBreak; n++)
            {
                PieceGroup best = null;
                for (int i = 0; i < fresh.Count; i++)
                {
                    PieceGroup g = fresh[i];
                    if (!g.landingPromised && !g.Body.isKinematic && (best == null || g.Body.mass > best.Body.mass)) best = g;
                }
                least = best != null ? best.Body.mass : 0f;
                if (best == null) break;
                best.landingPromised = true;
                best.landingBreak = Break;
                Promised++;
            }
            return kept > least;
        }
    }
}
