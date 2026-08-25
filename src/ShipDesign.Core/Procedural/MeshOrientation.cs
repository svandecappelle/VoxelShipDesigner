using System.Numerics;

namespace ShipDesign.Core.Procedural;

/// <summary>
/// How an imported mesh is set down: one of the twenty-four ways an object can be laid on an axis
/// without tilting it.
///
/// Twenty-four and not a free rotation, deliberately. A mesh is about to be rasterised into a cubic
/// grid, and a hull turned thirty degrees comes back with staircases down every face that was flat
/// in the model -- the freedom would cost exactly the thing the import was for. Every orientation
/// that keeps flat faces flat is in here, and no orientation that does not.
///
/// Stored as three signed axis picks -- "the ship's X is minus the model's Z", and so on -- so
/// composing two turns is integer work. A matrix of floats would drift after a few dozen presses
/// and start rasterising a hull that is a fraction of a degree off square, which is the one failure
/// this representation cannot have.
/// </summary>
public readonly record struct MeshOrientation(
    int XFrom, int XSign,
    int YFrom, int YSign,
    int ZFrom, int ZSign)
{
    /// <summary>The mesh as its author left it.</summary>
    public static readonly MeshOrientation Identity = new(0, 1, 1, 1, 2, 1);

    public bool IsIdentity => this == Identity;

    public Vector3 Apply(Vector3 v)
    {
        var source = new[] { v.X, v.Y, v.Z };
        return new Vector3(
            XSign * source[XFrom],
            YSign * source[YFrom],
            ZSign * source[ZFrom]);
    }

    /// <summary>
    /// A quarter turn about the ship's beam: the nose goes up, the keel comes forward. What fixes a
    /// model that arrived standing on its tail.
    /// </summary>
    public MeshOrientation PitchedUp() => new(
        XFrom, XSign,
        ZFrom, -ZSign,
        YFrom, YSign);

    /// <summary>A quarter turn about the vertical: the bow swings to starboard. What fixes a model
    /// that arrived facing sideways.</summary>
    public MeshOrientation Yawed() => new(
        ZFrom, ZSign,
        YFrom, YSign,
        XFrom, -XSign);

    /// <summary>A quarter turn about the ship's length: the deck rolls over to port. What fixes a
    /// model that arrived lying on its flank -- and, pressed twice, one that arrived upside
    /// down.</summary>
    public MeshOrientation Rolled() => new(
        YFrom, -YSign,
        XFrom, XSign,
        ZFrom, ZSign);

    /// <summary>Which way is up, named for a person rather than for an axis. Used to label the
    /// control, so that pressing a button and reading what changed is enough to understand it.</summary>
    public string UpAxis => (YFrom, YSign) switch
    {
        (0, 1) => "+X du modèle",
        (0, -1) => "−X du modèle",
        (1, 1) => "+Y du modèle",
        (1, -1) => "−Y du modèle",
        (2, 1) => "+Z du modèle",
        _ => "−Z du modèle",
    };
}
