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
    /// The same triangles, rotated so the model's own up axis becomes the ship's.
    ///
    /// glTF says Y is up, and enough exporters disagree in practice that a part arriving on its side
    /// is the single most likely thing to go wrong on an import. One flip covers the case that
    /// actually happens; anything past that is a modelling problem and belongs in the modeller.
    /// </summary>
    public static IReadOnlyList<MeshVoxeliser.Triangle> ZUpToYUp(IReadOnlyList<MeshVoxeliser.Triangle> triangles)
    {
        static Vector3 Turn(Vector3 v) => new(v.X, v.Z, -v.Y);

        var turned = new List<MeshVoxeliser.Triangle>(triangles.Count);
        foreach (var (a, b, c) in triangles)
            turned.Add(new MeshVoxeliser.Triangle(Turn(a), Turn(b), Turn(c)));

        return turned;
    }
}
