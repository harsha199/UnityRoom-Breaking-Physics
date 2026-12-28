using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// What the movement code needs to know about the player's model, written with it by Tools/ContentGen/character
    /// (Assets/Models/Character/player.json): which bones hang on which, the chains that swing (hair, shirt hem), the solid
    /// shapes they stay out of, the soles, the eyes, and where the measured hand sits. Metres, in the model's own axes: +Y up,
    /// +Z the way she faces, her left at -X.
    /// </summary>
    [Serializable]
    public sealed class BodyFacts
    {
        [Serializable] public sealed class Bone { public string name = "", parent = ""; public float[] head = new float[3], tail = new float[3]; }
        [Serializable] public sealed class Chain { public string name = "", kind = ""; public string[] bones = new string[0]; public float[] end = new float[3]; public bool low; }
        [Serializable] public sealed class Solid { public string bone = "", kind = ""; public float[] a = new float[3], b = new float[3]; public float radius; }
        [Serializable] public sealed class Hand { public string side = ""; public float[] position = new float[3], rotation = new float[4]; }

        public Bone[] bones = new Bone[0];
        public Chain[] chains = new Chain[0];
        public Solid[] solids = new Solid[0];
        public Hand[] hands = new Hand[0];
        public float[] heelLeft = new float[3], toeLeft = new float[3], eyesMiddle = new float[3];

        /// <summary>The facts in this file, or null if it isn't one.</summary>
        public static BodyFacts Read(string json)
        {
            BodyFacts facts;
            try { facts = JsonUtility.FromJson<BodyFacts>(json); }
            catch (ArgumentException) { return null; }
            return facts != null && facts.bones != null && facts.bones.Length > 0 && facts.hands != null && facts.hands.Length == 2 ? facts : null;
        }

        public static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        public static Quaternion Q(float[] a) => new Quaternion(a[0], a[1], a[2], a[3]);
    }
}
