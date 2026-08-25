using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using ShipDesign.Core.Procedural;

namespace ShipDesign.App.Sculpting;

/// <summary>
/// Reads a mesh file into triangles, in whatever format is to hand.
///
/// glTF goes through the core assembly, which reads it with the library it already writes exports
/// with. Everything else goes through HelixToolkit's importers, which this project has been carrying
/// since the first viewport and had never been asked to read anything -- OBJ, STL, PLY and OFF cost
/// nothing but the call. That split is also why this file is here rather than in the core: the core
/// has no WPF in it and is not about to acquire any for four file formats.
/// </summary>
public static class MeshImport
{
    public static readonly IReadOnlyList<string> Extensions =
        new[] { ".glb", ".gltf", ".obj", ".stl", ".ply", ".off" };

    public const string DialogFilter =
        "Maillages 3D|*.glb;*.gltf;*.obj;*.stl;*.ply;*.off|" +
        "glTF (*.glb, *.gltf)|*.glb;*.gltf|" +
        "OBJ (*.obj)|*.obj|" +
        "STL (*.stl)|*.stl|" +
        "Tous les fichiers|*.*";

    /// <summary>Every triangle in the file, transforms applied. Throws with a readable message on a
    /// format nothing here can open, which is the one outcome the file dialog cannot prevent.</summary>
    public static IReadOnlyList<MeshVoxeliser.Triangle> Read(string path)
    {
        if (MeshFile.CanRead(path))
            return MeshFile.ReadTriangles(path);

        var extension = Path.GetExtension(path);
        if (!Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            throw new NotSupportedException($"Format « {extension} » non pris en charge.");

        // Null for a file the importer opened and found nothing in -- a valid OBJ containing only
        // materials, say. Reported as empty rather than crashed on.
        var model = new ModelImporter().Load(path, null, true);
        return model is null
            ? Array.Empty<MeshVoxeliser.Triangle>()
            : FromMedia3D(model);
    }

    /// <summary>
    /// Pulls the triangles out of a WPF model, each transformed into world space.
    ///
    /// The transform has to be accumulated down the tree rather than read off each geometry: an OBJ
    /// with grouped parts arrives as nested groups, and a part read at its local coordinates lands
    /// wherever its group is not.
    /// </summary>
    private static IReadOnlyList<MeshVoxeliser.Triangle> FromMedia3D(Model3D root)
    {
        var triangles = new List<MeshVoxeliser.Triangle>();
        Walk(root, Transform3D.Identity);
        return triangles;

        void Walk(Model3D model, Transform3D inherited)
        {
            var here = model.Transform is null or MatrixTransform3D { Matrix.IsIdentity: true }
                ? inherited
                : new MatrixTransform3D(Multiply(model.Transform, inherited));

            if (model is Model3DGroup group)
            {
                foreach (var child in group.Children) Walk(child, here);
                return;
            }

            if (model is not GeometryModel3D { Geometry: MeshGeometry3D mesh }) return;

            for (var i = 0; i + 2 < mesh.TriangleIndices.Count; i += 3)
            {
                var a = here.Transform(mesh.Positions[mesh.TriangleIndices[i]]);
                var b = here.Transform(mesh.Positions[mesh.TriangleIndices[i + 1]]);
                var c = here.Transform(mesh.Positions[mesh.TriangleIndices[i + 2]]);

                triangles.Add(new MeshVoxeliser.Triangle(Convert(a), Convert(b), Convert(c)));
            }
        }
    }

    private static Matrix3D Multiply(Transform3D inner, Transform3D outer)
    {
        var matrix = inner.Value;
        matrix.Append(outer.Value);
        return matrix;
    }

    private static Vector3 Convert(Point3D p) => new((float)p.X, (float)p.Y, (float)p.Z);
}
