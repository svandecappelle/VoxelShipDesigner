namespace ShipDesign.Core.Procedural;

/// <summary>A point on the ship, in voxel coordinates.</summary>
public readonly record struct ShipAnchor(int X, int Y, int Z);

/// <summary>
/// Where each family of parameters attaches to the ship, so a UI can point at the thing a slider
/// actually moves.
///
/// Every member is always present, and that is the whole design constraint. The obvious approach --
/// have each growth pass record its own anchor as it builds its piece -- fails on the case that
/// matters most: with nacelles switched off, <c>GrowNacelles</c> returns immediately, no anchor is
/// recorded, the nacelle marker disappears, and the user can never switch nacelles back on. So the
/// anchors are derived instead from what exists regardless of the toggles: the per-seed
/// <c>Layout</c> and the hull envelopes, both settled before any conditional pass runs.
///
/// Plain integers, deliberately: this assembly has no WPF dependency and should keep it that way.
/// Multiply by <see cref="VoxelShipGrower.VoxelSize"/> to get world coordinates -- the meshers use
/// identity transforms throughout, so there is no other transform to undo.
///
/// The points are *nominal*. The surface-detail pass and the fragment sweep both run afterwards and
/// may have emptied the exact voxel named here; that is fine for something whose job is to say
/// "roughly there", and validating each one against the finished grid would cost more than it is
/// worth. Anchors on mirrored features (wings, nacelles) are given for the starboard side only --
/// the port twin is the same point with X negated.
/// </summary>
public sealed record ShipAnchors(
    ShipAnchor Bow,
    ShipAnchor HullMid,
    ShipAnchor Wing,
    ShipAnchor Engine,
    ShipAnchor Cockpit,
    ShipAnchor Tower,
    ShipAnchor Nacelle,
    ShipAnchor Surface)
{
    /// <summary>
    /// The eight, in a fixed order, so a caller can talk about "the third anchor" and mean the same
    /// point in two different ships.
    ///
    /// That is what the sculpt layer needs: a hand edit remembers which anchor it was made near, and
    /// the answer has to survive the ship being rebuilt at another size. A name would do as well and
    /// an index is what the layer already has to compare.
    /// </summary>
    public ShipAnchor this[int index] => index switch
    {
        0 => Bow,
        1 => HullMid,
        2 => Wing,
        3 => Engine,
        4 => Cockpit,
        5 => Tower,
        6 => Nacelle,
        _ => Surface,
    };

    public const int Count = 8;

    /// <summary>Names in the same order, for a file that has to be readable.</summary>
    public static readonly IReadOnlyList<string> Names = new[]
    {
        nameof(Bow), nameof(HullMid), nameof(Wing), nameof(Engine),
        nameof(Cockpit), nameof(Tower), nameof(Nacelle), nameof(Surface),
    };

    /// <summary>
    /// Which anchor a point belongs to: the nearest one, squared distance, mirrored X folded in.
    ///
    /// Mirrored because the anchors on paired features are given for the starboard side only, so a
    /// detail sculpted on the port wing is nearest to nothing unless the two sides are treated as
    /// the same place -- which, on a ship that is symmetric by construction, they are.
    /// </summary>
    public int NearestIndex(int x, int y, int z)
    {
        var best = 0;
        var bestDistance = long.MaxValue;

        for (var i = 0; i < Count; i++)
        {
            var anchor = this[i];
            long dx = Math.Abs(x) - Math.Abs(anchor.X);
            long dy = y - anchor.Y;
            long dz = z - anchor.Z;

            var distance = dx * dx + dy * dy + dz * dz;
            if (distance >= bestDistance) continue;

            bestDistance = distance;
            best = i;
        }

        return best;
    }
}
