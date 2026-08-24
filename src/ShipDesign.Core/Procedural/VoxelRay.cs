using System.Numerics;

namespace ShipDesign.Core.Procedural;

/// <summary>Where a ray met the ship: the voxel it hit, and the face it came in through.</summary>
public readonly record struct VoxelHit(int X, int Y, int Z, int NormalX, int NormalY, int NormalZ)
{
    /// <summary>The voxel itself -- what a brush erases or repaints.</summary>
    public (int X, int Y, int Z) Voxel => (X, Y, Z);

    /// <summary>The empty voxel against the face that was hit -- where a brush puts something new.
    /// The same convention every block game uses, and the reason the normal is carried at all.</summary>
    public (int X, int Y, int Z) Against => (X + NormalX, Y + NormalY, Z + NormalZ);
}

/// <summary>
/// Finds the first filled voxel along a ray.
///
/// Cast against the grid and not against the mesh, which is the only way it can answer the question
/// being asked. The meshed model is one merged surface per material with no voxel identity left in
/// it: a hit test on it gives a point in space and a triangle, and turning that back into "which
/// voxel, entered through which face" means rounding a coordinate that is sitting exactly on a face
/// boundary -- the one place rounding is a coin toss. The grid still knows.
///
/// Amanatides and Woo's traversal: step to whichever axis boundary is nearest, one voxel at a time,
/// so no voxel along the line is missed and none is visited twice.
/// </summary>
public static class VoxelRay
{
    /// <summary>
    /// The first filled voxel along the ray, or null if it leaves the ship without meeting one.
    ///
    /// Coordinates are voxel units: divide a world position by
    /// <see cref="VoxelShipGrower.VoxelSize"/>. Voxel (x, y, z) is the unit cube centred on
    /// (x, y, z), which is where the mesher puts it, so the cube's faces lie on the half-integers.
    /// </summary>
    public static VoxelHit? Cast(VoxelGrid grid, Vector3 origin, Vector3 direction, int maxSteps = 8192)
    {
        if (grid.IsEmpty) return null;

        var length = direction.Length();
        if (length < 1e-9f || !float.IsFinite(length)) return null;
        direction /= length;

        // Skipped forward to the ship's bounding box before any stepping.
        //
        // Not an optimisation, or not only one. The traversal has to be bounded -- a ray that misses
        // would otherwise walk until a step counter stopped it -- and the only honest bound is the
        // box's own extent, which is a bound on the steps *inside* it and says nothing about getting
        // there. Sized from the box alone, a camera far enough out ran the budget dry on the way in:
        // a ray fired down the diagonal at a single voxel eight units away was reported as a miss.
        if (!ClipToGrid(grid, ref origin, direction, out var entryAxis)) return null;

        // Shifted by half a voxel so a cell spans [i, i+1) instead of [i-0.5, i+0.5). Every
        // comparison below is then a plain floor, and the awkward case -- a ray that starts exactly
        // on a face -- stops being a rounding decision.
        var position = origin + new Vector3(0.5f);

        var x = (int)MathF.Floor(position.X);
        var y = (int)MathF.Floor(position.Y);
        var z = (int)MathF.Floor(position.Z);

        var stepX = direction.X > 0 ? 1 : -1;
        var stepY = direction.Y > 0 ? 1 : -1;
        var stepZ = direction.Z > 0 ? 1 : -1;

        // Distance along the ray to the next boundary on each axis, and how far apart consecutive
        // boundaries are. An axis the ray does not move along never comes up first, which infinity
        // expresses exactly and a special case would not.
        var deltaX = Distance(direction.X);
        var deltaY = Distance(direction.Y);
        var deltaZ = Distance(direction.Z);

        var nextX = Boundary(position.X, x, direction.X, deltaX);
        var nextY = Boundary(position.Y, y, direction.Y, deltaY);
        var nextZ = Boundary(position.Z, z, direction.Z, deltaZ);

        if (grid.IsFilled(x, y, z))
        {
            // Filled on the very first cell means the ray entered the box straight into the hull,
            // which is the common case and not a special one: the face it came through is the box
            // face the clip found. Only a ray that began *inside* the box -- the camera pushed into
            // the ship -- has no entry face, and that one is answered against its own direction.
            if (entryAxis < 0)
                return new VoxelHit(x, y, z, -stepX, 0, 0);

            return new VoxelHit(x, y, z,
                entryAxis == 0 ? -stepX : 0,
                entryAxis == 1 ? -stepY : 0,
                entryAxis == 2 ? -stepZ : 0);
        }

        // The ray now starts at the box, so its extent really is the bound: no line crosses more
        // cells than the sum of the sides it spans.
        var limit = Math.Min(maxSteps,
            grid.MaxX - grid.MinX + grid.MaxY - grid.MinY + grid.MaxZ - grid.MinZ + 8);

        for (var step = 0; step < limit; step++)
        {
            int nx = 0, ny = 0, nz = 0;

            if (nextX <= nextY && nextX <= nextZ)
            {
                x += stepX;
                nextX += deltaX;
                nx = -stepX;
            }
            else if (nextY <= nextZ)
            {
                y += stepY;
                nextY += deltaY;
                ny = -stepY;
            }
            else
            {
                z += stepZ;
                nextZ += deltaZ;
                nz = -stepZ;
            }

            if (Outside(grid, x, y, z, stepX, stepY, stepZ)) return null;
            if (grid.IsFilled(x, y, z)) return new VoxelHit(x, y, z, nx, ny, nz);
        }

        return null;
    }

    /// <summary>
    /// Moves the origin up to where the ray enters the grid's box, and answers whether it enters at
    /// all. The slab test: for each axis, the interval of the ray inside that pair of planes; the
    /// ray is inside the box over the intersection of the three.
    /// </summary>
    /// <param name="entryAxis">Which axis the box was entered through, or -1 if the ray started
    /// inside it. The caller needs this for the ray that lands in a filled voxel immediately: there
    /// has been no traversal step to record a face, and the box face is the answer.</param>
    private static bool ClipToGrid(VoxelGrid grid, ref Vector3 origin, Vector3 direction, out int entryAxis)
    {
        entryAxis = -1;
        var min = new Vector3(grid.MinX - 0.5f, grid.MinY - 0.5f, grid.MinZ - 0.5f);
        var max = new Vector3(grid.MaxX + 0.5f, grid.MaxY + 0.5f, grid.MaxZ + 0.5f);

        var enter = 0f;
        var exit = float.PositiveInfinity;

        for (var axis = 0; axis < 3; axis++)
        {
            var component = axis == 0 ? direction.X : axis == 1 ? direction.Y : direction.Z;
            var start = axis == 0 ? origin.X : axis == 1 ? origin.Y : origin.Z;
            var low = axis == 0 ? min.X : axis == 1 ? min.Y : min.Z;
            var high = axis == 0 ? max.X : axis == 1 ? max.Y : max.Z;

            if (MathF.Abs(component) < 1e-9f)
            {
                // Parallel to this pair of planes: either always between them or never.
                if (start < low || start > high) return false;
                continue;
            }

            var first = (low - start) / component;
            var second = (high - start) / component;
            if (first > second) (first, second) = (second, first);

            if (first > enter)
            {
                enter = first;
                entryAxis = axis;
            }

            exit = MathF.Min(exit, second);

            if (enter > exit) return false;
        }

        // Nudged just past the face rather than landing exactly on it: the traversal floors the
        // position to find its first cell, and a coordinate sitting precisely on a boundary is the
        // one input where that answer is a coin toss.
        if (enter > 0f) origin += direction * (enter + 1e-4f);

        return true;
    }

    private static float Distance(float component) =>
        MathF.Abs(component) < 1e-9f ? float.PositiveInfinity : MathF.Abs(1f / component);

    private static float Boundary(float position, int cell, float component, float delta)
    {
        if (float.IsPositiveInfinity(delta)) return float.PositiveInfinity;

        var fraction = position - cell;
        return (component > 0 ? 1f - fraction : fraction) * delta;
    }

    /// <summary>Whether the ray has passed the grid's box on an axis and is moving away from it.
    /// Leaving on one axis is not enough on its own -- a ray can be outside in X while still
    /// travelling toward the ship.</summary>
    private static bool Outside(VoxelGrid grid, int x, int y, int z, int stepX, int stepY, int stepZ) =>
        (stepX > 0 && x > grid.MaxX) || (stepX < 0 && x < grid.MinX) ||
        (stepY > 0 && y > grid.MaxY) || (stepY < 0 && y < grid.MinY) ||
        (stepZ > 0 && z > grid.MaxZ) || (stepZ < 0 && z < grid.MinZ);
}
