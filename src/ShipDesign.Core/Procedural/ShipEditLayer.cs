namespace ShipDesign.Core.Procedural;

/// <summary>One hand edit: a voxel placed in a material, or cleared when the material is null.</summary>
public readonly record struct ShipEdit(int X, int Y, int Z, VoxelMaterial? Material);

/// <summary>
/// Voxels added, cleared or repainted by hand, laid over a ship after it has been grown.
///
/// A layer and not an edited grid, and that is the whole design. The parameters stay the ship's
/// description: every slider goes on working, the file stays a couple of kilobytes of settings, and
/// a design opened on another machine still rebuilds from them. What the layer adds is the last
/// word -- the things a generator cannot be asked for because they are not a kind of thing, they
/// are this one ship's antenna.
///
/// Applied at the very end of <see cref="ProceduralShipBuilder.BuildVoxels"/>, which puts it after
/// the fragment sweep as well as after every growth pass. That ordering is deliberate rather than
/// convenient: the sweep deletes whatever is not connected to the body, and a mast someone drew
/// standing clear of the hull is exactly what it would delete. The price is that the surface passes
/// have already run, so a placed voxel is plating and not greebled plating -- the right trade, since
/// decoration is what the generator is for and this is what it is not.
///
/// Immutable, for the reason <see cref="ShipParameters.Clone"/> gives: reflection copies references,
/// so anything mutable here would be shared with the worker's snapshot. Edits therefore arrive in
/// batches -- <see cref="With(System.Collections.Generic.IEnumerable{ShipEdit})"/> copies the map
/// once for a whole brush stroke rather than once per voxel, which is the difference between a
/// stroke costing what it touches and costing the square of everything drawn so far.
/// </summary>
public sealed class ShipEditLayer
{
    /// <summary>No edits at all. What a design that has never been sculpted carries, and what the
    /// serializer writes as nothing.</summary>
    public static readonly ShipEditLayer Empty = new(Array.Empty<ShipEdit>(), mirror: true);

    private readonly Dictionary<(int X, int Y, int Z), VoxelMaterial?> _edits;

    public ShipEditLayer(IEnumerable<ShipEdit> edits, bool mirror)
    {
        Mirror = mirror;
        _edits = new Dictionary<(int, int, int), VoxelMaterial?>();

        foreach (var edit in edits)
            _edits[(edit.X, edit.Y, edit.Z)] = edit.Material;
    }

    /// <summary>
    /// Whether each edit is also applied at the mirrored X.
    ///
    /// A property of the layer rather than of each edit, and on by default, because the ship is
    /// left-right symmetric by construction: every grower call writes both sides. An edit that only
    /// took one of them would not read as an asymmetric detail, it would read as a mistake -- and
    /// the mistake is invisible from the side of the ship being worked on.
    /// </summary>
    public bool Mirror { get; }

    /// <summary>The edits, keyed by voxel. A null material means the voxel is cleared.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), VoxelMaterial?> Edits => _edits;

    public int Count => _edits.Count;

    public bool IsEmpty => _edits.Count == 0;

    /// <summary>This layer with a batch of edits laid over it, later ones winning. One copy for the
    /// whole batch: a brush stroke is a batch.</summary>
    public ShipEditLayer With(IEnumerable<ShipEdit> edits)
    {
        var combined = new List<ShipEdit>(_edits.Count);
        foreach (var ((x, y, z), material) in _edits)
            combined.Add(new ShipEdit(x, y, z, material));
        combined.AddRange(edits);

        return new ShipEditLayer(combined, Mirror);
    }

    /// <summary>This layer with one more edit. Copies the whole map, so it is for the occasional
    /// single change and never for a loop -- use the batch overload for a stroke.</summary>
    public ShipEditLayer With(ShipEdit edit) => With(new[] { edit });

    /// <summary>This layer with the voxels at these positions forgotten -- not cleared, which is
    /// itself an edit, but returned to whatever the generator makes of them. What undoing one
    /// stroke leaves behind.</summary>
    public ShipEditLayer Without(IEnumerable<(int X, int Y, int Z)> positions)
    {
        var kept = new Dictionary<(int, int, int), VoxelMaterial?>(_edits);
        foreach (var position in positions)
            kept.Remove(position);

        var edits = new List<ShipEdit>(kept.Count);
        foreach (var ((x, y, z), material) in kept)
            edits.Add(new ShipEdit(x, y, z, material));

        return new ShipEditLayer(edits, Mirror);
    }

    /// <summary>This layer mirrored, or not. Nothing else changes: the edits already recorded are
    /// the same voxels either way, they simply stop or start being echoed across the centreline.</summary>
    public ShipEditLayer WithMirror(bool mirror)
    {
        if (mirror == Mirror) return this;

        var edits = new List<ShipEdit>(_edits.Count);
        foreach (var ((x, y, z), material) in _edits)
            edits.Add(new ShipEdit(x, y, z, material));

        return new ShipEditLayer(edits, mirror);
    }

    /// <summary>Writes the layer into a grown grid. Nothing is validated: a voxel placed in mid-air
    /// stays in mid-air, which is the point of the layer existing after the fragment sweep.</summary>
    public void ApplyTo(VoxelGrid grid)
    {
        foreach (var ((x, y, z), material) in _edits)
        {
            if (material is null)
            {
                grid.Remove(x, y, z);
                if (Mirror) grid.Remove(-x, y, z);
                continue;
            }

            grid.Set(x, y, z, material.Value);
            if (Mirror) grid.Set(-x, y, z, material.Value);
        }
    }
}
