using System;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The player's character as the game loads it (Resources/PlayerCharacter.asset): the model, the arm seen in first person,
    /// what the movement code knows about them, and the materials, full and light. It is loaded when the player wakes up, so
    /// every room has it, also one built before there was a character.
    /// </summary>
    public sealed class PlayerLook : ScriptableObject
    {
        public const string ResourceName = "PlayerCharacter";

        [Tooltip("Models/Character/player.fbx")] public GameObject body;
        [Tooltip("Models/Character/player_arm_r.fbx: the right arm; the left one is its mirror image.")] public GameObject arm;
        [Tooltip("Models/Character/player.json")] public TextAsset facts;
        [Tooltip("Data/Hands/hand_spec.json")] public TextAsset handSpec;
        [Tooltip("Named as the materials in the model files.")] public Material[] materials = new Material[0];
        [Tooltip("The light versions, for graphics level Low.")] public Material[] lightMaterials = new Material[0];

        /// <summary>The colour the skin is multiplied by for each skin tone in Settings; the first is as painted.</summary>
        public static readonly Color[] Tones = { Color.white, new Color(0.62f, 0.52f, 0.46f), new Color(0.27f, 0.20f, 0.17f) };

        public bool IsComplete => body != null && arm != null && facts != null && handSpec != null && materials.Length > 0 && lightMaterials.Length > 0;

        public static PlayerLook Load()
        {
            var look = Resources.Load<PlayerLook>(ResourceName);
            return look != null && look.IsComplete ? look : null;
        }

        /// <summary>The material for a slot of the model files (Unity may add " (Instance)" to its name).</summary>
        public Material For(string slot, bool light)
        {
            Material[] from = light ? lightMaterials : materials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null && slot.StartsWith(materials[i].name, StringComparison.Ordinal) && (slot.Length == materials[i].name.Length || slot[materials[i].name.Length] == ' '))
                    return i < from.Length && from[i] != null ? from[i] : materials[i];
            return null;
        }
    }
}
