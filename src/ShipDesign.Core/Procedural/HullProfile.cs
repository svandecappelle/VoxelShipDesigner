namespace ShipDesign.Core.Procedural;

/// <summary>
/// A hull outline drawn by hand: control values evenly spaced from bow (u = 0) to stern (u = 1),
/// each the hull's half-width or half-height at that station as a fraction of its maximum.
///
/// This is the same thing <see cref="HullShapeProfile.WidthAt"/> returns for a named planform, and
/// deliberately so: a drawn profile enters the generator through the one function every hull
/// already goes through, so terraces, wings, nacelles, the surface pass and the fragment sweep all
/// keep working without knowing the shape was drawn rather than chosen.
///
/// Immutable, and that is load-bearing rather than a preference. <see cref="ShipParameters.Clone"/>
/// snapshots by reflection and copies every property across by reference; a profile the UI could
/// mutate in place would be the *same* object the worker thread is reading, which is exactly the
/// half-of-one-setting-and-half-of-the-next bug the snapshot exists to prevent. Moving a control
/// point returns a new profile instead -- nine floats, so the copy costs nothing.
///
/// Stations are evenly spaced rather than free (u, v) pairs. An editor whose points can only move
/// vertically cannot be made ambiguous: points never cross, the curve stays a function of u, and no
/// drag ever has to be refused. The price is that a feature cannot be put at an arbitrary station,
/// which at nine of them is hard to notice.
/// </summary>
public sealed class HullProfile
{
    /// <summary>Stations a profile gets when one is created from a named shape. Enough for a
    /// pinched waist or a flared bow, few enough that every point is comfortably draggable in a
    /// panel a couple of hundred pixels wide.</summary>
    public const int DefaultStationCount = 9;

    /// <summary>A curve needs two ends. Fewer is not a shorter profile, it is not a profile.</summary>
    public const int MinStationCount = 2;

    /// <summary>Ceiling on what a file may carry. The editor never writes more than the default;
    /// this is only here so a hand-written or corrupt file cannot make the sampling loop expensive.
    /// Well above any station count a person would place by hand.</summary>
    public const int MaxStationCount = 64;

    private readonly float[] _stations;

    /// <summary>
    /// Takes whatever it is given and makes a profile of it: values outside 0..1 are clamped, a
    /// non-finite one becomes 0, and a list that is too short or too long is padded or cut.
    ///
    /// Tolerant on purpose, for the same reason the design file's readers are: this is reached from
    /// JSON, which can say anything at all, and one bad number should cost the curve's shape rather
    /// than the whole design.
    /// </summary>
    public HullProfile(IReadOnlyList<float>? stations)
    {
        var count = Math.Clamp(stations?.Count ?? 0, MinStationCount, MaxStationCount);
        _stations = new float[count];

        for (var i = 0; i < count; i++)
        {
            var value = stations is not null && i < stations.Count ? stations[i] : 0f;
            _stations[i] = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
        }
    }

    /// <summary>The control values, bow first.</summary>
    public IReadOnlyList<float> Stations => _stations;

    /// <summary>
    /// The profile at <paramref name="u"/>, interpolated through the control values with a
    /// Catmull-Rom spline so the hull comes out as a curve rather than as a run of facets.
    ///
    /// The result is clamped back into 0..1 because the spline overshoots: a point dragged to the
    /// top with lower neighbours either side bulges past 1 between them, and 1 is not a taste limit
    /// here -- it is the beam the bounding-volume estimate was computed from.
    /// </summary>
    public float At(float u)
    {
        u = Math.Clamp(u, 0f, 1f);

        var n = _stations.Length;
        var t = u * (n - 1);
        var i = Math.Min((int)t, n - 2);
        var f = t - i;

        // The end tangents repeat the endpoint rather than wrapping: a hull's bow and stern are not
        // continuous with each other, and a curve that ran off one end into the other would flare
        // the bow to match the stern.
        var p0 = _stations[Math.Max(i - 1, 0)];
        var p1 = _stations[i];
        var p2 = _stations[i + 1];
        var p3 = _stations[Math.Min(i + 2, n - 1)];

        var value = 0.5f * (
            2f * p1
            + (p2 - p0) * f
            + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f * f
            + (3f * p1 - p0 - 3f * p2 + p3) * f * f * f);

        return Math.Clamp(value, 0f, 1f);
    }

    /// <summary>The same profile with one station moved. Out-of-range indices are ignored rather
    /// than throwing: the caller is a mouse drag, and a drag that lands nowhere should do nothing.</summary>
    public HullProfile With(int index, float value)
    {
        if (index < 0 || index >= _stations.Length) return this;

        var moved = (float[])_stations.Clone();
        moved[index] = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;
        return new HullProfile(moved);
    }

    /// <summary>A profile sampling an arbitrary curve at evenly spaced stations.</summary>
    public static HullProfile Sample(Func<float, float> curve, int stationCount = DefaultStationCount)
    {
        var count = Math.Clamp(stationCount, MinStationCount, MaxStationCount);
        var values = new float[count];
        for (var i = 0; i < count; i++)
            values[i] = curve(i / (float)(count - 1));
        return new HullProfile(values);
    }

    /// <summary>
    /// The width profile of a named planform, as control points.
    ///
    /// This is what makes the free editor usable: switching to a drawn hull hands over the shape
    /// that was on screen a moment ago, so the first thing to do is bend a curve rather than invent
    /// one from a flat line.
    /// </summary>
    public static HullProfile WidthOf(HullShape shape, float taper, int stationCount = DefaultStationCount) =>
        Sample(u => HullShapeProfile.WidthAt(shape, u, taper), stationCount);

    /// <summary>The height profile of a named planform, as control points.</summary>
    public static HullProfile HeightOf(HullShape shape, float taper, int stationCount = DefaultStationCount) =>
        Sample(u => HullShapeProfile.HeightAt(shape, u, taper), stationCount);

    /// <summary>
    /// The hollow of a named planform, as control points on the same scale as the outline.
    ///
    /// Converted out of the fraction the named shapes carry, so switching a ring or a slotted disc
    /// to the drawn shape hands over a hole that is actually where its hole was -- rather than the
    /// solid hull the drawn shape would otherwise start from, which is not the shape that was on
    /// screen a moment earlier.
    /// </summary>
    public static HullProfile InnerOf(HullShape shape, float taper, int stationCount = DefaultStationCount) =>
        Sample(u => HullShapeProfile.InnerFractionAt(shape, u) * HullShapeProfile.WidthAt(shape, u, taper),
            stationCount);
}
