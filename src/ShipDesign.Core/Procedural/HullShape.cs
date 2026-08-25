namespace ShipDesign.Core.Procedural;

/// <summary>
/// The overall planform of a hull -- where along its length it is widest, and how it closes at
/// bow and stern. This is the coarsest shape control there is: two ships sharing a class, seed and
/// size still read as different designs if their planforms differ.
/// </summary>
public enum HullShape
{
    /// <summary>Long pointed bow opening into a broad after-body. The interceptor silhouette.</summary>
    Dart,

    /// <summary>Narrow at the bow, widening steadily to a broad stern -- the classic capital-ship
    /// arrowhead.</summary>
    Wedge,

    /// <summary>Widest amidships, closing toward both ends. Reads as a hauler or a liner.</summary>
    Spindle,

    /// <summary>Near-constant width with blunt ends: an industrial block.</summary>
    Slab,

    /// <summary>Broad bow, pinched waist, moderate stern -- a command-ship profile.</summary>
    Hammerhead,

    /// <summary>A broad, flat disc: wider than it is long, and thin. Unlike the elongated shapes
    /// its width comes from the ship's length rather than its beam, or it would just be a long
    /// ellipse.</summary>
    Saucer,

    /// <summary>A disc with the middle cut out -- an annulus. Closes to solid at bow and stern so
    /// the ring is a single continuous band.</summary>
    Ring,

    /// <summary>A hull split into two prongs at the bow that merge into a common after-body.</summary>
    Fork,

    /// <summary>
    /// A cube: square in plan, square in section, flat on all six faces.
    ///
    /// Appended rather than slotted next to <see cref="Slab"/> on purpose. Designs are saved with
    /// enum names now, so reordering would not corrupt a file, but the value is also the index into
    /// the icon and label tables, and inserting in the middle is the kind of change that goes wrong
    /// quietly.
    /// </summary>
    Cube,

    /// <summary>
    /// A ball: circular in plan, circular in section, the same across all three axes.
    ///
    /// Reachable in outline from a spindle at equal length, beam and depth, and not in fact: the
    /// spindle's profile is not symmetric fore and aft, and the hull section carries a dorsal rise
    /// and a shallower keel that between them make a teardrop. A cockpit ball has no top and no
    /// front, which is the same argument the cube makes and needs the same answer.
    /// </summary>
    Sphere,

    /// <summary>
    /// A disc with its stern squared off and its bow split into two prongs reaching forward.
    ///
    /// Neither of the two shapes it looks like a combination of. A saucer has no slot, and a fork is
    /// not a disc -- which matters for more than its outline, because being a disc is what decides
    /// the structure the hull gets: concentric decks and radial ribs rather than the fore-and-aft
    /// terraces an elongated hull takes, and terraces running bow to stern across a round hull is
    /// exactly what made the first attempt at this ship read as a lumpy oval.
    /// </summary>
    SlottedDisc,

    /// <summary>
    /// No planform at all: the outline is whatever <see cref="ShipParameters.CustomWidthProfile"/>
    /// and <see cref="ShipParameters.CustomHeightProfile"/> have been drawn as.
    ///
    /// The eleven shapes above it each make an argument about what a hull is -- a dart's parallel
    /// after-body, a hammerhead's waist, a disc's circle. This one makes none, which is why it is
    /// last in the list rather than among them, and why it is the only shape the seed does not
    /// wander over: a curve drawn by hand is the answer, not a suggestion the generator is free to
    /// improve on.
    /// </summary>
    Custom,
}

/// <summary>Width profiles for <see cref="HullShape"/>.</summary>
public static class HullShapeProfile
{
    /// <summary>
    /// Relative half-width at <paramref name="u"/> along the hull (0 at the bow, 1 at the stern),
    /// normalized so the widest point of every shape returns 1. <paramref name="taper"/> sharpens
    /// (high) or blunts (low) whichever end the shape tapers to, so the nose slider stays
    /// meaningful across all of them.
    /// </summary>
    /// <param name="custom">The drawn curve, read only by <see cref="HullShape.Custom"/>. A drawn
    /// hull with no curve yet falls back to a dart rather than to nothing: that state is reachable
    /// from a file naming the shape without carrying the profile, and a hull of half-width zero is
    /// not a thinner ship, it is an empty grid.</param>
    public static float WidthAt(HullShape shape, float u, float taper, HullProfile? custom = null)
    {
        u = Math.Clamp(u, 0f, 1f);
        var sharpness = 0.45f + taper * 1.1f;

        return shape switch
        {
            HullShape.Custom => custom is not null ? custom.At(u) : WidthAt(HullShape.Dart, u, taper),

            // Long point at the bow opening into a broad after-body that stays full to the stern.
            // The near-parallel rear is what separates it from a spindle, which closes at both ends.
            HullShape.Dart => u < 0.42f
                ? MathF.Pow(u / 0.42f, sharpness)
                : 1f - (u - 0.42f) / 0.58f * 0.08f,

            // Monotonic widening: the stern is the widest part of the ship.
            HullShape.Wedge => MathF.Pow(u, sharpness * 0.75f) * 0.88f + 0.12f * u,

            // Closes hard at both ends, fullest amidships.
            HullShape.Spindle => MathF.Pow(MathF.Sin(u * MathF.PI), 0.95f),

            // Blunt and near-parallel: only the extreme ends pull in at all.
            // No profile at all: every slice is the full width, which is what makes the six faces
            // flat. The chamfers a slab carries at bow and stern are exactly what a cube must not
            // have.
            HullShape.Cube => 1f,

            // A circle, exactly: the half-width at u is the height of a unit circle above it.
            HullShape.Sphere => MathF.Sqrt(MathF.Max(0f, 1f - (2f * u - 1f) * (2f * u - 1f))),

            // The same circle, held at both ends rather than closed. Ahead of the bow station the
            // outline stops narrowing, which is what carries the two prongs forward with parallel
            // outer edges instead of tapering them to a point; behind the stern station it stops
            // too, which squares off the transom the engine bank has to span.
            // Ahead of the bow station the outline stops following the circle and runs almost
            // straight: these are the mandibles, and what makes them read as jaws rather than as a
            // pointed bow is that their outer edges are very nearly parallel. They were closing by
            // a fifth over their length, which is a taper you see -- the arms converged and the
            // ship read as an arrowhead with a notch in it.
            HullShape.SlottedDisc => Circle(Math.Clamp(u, BowStation, SternStation))
                                    * (u < BowStation ? 0.92f + 0.08f * (u / BowStation) : 1f),

            HullShape.Slab => u < 0.1f
                ? 0.55f + 0.45f * (u / 0.1f)
                : u > 0.93f
                    ? 1f - (u - 0.93f) / 0.07f * 0.25f
                    : 1f,

            // Wide bow, pinched waist around a third back, then a moderate after-body.
            HullShape.Hammerhead => u < 0.16f
                ? MathF.Pow(u / 0.16f, sharpness * 0.7f)
                : u < 0.4f
                    ? 1f - (u - 0.16f) / 0.24f * 0.42f
                    : 0.58f + (u - 0.4f) / 0.6f * 0.3f,

            // A true circular outline: the half-width traces a semicircle over the length.
            HullShape.Saucer or HullShape.Ring => MathF.Sqrt(MathF.Max(0f, 1f - Sq(2f * u - 1f))),

            // Broad forward where the prongs spread, narrowing into the joined after-body.
            HullShape.Fork => u < 0.55f
                ? 0.75f + 0.25f * MathF.Sin(u / 0.55f * MathF.PI)
                : 1f - (u - 0.55f) / 0.45f * 0.35f,

            _ => 1f,
        };
    }

    private static float Sq(float v) => v * v;

    /// <summary>
    /// Maximum half-width in voxels for this shape. Most planforms take it straight from the beam,
    /// but a disc has to derive it from the ship's *length* -- keyed to the beam, a saucer would
    /// come out as a long thin ellipse, which is the one thing a saucer must not be.
    /// </summary>
    public static int EffectiveHalfWidth(HullShape shape, int maxHalfWidth, int lengthVoxels) => shape switch
    {
        // Half the length, exactly: a disc's diameter *is* its length, which is what makes the plan
        // circular. This used to take the larger of that and the beam, which only guards the
        // too-narrow side -- a beam wider than the length stretched the disc sideways into an oval,
        // measured at 171 voxels across against 138 along. It also contradicted what the app already
        // tells the user, that on a saucer or a ring the length sets the width too.
        HullShape.Saucer or HullShape.Ring or HullShape.SlottedDisc =>
            Math.Max(4, (int)MathF.Round(lengthVoxels * 0.5f)),

        // Same reasoning as a disc, for the same reason: a cube's edge *is* its length. Deriving
        // the width from the beam instead would need the beam and depth sliders set to two precise
        // values that depend on the hull class, and every one of the three would have to be moved
        // together to resize it -- which is not a cube with a size, it is a box that happens to be
        // square at one setting.
        HullShape.Cube => Math.Max(4, (int)MathF.Round(lengthVoxels * 0.5f)),

        // Same again: a ball's diameter is its length, and asking for it through the beam would
        // need two sliders set to values that depend on the hull class to describe one number.
        HullShape.Sphere => Math.Max(4, (int)MathF.Round(lengthVoxels * 0.5f)),

        HullShape.Fork => Math.Max(maxHalfWidth, (int)MathF.Round(lengthVoxels * 0.2f)),
        _ => maxHalfWidth,
    };

    /// <summary>Whether this planform is a disc, and so wants concentric-and-radial structure
    /// rather than the fore-and-aft decks an elongated hull takes. Terraces running bow to stern
    /// are meaningless on something round.</summary>
    public static bool IsDisc(HullShape shape) =>
        shape is HullShape.Saucer or HullShape.Ring or HullShape.SlottedDisc;

    /// <summary>Where a slotted disc's prongs give way to the disc proper, and where its transom
    /// squares off. Named because three separate profiles have to agree on them.</summary>
    private const float BowStation = 0.24f;
    private const float SternStation = 0.86f;
    private const float SlotEnd = 0.34f;

    private static float Circle(float u) => MathF.Sqrt(MathF.Max(0f, 1f - Sq(2f * u - 1f)));

    /// <summary>
    /// Whether this planform is defined by being exact, so the envelope's random walk, its long
    /// waves and its per-slice jitter must not touch it.
    ///
    /// The same argument as the circle: variation that reads as design on an elongated hull reads as
    /// a defect on a shape whose whole identity is its regularity. A cube with a wandering edge is
    /// not a rough cube, it is not a cube. Only the *silhouette* is frozen -- the surface passes
    /// still panel and encrust it, which is what keeps it from looking like a solid of revolution.
    /// </summary>
    public static bool IsRigid(HullShape shape) => shape is HullShape.Cube or HullShape.Sphere;

    /// <summary>
    /// Whether the profile is taken exactly, with none of the random walk, the long waves or the
    /// per-slice jitter the seed lays over an ordinary hull.
    ///
    /// The same argument <see cref="IsRigid"/> makes, for a different reason. A cube must be exact
    /// because a cube with a wandering edge is not a cube; a drawn hull must be exact because the
    /// user has just said, in the only way the application offers, precisely what the outline is. A
    /// curve that came back visibly different from the one on the screen would make the editor
    /// useless whatever it did for the ship.
    ///
    /// Distinct from rigidity, and deliberately not implying it: a rigid shape also loses its dorsal
    /// rise and its shallower keel, which are section rather than outline. A drawn hull keeps both,
    /// so the depth and keel sliders go on meaning what they mean everywhere else.
    /// </summary>
    public static bool IsExact(HullShape shape) => shape is HullShape.Custom;

    /// <summary>Whether the hull's cross-section is a circle rather than the chamfered trapezoid
    /// every elongated hull takes. Only a ball wants this: the chamfer is a machined edge, and a
    /// sphere has none.</summary>
    public static bool IsRound(HullShape shape) => shape is HullShape.Sphere;

    /// <summary>Maximum half-height in voxels. Discs are flattened: their width now comes from the
    /// length, so keeping the full height would make a sphere rather than a saucer.</summary>
    public static int EffectiveHalfHeight(HullShape shape, int maxHalfHeight, int lengthVoxels) => shape switch
    {
        HullShape.Saucer or HullShape.Ring or HullShape.SlottedDisc =>
            Math.Max(2, (int)MathF.Round(maxHalfHeight * 0.8f)),

        // The third edge, from the same source as the other two.
        HullShape.Cube or HullShape.Sphere => Math.Max(2, (int)MathF.Round(lengthVoxels * 0.5f)),

        _ => maxHalfHeight,
    };

    /// <summary>
    /// Fraction of the outer half-width that is hollow at <paramref name="u"/>. 0 is a solid
    /// slice. This is what lets a planform have a hole in it at all -- an outline alone can only
    /// ever describe a solid lens.
    /// </summary>
    public static float InnerFractionAt(HullShape shape, float u)
    {
        u = Math.Clamp(u, 0f, 1f);

        return shape switch
        {
            // A true concentric annulus, not a scaled copy of the outline.
            //
            // Taking the hole as a fixed fraction of the outer half-width is the obvious thing and
            // is wrong: on a circle the band it leaves is widest at the sides and pinches at the
            // fore and aft extremes, measuring 14 voxels at one angle against 34 at another -- a
            // ring 2.4 times thicker in one place than another does not read as a ring.
            //
            // For an outer radius of 1 and an inner radius k, the slice at t = 2u - 1 has outer
            // half-width sqrt(1 - t^2) and inner sqrt(k^2 - t^2), the second being zero outside the
            // hole. Their ratio is the fraction wanted here, and it closes the ends by itself.
            HullShape.Ring => RingInnerFraction(u, 0.62f),

            // Hollow at the bow and closing by mid-length, which is what makes two prongs that
            // merge rather than two separate hulls.
            HullShape.Fork => u < 0.5f ? (0.5f - u) / 0.5f * 0.72f : 0f,

            HullShape.SlottedDisc => SlotFraction(u),

            _ => 0f,
        };
    }

    /// <summary>
    /// The slot between the mandibles, as a fraction of the outer half-width at <paramref name="u"/>.
    ///
    /// Constant in *absolute* terms over most of its length and then closed with a quarter circle.
    /// That is what makes the two arms parallel-sided with a rounded bottom between them, and it is
    /// the whole difference between jaws and a notch.
    ///
    /// The first version ramped the fraction linearly, from 0.76 at the bow to nothing at the slot's
    /// end. A fraction that closes while the outline does not is a V: each arm came out as a cone
    /// tapering to a point, when the ship this planform exists for carries two blunt parallel jaws
    /// around a channel that runs a third of the way into the hull.
    /// </summary>
    private static float SlotFraction(float u)
    {
        if (u >= SlotEnd) return 0f;

        // Both as fractions of the hull's maximum half-width. The gap comes out about twice the
        // width of one arm, which is the proportion the reference reads at.
        const float slotHalf = 0.34f;
        const float parallelTo = 0.20f;

        var inner = u <= parallelTo
            ? slotHalf
            : slotHalf * MathF.Sqrt(MathF.Max(0f, 1f - Sq((u - parallelTo) / (SlotEnd - parallelTo))));

        // Taper is not read by this planform's outline, so any value does; passing the middle of
        // the range says so more clearly than passing zero.
        var outer = WidthAt(HullShape.SlottedDisc, u, 0.5f);

        return outer <= 1e-4f ? 0f : Math.Clamp(inner / outer, 0f, 1f);
    }

    /// <summary>
    /// The hollow's half-width at <paramref name="u"/>, in voxels, for whichever way this planform
    /// describes its hole.
    ///
    /// The named shapes give a fraction of the outline, which is right for them: a ring's band and a
    /// fork's prongs are proportions of the hull they are cut from, and they stay proportions when
    /// the ship is resized. A drawn hull gives an absolute width instead, because a fraction that
    /// stays constant while the outline closes is a V, and someone who drew two parallel lines meant
    /// two parallel lines.
    /// </summary>
    public static float InnerHalfWidthAt(
        HullShape shape, float u, float outerHalfWidth, float maxHalfWidth, HullProfile? custom) =>
        shape == HullShape.Custom
            ? (custom?.At(u) ?? 0f) * maxHalfWidth
            : InnerFractionAt(shape, u) * outerHalfWidth;

    /// <summary>
    /// Inner-over-outer half-width for a concentric annulus of relative inner radius
    /// <paramref name="k"/>, at position <paramref name="u"/> along the disc.
    /// </summary>
    private static float RingInnerFraction(float u, float k)
    {
        var t = 2f * u - 1f;
        var outer = 1f - t * t;
        if (outer <= 1e-4f) return 0f;

        var inner = k * k - t * t;
        if (inner <= 0f) return 0f;

        return MathF.Sqrt(inner) / MathF.Sqrt(outer);
    }

    /// <summary>
    /// Relative height at <paramref name="u"/>. Kept separate from width because the two do not
    /// track each other: a wedge fans out sideways while staying flat, whereas a spindle swells in
    /// both axes at once, and using one curve for both would flatten that distinction.
    /// </summary>
    public static float HeightAt(HullShape shape, float u, float taper, HullProfile? custom = null)
    {
        u = Math.Clamp(u, 0f, 1f);

        return shape switch
        {
            HullShape.Custom => custom is not null ? custom.At(u) : HeightAt(HullShape.Dart, u, taper),

            // Stays low and flat even where it is widest -- that flatness is the wedge's signature.
            HullShape.Wedge => 0.55f + 0.45f * MathF.Pow(u, 0.8f),

            // Swells in height with width, giving a rounded body rather than a plank.
            HullShape.Spindle => MathF.Pow(MathF.Sin(u * MathF.PI), 0.5f),

            // A tall slab-sided box.
            HullShape.Cube => 1f,
            HullShape.Sphere => WidthAt(HullShape.Sphere, u, taper),

            HullShape.Slab => WidthAt(HullShape.Slab, u, taper),

            // The bow flare is mostly lateral; the superstructure end carries the height.
            HullShape.Hammerhead => 0.6f + 0.4f * MathF.Pow(u, 0.7f),

            // Thickest at the centre, thinning to a rim -- a lens, not a cylinder.
            HullShape.Saucer => 0.45f + 0.55f * MathF.Sqrt(MathF.Max(0f, 1f - Sq(2f * u - 1f))),

            // Flatter than a saucer and flattest at the prongs: mandibles are plates, and a hull
            // that keeps its full depth out to their tips reads as a pair of tusks.
            HullShape.SlottedDisc => 0.30f + 0.70f * Circle(Math.Clamp(u, BowStation, SternStation)),

            // The ring keeps a near-constant section all the way round its band.
            HullShape.Ring => 0.8f + 0.2f * MathF.Sin(u * MathF.PI),

            HullShape.Fork => 0.7f + 0.3f * MathF.Pow(u, 0.6f),

            _ => WidthAt(shape, u, taper),
        };
    }
}
