using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The floor's look: floor_klinkers_04 on half the floor and random patches of 14 other textures on the rest (Art/Room/FloorAtlas_*, made by
    /// Tools/ContentGen/floor/make_floor_atlas.py). Only the pictures change: the floor's collider, physics material and
    /// sounds are the concrete's. All tiles share one material, so they batch as one; each tile's texture coordinates
    /// pick its cell in the atlas.
    /// </summary>
    public static partial class TestRoomBuilder
    {
        const int FloorSeed = 7321;     // change it for a different (but again repeatable) layout
        const int FloorTextures = 15;   // cells 0 to 14 of the 4 x 4 atlas, left to right from the top
        const int FloorMain = 8;        // floor_klinkers_04 covers half the floor
        const float FloorGutter = 16f / 2048f;

        /// <summary>Patch sizes in tiles (across x, along z), bigger ones listed once, small fillers last.</summary>
        static readonly int[,] FloorPatchSizes = { { 2, 2 }, { 3, 2 }, { 2, 3 }, { 2, 1 }, { 1, 2 } };

        static void LayFloorPatches(GameObject shell, int seed)
        {
            MeshFilter[] tiles = shell.GetComponentsInChildren<MeshFilter>(true);
            var size = shell.GetComponent<BoxCollider>().size;
            Vector3 first = tiles[0].GetComponent<MeshRenderer>().bounds.size; // one tile, in metres
            int countX = Mathf.RoundToInt(size.x / first.x), countZ = Mathf.RoundToInt(size.z / first.z);
            var random = new System.Random(seed); // its own, so the fracture patterns' Random isn't touched
            var texture = new int[countX, countZ]; // 0 = not laid yet, otherwise the atlas cell + 1
            var turn = new int[countX, countZ];
            var bag = new System.Collections.Generic.List<int>(); // each of the other textures is used once before any repeats
            int main = 0, laid = 0;

            for (int z = 0; z < countZ; z++)
            for (int x = 0; x < countX; x++)
            {
                if (texture[x, z] != 0) continue;
                int patch = random.Next(FloorPatchSizes.GetLength(0));
                int width = 1, depth = 1;
                while (width < FloorPatchSizes[patch, 0] && x + width < countX && texture[x + width, z] == 0) width++;
                while (depth < FloorPatchSizes[patch, 1] && z + depth < countZ) depth++; // rows further on are still empty

                // Half the floor is the brick: lay it whenever it has fallen behind, the other fourteen in between.
                int quarter = random.Next(4), chosen;
                if (main * 2 < laid)
                {
                    chosen = FloorMain + 1;
                    quarter = 0; // bricks all run one way, so brick patches that meet read as one floor
                    main += width * depth;
                }
                else
                {
                    if (bag.Count == 0)
                        for (int i = 1; i <= FloorTextures; i++)
                            if (i != FloorMain + 1) bag.Insert(random.Next(bag.Count + 1), i);
                    int pick = bag.FindIndex(t => !Touches(texture, t, x, z, width, depth));
                    if (pick < 0) pick = 0;
                    chosen = bag[pick];
                    bag.RemoveAt(pick);
                }
                laid += width * depth;
                for (int i = x; i < x + width; i++)
                for (int j = z; j < z + depth; j++)
                {
                    texture[i, j] = chosen;
                    turn[i, j] = quarter;
                }
            }

            foreach (MeshFilter tile in tiles)
            {
                Vector3 at = tile.transform.localPosition;
                int x = Mathf.Clamp(Mathf.FloorToInt((at.x / size.x + 0.5f) * countX), 0, countX - 1);
                int z = Mathf.Clamp(Mathf.FloorToInt((at.z / size.z + 0.5f) * countZ), 0, countZ - 1);
                ShowAtlasCell(tile.sharedMesh, texture[x, z] - 1, turn[x, z]);
            }
        }

        /// <summary>Whether a patch here would lie against one with the same texture.</summary>
        static bool Touches(int[,] laid, int texture, int x, int z, int width, int depth)
        {
            for (int i = x - 1; i <= x + width; i++)
            for (int j = z - 1; j <= z + depth; j++)
            {
                bool corner = (i < x || i >= x + width) && (j < z || j >= z + depth);
                if (!corner && i >= 0 && j >= 0 && i < laid.GetLength(0) && j < laid.GetLength(1) && laid[i, j] == texture) return true;
            }
            return false;
        }

        /// <summary>
        /// Points a floor tile's top face at one atlas cell, turned by quarter turns. The tangents turn with it, so the
        /// normal map's bumps are still lit from the right side.
        /// </summary>
        static void ShowAtlasCell(Mesh mesh, int cell, int quarter)
        {
            Vector3[] vertices = mesh.vertices;
            var uv = new Vector2[vertices.Length];
            var tangents = mesh.tangents;
            Vector3 half = mesh.bounds.extents;
            var corner = new Vector2(cell % 4 * 0.25f, 0.75f - cell / 4 * 0.25f);
            float content = 0.25f - 2f * FloorGutter;
            Vector3 along = quarter == 0 ? Vector3.right : quarter == 1 ? Vector3.forward : quarter == 2 ? Vector3.left : Vector3.back;
            for (int i = 0; i < vertices.Length; i++)
            {
                float x = (vertices[i].x - mesh.bounds.center.x) / (2f * half.x) + 0.5f;
                float z = (vertices[i].z - mesh.bounds.center.z) / (2f * half.z) + 0.5f;
                Vector2 p = quarter == 0 ? new Vector2(x, z) : quarter == 1 ? new Vector2(z, 1f - x)
                    : quarter == 2 ? new Vector2(1f - x, 1f - z) : new Vector2(1f - z, x);
                uv[i] = corner + new Vector2(FloorGutter, FloorGutter) + p * content;
                tangents[i] = new Vector4(along.x, along.y, along.z, tangents[i].w);
            }
            mesh.uv = uv;
            mesh.tangents = tangents;
        }
    }
}
