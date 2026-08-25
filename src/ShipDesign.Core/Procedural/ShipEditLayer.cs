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

    public ShipEditLayer(IEnumerable<ShipEdit> edits, bool mirror, ShipAnchors? reference = null)
    {
        Mirror = mirror;
        Reference = reference;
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

    /// <summary>
    /// Where the ship's anchors were when the coordinates below were correct.
    ///
    /// This is what lets a sculpt survive a slider. Every other parameter is a proportion and scales
    /// with the ship; these are absolute voxels, so on their own they stay put while the hull moves
    /// out from under them -- lengthen the ship and the antenna that was on the bow is left hanging
    /// in the space ahead of it.
    ///
    /// Rather than store an anchor with every edit, the layer keeps one snapshot of all eight and
    /// each edit is read against whichever it is nearest. That assignment is a function of the
    /// stored position and this snapshot, which only ever move together, so it cannot drift between
    /// one rebuild and the next.
    ///
    /// Null on a layer written before this existed, or written by hand. Those are taken literally,
    /// which is what they meant when they were written.
    /// </summary>
    public ShipAnchors? Reference { get; }

    /// <summary>The edits, keyed by voxel. A null material means the voxel is cleared.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), VoxelMaterial?> Edits => _edits;

    public int Count => _edits.Count;

    public bool IsEmpty => _edits.Count == 0;

    /// <summary>This layer with a batch of edits laid over it, later ones winning. One copy for the
    /// whole batch: a brush stroke is a batch.</summary>
    public ShipEditLayer With(IEnumerable<ShipEdit> edits) =>
        new(Existing().Concat(edits), Mirror, Reference);

    private IEnumerable<ShipEdit> Existing()
    {
        foreach (var ((x, y, z), material) in _edits)
            yield return new ShipEdit(x, y, z, material);
    }

    /// <summary>
    /// The same sculpt, written against where the anchors are now.
    ///
    /// Called before a new stroke is added, and that is what keeps the scheme honest: the stored
    /// coordinates are only correct as of one snapshot, so a stroke made after the ship changed
    /// would otherwise be recorded against the old one and shifted a second time. Baking the shift
    /// in and moving the snapshot forward makes every edit, old and new, true at the same instant.
    /// </summary>
    public ShipEditLayer Rebased(ShipAnchors current)
    {
        if (Reference is null) return new ShipEditLayer(Existing(), Mirror, current);
        if (Reference == current) return this;

        var moved = new List<ShipEdit>(_edits.Count);
        foreach (var ((x, y, z), material) in _edits)
        {
            var (dx, dy, dz) = Shift(current, x, y, z);
            moved.Add(new ShipEdit(x + dx, y + dy, z + dz, material));
        }

        return new ShipEditLayer(moved, Mirror, current);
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

        return new ShipEditLayer(edits, Mirror, Reference);
    }

    /// <summary>This layer mirrored, or not. Nothing else changes: the edits already recorded are
    /// the same voxels either way, they simply stop or start being echoed across the centreline.</summary>
    public ShipEditLayer WithMirror(bool mirror) =>
        mirror == Mirror ? this : new ShipEditLayer(Existing(), mirror, Reference);

    /// <summary>
    /// How far a stored position has to move to keep up with the ship: the displacement of the
    /// anchor it is nearest to.
    ///
    /// One anchor and not a blend of several, because a detail belongs to a part. An aerial on the
    /// bridge should follow the bridge aft when the tower slider moves it, not travel a weighted
    /// fraction of the way there and end up on the hull between the two.
    /// </summary>
    private (int X, int Y, int Z) Shift(ShipAnchors current, int x, int y, int z)
    {
        if (Reference is null) return (0, 0, 0);

        var index = Reference.NearestIndex(x, y, z);
        var from = Reference[index];
        var to = current[index];

        return (to.X - from.X, to.Y - from.Y, to.Z - from.Z);
    }

    /// <summary>Every edit at the position it currently occupies, the anchor shift applied.</summary>
    public IEnumerable<(int X, int Y, int Z, VoxelMaterial? Material)> Positioned(ShipAnchors? current)
    {
        foreach (var ((x, y, z), material) in _edits)
        {
            if (current is null || Reference is null)
            {
                yield return (x, y, z, material);
                continue;
            }

            var (dx, dy, dz) = Shift(current, x, y, z);
            yield return (x + dx, y + dy, z + dz, material);
        }
    }

    /// <summary>
    /// Placed voxels the hull has since grown over: every neighbour filled, so they sit inside the
    /// ship where nothing can see them.
    ///
    /// The one kind of leftover that can be named without guessing at intent. A detail left hanging
    /// clear of the hull might be a mistake and might be a mast -- the layer exists partly so that a
    /// mast is possible -- but a voxel nobody can look at is neither: you cannot draw a detail you
    /// cannot see, so it is always the residue of a hull that has moved.
    /// </summary>
    public IReadOnlyList<(int X, int Y, int Z)> Buried(VoxelGrid sculpted, ShipAnchors? current)
    {
        var buried = new List<(int, int, int)>();

        foreach (var (x, y, z, material) in Positioned(current))
        {
            if (material is null) continue;

            if (sculpted.IsFilled(x + 1, y, z) && sculpted.IsFilled(x - 1, y, z) &&
                sculpted.IsFilled(x, y + 1, z) && sculpted.IsFilled(x, y - 1, z) &&
                sculpted.IsFilled(x, y, z + 1) && sculpted.IsFilled(x, y, z - 1))
                buried.Add((x, y, z));
        }

        return buried;
    }

    /// <summary>Writes the layer into a grown grid. Nothing is validated: a voxel placed in mid-air
    /// stays in mid-air, which is the point of the layer existing after the fragment sweep.</summary>
    public void ApplyTo(VoxelGrid grid, ShipAnchors? current = null)
    {
        foreach (var (x, y, z, material) in Positioned(current))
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
