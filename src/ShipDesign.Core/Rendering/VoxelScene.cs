using System.Numerics;
using ShipDesign.Core.Procedural;

namespace ShipDesign.Core.Rendering;

/// <summary>
/// A voxel grid arranged for tracing rays through, rather than for building ships in.
///
/// <see cref="VoxelGrid"/> is a dictionary, which is right for growing a ship: coordinates arrive
/// sparse and unordered, and the grower asks about scattered columns. It is wrong for a renderer. A
/// path tracer casts millions of rays, each stepping through tens of cells, and a hash lookup per
/// step dominates everything else. Here the same voxels are copied once into a flat array indexed by
/// position, which turns each step into one bounds check and one array read.
///
/// A uniform grid is also why tracing this is cheap at all. Triangle renderers need a BVH or a k-d
/// tree because triangles are scattered in space; voxels are already a perfect spatial index, so the
/// classic Amanatides-Woo walk visits exactly the cells the ray passes through, in order, with no
/// acceleration structure to build and none to keep.
/// </summary>
public sealed class VoxelScene
{
    // 0 means empty; anything else is (material + 1). One byte per cell: a large ship's box comes to
    // a few tens of megabytes, which is a fair price for making the inner loop a single indexed read.
    private readonly byte[] _cells;

    public int MinX { get; }
    public int MinY { get; }
    public int MinZ { get; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }

    /// <summary>Size of one voxel in world units, so callers can work in the coordinates the meshers
    /// already use.</summary>
    public float VoxelSize { get; }

    public Vector3 Centre => new(
        (MinX + SizeX * 0.5f) * VoxelSize,
        (MinY + SizeY * 0.5f) * VoxelSize,
        (MinZ + SizeZ * 0.5f) * VoxelSize);

    /// <summary>Radius of a sphere enclosing the ship, for framing a camera around it.</summary>
    public float Radius => 0.5f * VoxelSize *
        MathF.Sqrt(SizeX * (float)SizeX + SizeY * (float)SizeY + SizeZ * (float)SizeZ);

    public VoxelScene(VoxelGrid grid, float voxelSize)
    {
        VoxelSize = voxelSize;

        if (grid.IsEmpty)
        {
            SizeX = SizeY = SizeZ = 1;
            _cells = new byte[1];
            return;
        }

        // One cell of padding all round. A bounce starts its ray just outside a surface, and a ray
        // leaving the outermost voxel would otherwise index past the array before the loop's own
        // bounds check had a chance to end it.
        MinX = grid.MinX - 1;
        MinY = grid.MinY - 1;
        MinZ = grid.MinZ - 1;
        SizeX = grid.MaxX - grid.MinX + 3;
        SizeY = grid.MaxY - grid.MinY + 3;
        SizeZ = grid.MaxZ - grid.MinZ + 3;

        _cells = new byte[(long)SizeX * SizeY * SizeZ];

        foreach (var ((x, y, z), material) in grid.Voxels)
            _cells[Index(x - MinX, y - MinY, z - MinZ)] = (byte)((int)material + 1);
    }

    private long Index(int x, int y, int z) => ((long)z * SizeY + y) * SizeX + x;

    /// <summary>Material at a cell in grid-local coordinates, or null outside the grid or in empty
    /// space.</summary>
    public VoxelMaterial? At(int lx, int ly, int lz)
    {
        if ((uint)lx >= (uint)SizeX || (uint)ly >= (uint)SizeY || (uint)lz >= (uint)SizeZ) return null;
        var cell = _cells[Index(lx, ly, lz)];
        return cell == 0 ? null : (VoxelMaterial)(cell - 1);
    }

    public readonly record struct Hit(
        VoxelMaterial Material, Vector3 Position, Vector3 Normal,
        int VoxelX, int VoxelY, int VoxelZ, float Distance);

    /// <summary>
    /// Walks the ray until it meets a solid voxel. Coordinates are world units. The returned normal
    /// is the axis-aligned face normal, exact rather than interpolated: voxels have no curvature to
    /// smooth, and faking one would blur the very edges this art style rests on.
    /// </summary>
    public bool Trace(Vector3 origin, Vector3 direction, float maxDistance, out Hit hit)
    {
        hit = default;

        // Work in cell units, so one step along an axis is exactly 1.
        var o = origin / VoxelSize;
        var d = direction;
        var limit = maxDistance / VoxelSize;

        // Skip the empty space between the camera and the ship. Without this the walk spends its
        // whole budget crossing vacuum and reports a miss on a ship in plain view.
        if (!EnterBox(ref o, d, out var travelled, limit)) return false;

        int lx = (int)MathF.Floor(o.X) - MinX;
        int ly = (int)MathF.Floor(o.Y) - MinY;
        int lz = (int)MathF.Floor(o.Z) - MinZ;

        int stepX = d.X > 0f ? 1 : -1, stepY = d.Y > 0f ? 1 : -1, stepZ = d.Z > 0f ? 1 : -1;

        // Distance along the ray between successive crossings of each axis' cell boundaries. A ray
        // parallel to an axis never crosses it, which is what the infinity stands for.
        var tDeltaX = d.X == 0f ? float.PositiveInfinity : MathF.Abs(1f / d.X);
        var tDeltaY = d.Y == 0f ? float.PositiveInfinity : MathF.Abs(1f / d.Y);
        var tDeltaZ = d.Z == 0f ? float.PositiveInfinity : MathF.Abs(1f / d.Z);

        var tMaxX = FirstCrossing(o.X, d.X, tDeltaX);
        var tMaxY = FirstCrossing(o.Y, d.Y, tDeltaY);
        var tMaxZ = FirstCrossing(o.Z, d.Z, tDeltaZ);

        // The cell the ray starts in counts. A bounce leaving a surface can begin inside a
        // neighbouring solid, and jumping straight to the first boundary would step over it.
        if (At(lx, ly, lz) is { } inside)
        {
            hit = new Hit(inside, origin, -Vector3.Normalize(d), lx + MinX, ly + MinY, lz + MinZ, 0f);
            return true;
        }

        while (true)
        {
            Vector3 normal;
            float t;

            if (tMaxX <= tMaxY && tMaxX <= tMaxZ)
            {
                t = tMaxX; lx += stepX; tMaxX += tDeltaX; normal = new Vector3(-stepX, 0f, 0f);
            }
            else if (tMaxY <= tMaxZ)
            {
                t = tMaxY; ly += stepY; tMaxY += tDeltaY; normal = new Vector3(0f, -stepY, 0f);
            }
            else
            {
                t = tMaxZ; lz += stepZ; tMaxZ += tDeltaZ; normal = new Vector3(0f, 0f, -stepZ);
            }

            if (travelled + t > limit) return false;
            if ((uint)lx >= (uint)SizeX || (uint)ly >= (uint)SizeY || (uint)lz >= (uint)SizeZ) return false;

            var cell = _cells[Index(lx, ly, lz)];
            if (cell == 0) continue;

            var distance = (travelled + t) * VoxelSize;
            hit = new Hit(
                (VoxelMaterial)(cell - 1),
                origin + direction * distance,
                normal,
                lx + MinX, ly + MinY, lz + MinZ,
                distance);
            return true;
        }
    }

    /// <summary>Whether anything solid lies within <paramref name="maxDistance"/> along the ray.
    /// Shadow and occlusion rays only ask whether something is there, and answering that instead of
    /// describing what was hit is most of a path tracer's work.</summary>
    public bool Occluded(Vector3 origin, Vector3 direction, float maxDistance) =>
        Trace(origin, direction, maxDistance, out _);

    /// <summary>
    /// Advances the ray to where it enters the grid's box, reporting how far that took. A slab test:
    /// the ray is inside the box over the interval where all three axis intervals overlap.
    /// </summary>
    private bool EnterBox(ref Vector3 o, Vector3 d, out float travelled, float limit)
    {
        travelled = 0f;
        float lo = 0f, hi = limit;

        for (var axis = 0; axis < 3; axis++)
        {
            var origin = axis == 0 ? o.X : axis == 1 ? o.Y : o.Z;
            var dir = axis == 0 ? d.X : axis == 1 ? d.Y : d.Z;
            var min = axis == 0 ? MinX : axis == 1 ? MinY : MinZ;
            var size = axis == 0 ? SizeX : axis == 1 ? SizeY : SizeZ;

            float boxLo = min, boxHi = min + size;

            if (MathF.Abs(dir) < 1e-9f)
            {
                // Parallel to this axis: the ray is either always within its slab or never.
                if (origin < boxLo || origin > boxHi) return false;
                continue;
            }

            var t1 = (boxLo - origin) / dir;
            var t2 = (boxHi - origin) / dir;
            if (t1 > t2) (t1, t2) = (t2, t1);

            lo = MathF.Max(lo, t1);
            hi = MathF.Min(hi, t2);
            if (lo > hi) return false;
        }

        // Nudge just inside, so the floor below lands in the entry cell rather than exactly on the
        // boundary between it and the cell outside.
        travelled = lo;
        o += d * (lo + 1e-4f);
        return true;
    }

    private static float FirstCrossing(float position, float direction, float delta)
    {
        if (direction == 0f) return float.PositiveInfinity;
        var cell = MathF.Floor(position);
        var offset = direction > 0f ? cell + 1f - position : position - cell;
        return offset * delta;
    }
}
