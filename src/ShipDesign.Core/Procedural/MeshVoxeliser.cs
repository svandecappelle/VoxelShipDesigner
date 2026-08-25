using System.Numerics;

namespace ShipDesign.Core.Procedural;

/// <summary>
/// Turns a triangle mesh into voxels.
///
/// Two steps, and the second is the one that matters. Rasterising the triangles gives a shell --
/// correct, and hollow, which meshes into a ship with nothing inside it: every interior face is
/// exposed, the triangle count roughly doubles, and a cut through it shows a paper model. Filling
/// the inside is done by flooding the *outside* of the bounding box and keeping everything the flood
/// could not reach, which needs no winding numbers, no ray parity and no assumption about how the
/// mesh is wound.
///
/// It does assume the mesh is closed. A hole in the surface lets the flood leak inside and the part
/// comes back hollow -- correctly hollow, in the sense that nothing was invented, but not what the
/// person importing it meant. That is reported rather than hidden: a shell that was supposed to be
/// solid is something the user has to fix in their modeller, and being told is the whole difference
/// between a bug and a limitation.
/// </summary>
public static class MeshVoxeliser
{
    public readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C);

    /// <summary>What came out: the voxels, the box they occupy, and whether the inside could be
    /// filled at all.</summary>
    public sealed record Result(
        IReadOnlyList<(int X, int Y, int Z)> Cells,
        int Length, int Width, int Height,
        int ShellCells,
        bool Solid)
    {
        public bool IsEmpty => Cells.Count == 0;
    }

    /// <summary>Largest box the voxeliser will rasterise into, per side. A part is a part; asking
    /// for one four hundred voxels long is asking for the whole ship, and the flood fill allocates
    /// a dense array of the box.</summary>
    public const int MaxSide = 256;

    /// <summary>
    /// Rasterises the mesh into a box whose longest side is <paramref name="longestSide"/> voxels,
    /// with the result sitting in the positive octant from the origin.
    ///
    /// The caller places it. Keeping the voxeliser ignorant of where the part goes is what lets the
    /// same result be dropped at any station without rasterising again.
    /// </summary>
    public static Result Voxelise(IReadOnlyList<Triangle> triangles, int longestSide, bool fill = true)
    {
        if (triangles.Count == 0)
            return new Result(Array.Empty<(int, int, int)>(), 0, 0, 0, 0, false);

        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);

        foreach (var (a, b, c) in triangles)
        {
            min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
            max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
        }

        var extent = max - min;
        var longest = MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z));
        if (longest <= 1e-6f)
            return new Result(Array.Empty<(int, int, int)>(), 0, 0, 0, 0, false);

        var side = Math.Clamp(longestSide, 2, MaxSide);
        var scale = side / longest;

        var shell = new HashSet<(int X, int Y, int Z)>();

        foreach (var (a, b, c) in triangles)
        {
            var pa = (a - min) * scale;
            var pb = (b - min) * scale;
            var pc = (c - min) * scale;

            // Sampled over the triangle rather than tested against each cell it might touch.
            //
            // A separating-axis triangle/box test is the exact answer and about four times the code;
            // sampling at half a voxel is exact enough that no cell along an edge is skipped, which
            // is the only property that matters here -- a gap in the shell is a hole the fill leaks
            // through, and a cell sampled twice costs a hash lookup.
            var steps = (int)MathF.Ceiling(2f * MathF.Max(
                (pb - pa).Length(), MathF.Max((pc - pb).Length(), (pa - pc).Length())));
            steps = Math.Max(1, steps);

            for (var i = 0; i <= steps; i++)
            for (var j = 0; j <= steps - i; j++)
            {
                var u = i / (float)steps;
                var v = j / (float)steps;
                var q = pa * (1f - u - v) + pb * u + pc * v;

                shell.Add(((int)MathF.Round(q.X), (int)MathF.Round(q.Y), (int)MathF.Round(q.Z)));
            }
        }

        var width = (int)MathF.Round(extent.X * scale) + 1;
        var height = (int)MathF.Round(extent.Y * scale) + 1;
        var length = (int)MathF.Round(extent.Z * scale) + 1;

        if (!fill)
            return new Result(shell.ToList(), length, width, height, shell.Count, false);

        var filled = Fill(shell, width, height, length, out var solid);
        return new Result(filled, length, width, height, shell.Count, solid);
    }

    /// <summary>
    /// Everything the outside cannot reach.
    ///
    /// The flood runs over a box one cell larger than the part on every side, so it always has
    /// somewhere to start: seeded inside the part's own bounds, a mesh touching its bounding box
    /// would trap the flood in a corner and the whole box would come back solid.
    /// </summary>
    private static List<(int X, int Y, int Z)> Fill(
        HashSet<(int X, int Y, int Z)> shell, int width, int height, int length, out bool solid)
    {
        var sx = width + 2;
        var sy = height + 2;
        var sz = length + 2;

        var outside = new bool[sx * sy * sz];
        int Index(int x, int y, int z) => (x * sy + y) * sz + z;

        var queue = new Queue<(int X, int Y, int Z)>();
        outside[Index(0, 0, 0)] = true;
        queue.Enqueue((0, 0, 0));

        while (queue.Count > 0)
        {
            var (x, y, z) = queue.Dequeue();

            foreach (var (dx, dy, dz) in Neighbours)
            {
                int nx = x + dx, ny = y + dy, nz = z + dz;
                if (nx < 0 || ny < 0 || nz < 0 || nx >= sx || ny >= sy || nz >= sz) continue;

                var at = Index(nx, ny, nz);
                if (outside[at] || shell.Contains((nx - 1, ny - 1, nz - 1))) continue;

                outside[at] = true;
                queue.Enqueue((nx, ny, nz));
            }
        }

        var cells = new List<(int X, int Y, int Z)>(shell.Count);
        var interior = 0;

        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
        for (var z = 0; z < length; z++)
        {
            if (outside[Index(x + 1, y + 1, z + 1)]) continue;

            cells.Add((x, y, z));
            if (!shell.Contains((x, y, z))) interior++;
        }

        // A closed mesh has an inside. One that came back with nothing but its own shell either has
        // a hole in it or encloses no volume at all, and either way the caller should say so rather
        // than present a hollow part as a solid one.
        solid = interior > 0;
        return cells;
    }

    private static readonly (int X, int Y, int Z)[] Neighbours =
    {
        (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1),
    };
}
