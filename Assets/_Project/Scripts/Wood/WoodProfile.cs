using UnityEngine;

namespace RageRoom
{
    /// <summary>All the numbers of the choppable logs, their material and their sounds. One asset, tuned in the Inspector.</summary>
    [CreateAssetMenu(menuName = "Rage Room/Wood Profile", fileName = "Wood")]
    public sealed class WoodProfile : ScriptableObject
    {
        [Header("Wood")]
        public Material material;
        [Tooltip("kg per m³. Pine 500, oak 750.")]
        [Min(100f)] public float density = 500f;

        [Header("How deep a blow goes")]
        [Tooltip("The energy of a full axe swing (J): a blow's strength is its share of this.")]
        [Min(1f)] public float fullBlow = 242f;
        [Tooltip("J per m² of edge, across the grain. Lower = deeper chips. 60,000 is about real pine: a full swing goes 4 cm deep and frees about 90 g.")]
        [Min(1000f)] public float resistance = 60000f;
        [Tooltip("Along the grain (or into an end) wood splits this much more easily.")]
        [Range(0.05f, 1f)] public float alongGrain = 0.2f;
        [Tooltip("The deepest one blow can go: across the grain, along it, and into an end face (m).")]
        public Vector3 deepest = new Vector3(0.06f, 0.028f, 0.09f);
        [Tooltip("How steeply the wood splits away from the bottom of the notch (degrees from the grain). Lower = longer chips.")]
        [Range(10f, 60f)] public float splitAngle = 25f;
        [Tooltip("No chip across the grain is longer than about this (m): in a deep notch the wood splits away more steeply instead.")]
        [Min(0.02f)] public float longestChip = 0.095f;
        [Tooltip("Torn walls past the blade's corners (degrees from the surface): across the grain, and along it.")]
        public Vector2 wallAngle = new Vector2(60f, 14f);
        [Tooltip("Deep in a notch the wood beside the blade tears out wider: the walls lean this much (degrees) from that depth on (m).")]
        [Range(10f, 60f)] public float deepWallAngle = 30f;
        [Min(0.01f)] public float deepWallAt = 0.12f;
        [Tooltip("Roughness of the torn faces (m).")]
        [Range(0f, 0.01f)] public float fibre = 0.003f;

        [Header("Edges: first a crack, then it shatters")]
        [Tooltip("This close to an end or to the lip of an earlier notch counts as an edge (m).")]
        [Min(0f)] public float edge = 0.05f;
        [Tooltip("A second blow this close to a crack finishes it (m).")]
        [Min(0f)] public float samePlace = 0.07f;
        [Tooltip("A blow weaker than this (0-1) only lengthens the crack.")]
        [Range(0f, 1f)] public float shatterFrom = 0.3f;
        [Tooltip("The share of a cracking blow that goes into a first small chip. The rest is kept for the blow that shatters it.")]
        [Range(0f, 0.5f)] public float nickShare = 0.35f;
        [Tooltip("How far the cracked wood lifts (m).")]
        [Range(0f, 0.01f)] public float lift = 0.0025f;
        [Tooltip("Fewest and most splinters when an edge shatters.")]
        [Range(1, 12)] public int fewestSplinters = 4;
        [Range(1, 12)] public int mostSplinters = 8;
        [Tooltip("How far down the piece a full blow on the middle of an end face opens the split (m). When the split is as long as the piece, it falls in half.")]
        [Min(0.01f)] public float splitPerBlow = 0.3f;

        [Header("Breaking in two")]
        [Tooltip("A log breaks across when this much of its section is left.")]
        [Range(0.2f, 0.9f)] public float breakAt = 0.6f;
        [Tooltip("Pieces of one log at most.")]
        [Range(1, 8)] public int mostPieces = 4;
        [Tooltip("A piece lighter than this bursts into chips instead (kg).")]
        [Min(0f)] public float smallestPiece = 1.5f;
        [Tooltip("How jagged a broken end is (m).")]
        [Range(0f, 0.05f)] public float jagged = 0.016f;

        [Header("Loose chips")]
        [Tooltip("Moving at once. The oldest is swept into the litter first.")]
        [Range(4, 64)] public int movingChips = 24;
        [Tooltip("Lighter chips than this are only drawn as a puff of splinters (kg). Their weight still leaves the log.")]
        [Min(0f)] public float crumb = 0.002f;
        [Tooltip("How fast chips fly off: a light and a full blow (m/s).")]
        public Vector2 chipSpeed = new Vector2(1.6f, 3.6f);
        public ParticleSystem splinterEffect;

        [Header("Sounds")]
        public SoundSet chop = new SoundSet();
        public SoundSet crack = new SoundSet();
        public SoundSet shatter = new SoundSet();
        public SoundSet breakInTwo = new SoundSet();
        public SoundSet chipLands = new SoundSet();
        public SoundSet knock = new SoundSet();
    }
}
