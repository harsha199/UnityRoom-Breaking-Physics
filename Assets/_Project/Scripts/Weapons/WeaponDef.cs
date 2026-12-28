using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// One weapon as data (spec §6.6): what it is, which model, and the physics measured from that model. The menu's
    /// bars (<see cref="power01"/>, <see cref="speed01"/>, <see cref="reach01"/>) are worked out from the physics by
    /// <see cref="WeaponPhysics.MenuStats"/>, never typed in.
    /// </summary>
    [CreateAssetMenu(menuName = "Rage Room/Weapon", fileName = "Weapon")]
    public class WeaponDef : ScriptableObject
    {
        public string id = "";
        public string displayName = "";
        public WeaponKind kind;
        public WeaponGroup group;

        [Tooltip("The built item: the model with its collision, mass and body (Prefabs/Weapons/<model>.prefab).")]
        public GameObject prefab;
        [Tooltip("Where the weapon comes in several models (stones, balls): every built item of the kind. Empty for a weapon of one model. The first is 'prefab'.")]
        public GameObject[] variants = new GameObject[0];
        public Texture2D thumbnail;

        [Header("Sound (made by Setup Project)")]
        [Tooltip("How it sounds. Empty = the shared weapon sounds.")]
        public WeaponVoice voice;
        [Tooltip("Where each model has its own voice (the two balls), by the same index as 'variants'. Empty = they all use 'voice'.")]
        public WeaponVoice[] variantVoices = new WeaponVoice[0];

        /// <summary>The voice of one of its models (an index into <see cref="variants"/>), or null.</summary>
        public WeaponVoice VoiceFor(int variant)
            => variantVoices != null && variant >= 0 && variant < variantVoices.Length && variantVoices[variant] != null ? variantVoices[variant] : voice;

        [Header("Physics, measured from the model")]
        [Min(0f)] public float mass;
        [Tooltip("Moment of inertia about the grip (kg·m²). 0 for something thrown or rolled.")]
        [Min(0f)] public float gripInertia;
        [Tooltip("Where the hand holds it, in the model's own space.")]
        public Vector3 grip;
        [Tooltip("Where it hits hardest, in the model's own space.")]
        public Vector3 sweetSpot;

        [Header("Hands (measured offline against the model, Data/Hands/grips.json)")]
        [Tooltip("How the hands take hold of it.")]
        public GripKind gripKind;
        [Tooltip("Where the right hand's wrist sits, in the model's own space.")]
        public Vector3 gripMainLocal;
        [Tooltip("Where the left hand's wrist sits, in the model's own space (two-handed weapons).")]
        public Vector3 gripOffLocal;
        [Tooltip("Held in both hands.")]
        public bool twoHanded;

        [Header("Menu bars, 0-1 (computed by WeaponPhysics.MenuStats)")]
        [Range(0f, 1f)] public float power01;
        [Range(0f, 1f)] public float speed01;
        [Range(0f, 1f)] public float reach01;

        [Tooltip("One line for the weapon picker: what it is and what it is good at.")]
        public string blurb = "";

        [Tooltip("Who made the model, and its licence (listed under Credits in the menu).")]
        public string credit = "";
    }
}
