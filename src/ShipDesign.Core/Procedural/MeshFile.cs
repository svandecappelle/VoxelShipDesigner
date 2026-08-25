using System.Numerics;
using SharpGLTF.Schema2;

namespace ShipDesign.Core.Procedural;

/// <summary>
/// Reads a mesh file down to the only thing the voxeliser wants: triangles in world space.
///
/// glTF and nothing else, here. The library that writes the ship's own exports reads them too, so
/// this side of the import costs a using directive rather than a dependency -- and the format is
/// what every modeller and every asset library can produce. The WPF layer adds OBJ, STL, PLY and OFF
/// on top, out of readers it already carries; they stay there because this assembly has no WPF in it
/// and is not about to acquire any.
/// </summary>
public static class MeshFile
{
    /// <summary>The extensions this assembly can read on its own.</summary>
    public static readonly IReadOnlyList<string> Extensions = new[] { ".glb", ".gltf" };

    public static bool CanRead(string path) =>
        Extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Every triangle in the file's default scene, with each node's transform already applied.
    ///
    /// The library evaluates the scene graph, so a model built out of parented parts arrives
    /// assembled instead of as a heap of pieces all sitting at the origin.
    /// </summary>
    public static IReadOnlyList<MeshVoxeliser.Triangle> ReadTriangles(string path)
    {
        var model = ModelRoot.Load(path);
        var scene = model.DefaultScene ?? model.LogicalScenes.FirstOrDefault();

        if (scene is null)
            return Array.Empty<MeshVoxeliser.Triangle>();

        var triangles = new List<MeshVoxeliser.Triangle>();

        foreach (var triangle in scene.EvaluateTriangles())
            triangles.Add(new MeshVoxeliser.Triangle(
                triangle.A.GetGeometry().GetPosition(),
                triangle.B.GetGeometry().GetPosition(),
                triangle.C.GetGeometry().GetPosition()));

        return triangles;
    }

    /// <summary>
    /// The same triangles, set down the way the orientation says.
    ///
    /// Which way is up is the thing most likely to be wrong on an import: glTF says Y and enough
    /// exporters disagree that a model arriving on its side is the normal case, not the exception.
    /// The first version offered one flip, Z-up to Y-up, which covered that one case and nothing
    /// else -- a model lying on its flank, or facing aft, had no answer at all.
    /// </summary>
    public static IReadOnlyList<MeshVoxeliser.Triangle> Oriented(
        IReadOnlyList<MeshVoxeliser.Triangle> triangles, MeshOrientation orientation)
    {
        if (orientation.IsIdentity) return triangles;

        var turned = new List<MeshVoxeliser.Triangle>(triangles.Count);
        foreach (var (a, b, c) in triangles)
            turned.Add(new MeshVoxeliser.Triangle(
                orientation.Apply(a), orientation.Apply(b), orientation.Apply(c)));

        return turned;
    }
}
