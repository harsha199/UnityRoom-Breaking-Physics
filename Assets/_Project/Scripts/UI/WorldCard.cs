using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>The home screen's card for a world: its picture, name and a line about it.</summary>
    [AddComponentMenu("Rage Room/World Card")]
    public sealed class WorldCard : MonoBehaviour
    {
        public Image picture;
        public Text nameText, descriptionText;

        public World World { get; private set; }

        public void Bind(World world)
        {
            World = world;
            if (nameText != null) nameText.text = world != null ? world.displayName : "";
            if (descriptionText != null) descriptionText.text = world != null ? world.description : "";
            gameObject.SetActive(world != null);
        }
    }
}
