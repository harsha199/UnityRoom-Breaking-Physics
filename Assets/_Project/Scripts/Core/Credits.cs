using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Who made what, and under which licence (spec §6.8): every model and sound that came from someone else. The list
    /// is generated from Assets/_Project/Data/credits.json by Tools > Rage Room > 1. Setup Project, never typed in by
    /// hand, and shown under Credits in the weapon menu. Free assets are free because their makers ask to be named;
    /// this is where they are.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Credits", fileName = "Credits")]
    public class Credits : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("The thing: a model, a texture or a sound pack.")]
            public string what;
            [Tooltip("Who made it.")]
            public string author;
            [Tooltip("Where it came from: a web address, or how it was made.")]
            public string source;
            [Tooltip("The licence it is used under.")]
            public string licence;
        }

        /// <summary>The line CC BY 4.0 asks for the Meta sound pack to carry, printed on the Credits page exactly.</summary>
        public const string MetaCreditLine =
            "Sound effects from the Oculus Audio Pack by Meta Platforms, Inc., used under CC BY 4.0 (creativecommons.org/licenses/by/4.0). Sounds were trimmed, layered and processed for this game.";

        public Entry[] entries = new Entry[0];
    }
}
