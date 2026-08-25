using SharpGLTF.Scenes;
using SharpGLTF.Schema2;

namespace ShipDesign.Core.Procedural;

/// <summary>Grows a voxel ship and converts it to a single glTF model -- the one entry point
/// the UI layer needs for the procedural generator.</summary>
public static class ProceduralShipBuilder
{
    public static ModelRoot Build(ShipParameters p) => Build(p, out _);

    public static ModelRoot Build(ShipParameters p, out ShipAnchors anchors) =>
        Build(p, BuildVoxels(p, out anchors));

    /// <summary>
    /// The glTF for a grid that has already been built.
    ///
    /// Separated from the grid so the editor can mesh a ship it did not just grow. Meshing is the
    /// larger half of the work either way -- measured at 122 ms against 81 ms of growth on a
    /// fighter, and 1249 against 792 on a star destroyer -- so this split is what makes a brush
    /// stroke cost the mesh and not the whole ship.
    /// </summary>
    public static ModelRoot Build(ShipParameters p, VoxelGrid voxels)
    {
        var scene = new SceneBuilder();
        VoxelMesher.AddToScene(scene, voxels, VoxelShipGrower.VoxelSize, p);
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
        var hull = GrowHull(p, out anchors);
        return Sculpted(p, hull, anchors);
    }

    /// <summary>
    /// The ship as the generator makes it, before any hand edits.
    ///
    /// Exposed for the editor, which holds on to this between strokes: the sculpt changes what is
    /// laid over the hull and never the hull, so regrowing it for every brush click would be
    /// several hundred milliseconds spent reproducing the identical grid.
    /// </summary>
    public static VoxelGrid GrowHull(ShipParameters p, out ShipAnchors anchors)
    {
        if (p.IsImportedHull)
        {
            // Nothing is grown and nothing is seated: the mesh is the ship. The anchors come back
            // at the origin because there is nothing for them to describe -- they are derived from
            // the layout and the envelopes, and an imported hull has neither. Callers that draw
            // them are expected to notice IsImportedHull and stop, which is more honest than
            // inventing eight points on a bounding box and pretending they mean something.
            anchors = Origin;
            return LayerToGrid(p.ImportedHull!);
        }

        var result = VoxelShipGrower.Grow(p, HullClassPreset.All[p.HullClass]);
        anchors = result.Anchors;
        return result.Grid;
    }

    /// <summary>Anchors that describe nothing, for a ship the generator did not build.</summary>
    private static readonly ShipAnchors Origin = new(
        new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0),
        new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0), new ShipAnchor(0, 0, 0));

    private static VoxelGrid LayerToGrid(ShipEditLayer layer)
    {
        var grid = new VoxelGrid();
        layer.ApplyTo(grid);
        return grid;
    }

    /// <summary>
    /// A grown hull with the hand edits laid over it. The one place the layer is applied, so
    /// everything that wants a ship -- the glTF export, the studio's own mesher, the presentation
    /// sheet, the Unity bundle -- gets the sculpt without knowing it exists.
    ///
    /// After growth and therefore after its fragment sweep, which is the whole reason the layer is
    /// not just one more pass: the sweep deletes anything not joined to the body, and a spar drawn
    /// standing off the hull is precisely what it would delete.
    ///
    /// Copies rather than writing into what it was handed, and returns the original untouched when
    /// there is nothing to lay over it. The editor's cached hull would otherwise accumulate every
    /// stroke ever made, on top of the layer that already describes them.
    /// </summary>
    /// <param name="anchors">Where this ship's anchors are, so the layer can put each edit where its
    /// part has moved to. Without them the coordinates are taken literally, which is right for a
    /// layer that never recorded any.</param>
    public static VoxelGrid Sculpted(ShipParameters p, VoxelGrid grown, ShipAnchors? anchors = null)
    {
        if (p.Edits is null || p.Edits.IsEmpty) return grown;

        var sculpted = grown.Copy();
        p.Edits.ApplyTo(sculpted, anchors);
        return sculpted;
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
