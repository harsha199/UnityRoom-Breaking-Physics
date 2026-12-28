using System.Collections.Generic;
using RageRoom;
using UnityEngine;

/// <summary>Break graphs built in code for the glue-solver tests: boxes of equal cells, glued face to face.</summary>
static class Graphs
{
    /// <summary>
    /// The impulse (N·s) at <paramref name="at"/> whose stress puts <paramref name="timesCapacity"/> × its capacity on
    /// bond <paramref name="bond"/> if the bond sat right there: how tests size a hit in the solver's own terms.
    /// </summary>
    public static float Impulse(RageRoom.BondSolver s, float timesCapacity, UnityEngine.Vector3 at, int bond = 0, float radius = 0f)
        => timesCapacity * s.Capacity(bond) / (s.Area(bond) * s.StressPerImpulse(at, radius));

    /// <summary>
    /// nx × ny × nz equal cells filling a box of <paramref name="size"/> centred on the origin. Piece index is
    /// (x·ny + y)·nz + z, as in the fixtures. Cells are grouped into chunks of <paramref name="chunkCells"/>;
    /// bonds between chunks are marked betweenChunks.
    /// </summary>
    public static BreakGraph Grid(int nx, int ny, int nz, Vector3 size, Vector3Int chunkCells, RealMaterial material = RealMaterial.Glass)
    {
        var cell = new Vector3(size.x / nx, size.y / ny, size.z / nz);
        int n = nx * ny * nz;
        int cx = Mathf.Max(1, chunkCells.x), cy = Mathf.Max(1, chunkCells.y), cz = Mathf.Max(1, chunkCells.z);
        int chunksY = (ny + cy - 1) / cy, chunksZ = (nz + cz - 1) / cz;
        var pieces = new BreakGraph.Piece[n];
        int Index(int x, int y, int z) => (x * ny + y) * nz + z;
        Vector3 Centre(int x, int y, int z) => new Vector3((x + 0.5f) * cell.x - size.x * 0.5f, (y + 0.5f) * cell.y - size.y * 0.5f, (z + 0.5f) * cell.z - size.z * 0.5f);
        for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
                for (int z = 0; z < nz; z++)
                    pieces[Index(x, y, z)] = new BreakGraph.Piece
                    {
                        name = "grid_piece_" + Index(x, y, z).ToString("000"),
                        centroid = Centre(x, y, z),
                        volume = cell.x * cell.y * cell.z,
                        massFraction = 1f / n,
                        chunk = ((x / cx) * chunksY + y / cy) * chunksZ + z / cz,
                        material = material,
                    };
        var bonds = new List<BreakGraph.Bond>();
        void Bond(int a, int b, float area, Vector3 normal)
        {
            bonds.Add(new BreakGraph.Bond
            {
                a = a, b = b, area = area, normal = normal,
                centroid = (pieces[a].centroid + pieces[b].centroid) * 0.5f,
                betweenChunks = pieces[a].chunk != pieces[b].chunk,
            });
        }
        for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
                for (int z = 0; z < nz; z++)
                {
                    if (x + 1 < nx) Bond(Index(x, y, z), Index(x + 1, y, z), cell.y * cell.z, Vector3.right);
                    if (y + 1 < ny) Bond(Index(x, y, z), Index(x, y + 1, z), cell.x * cell.z, Vector3.up);
                    if (z + 1 < nz) Bond(Index(x, y, z), Index(x, y, z + 1), cell.x * cell.y, Vector3.forward);
                }
        var g = ScriptableObject.CreateInstance<BreakGraph>();
        g.material = material;
        g.pieces = pieces;
        g.bonds = bonds.ToArray();
        g.size = size;
        return g;
    }

    /// <summary>A flat pane w × h, t thick (along z), cut into nx × ny cells in one chunk.</summary>
    public static BreakGraph Pane(float w, float h, float t, int nx, int ny, RealMaterial material = RealMaterial.Glass)
        => Grid(nx, ny, 1, new Vector3(w, h, t), new Vector3Int(nx, ny, 1), material);
}
