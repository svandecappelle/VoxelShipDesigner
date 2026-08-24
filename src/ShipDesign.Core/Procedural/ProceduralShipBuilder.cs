using SharpGLTF.Scenes;
using SharpGLTF.Schema2;

namespace ShipDesign.Core.Procedural;

/// <summary>Grows a voxel ship and converts it to a single glTF model -- the one entry point
/// the UI layer needs for the procedural generator.</summary>
public static class ProceduralShipBuilder
{
    public static ModelRoot Build(ShipParameters p) => Build(p, out _);

    public static ModelRoot Build(ShipParameters p, out ShipAnchors anchors)
    {
        var scene = new SceneBuilder();
        VoxelMesher.AddToScene(scene, BuildVoxels(p, out anchors), VoxelShipGrower.VoxelSize, p);
        return scene.ToGltf2();
    }

    /// <summary>
    /// The raw voxel grid behind a ship, before any meshing. Exposed so a renderer can build its
    /// own geometry from it -- the studio view needs per-face occlusion, which is a property of
    /// the grid's neighbourhood and is gone by the time the model is a triangle soup.
    /// </summary>
    public static VoxelGrid BuildVoxels(ShipParameters p) => BuildVoxels(p, out _);

    /// <summary>The same grid, together with the points the parameter groups attach to. An
    /// overload rather than a signature change: most callers only want the voxels, and threading an
    /// unused <c>out</c> through all of them would be noise.</summary>
    public static VoxelGrid BuildVoxels(ShipParameters p, out ShipAnchors anchors)
    {
        var result = VoxelShipGrower.Grow(p, HullClassPreset.All[p.HullClass]);
        anchors = result.Anchors;

        // The hand edits go on last, and this is the only place they are applied. Everything that
        // wants a ship comes through here -- the glTF export above, the studio's own mesher, the
        // presentation sheet, the Unity bundle -- so all of them get the sculpt without knowing it
        // exists.
        //
        // After Grow and therefore after its fragment sweep, which is the whole reason the layer is
        // not just another pass: the sweep deletes anything not joined to the body, and a spar drawn
        // standing off the hull is precisely what it would delete.
        p.Edits?.ApplyTo(result.Grid);

        return result.Grid;
    }

    /// <summary>A call-sign-style code from the hull class prefix and the seed, e.g. "FTR-2291".</summary>
    public static string Designation(ShipParameters p) =>
        $"{HullClassPreset.All[p.HullClass].Prefix}-{1000 + (uint)p.Seed % 9000}";

    public static string MassClass(ShipParameters p)
    {
        // Beam used to stand in for the depth as well, since the two were the same number in
        // disguise. They are independent now, so the volume uses all three dimensions.
        var volume = p.Length * p.Beam * p.Depth * 2f;
        if (volume > 4000) return "CAPITAL";
        if (volume > 800) return "HEAVY";
        if (volume > 150) return "MEDIUM";
        return "LIGHT";
    }

    /// <summary>Counts triangles per node instance (not per unique mesh), matching what a
    /// real render/export triangle budget looks like when the same mesh is reused many times
    /// (mirrored wings, repeated greebles, ...).</summary>
    public static int CountTriangles(ModelRoot model)
    {
        var count = 0;
        foreach (var node in model.LogicalNodes)
        {
            if (node.Mesh is null) continue;
            foreach (var prim in node.Mesh.Primitives)
                count += prim.GetIndices().Count / 3;
        }
        return count;
    }
}
