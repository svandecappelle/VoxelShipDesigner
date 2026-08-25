namespace ShipDesign.Core.Procedural;

/// <summary>All the knobs the procedural ship builder reads. Mutable, plain data — the UI
/// layer owns one instance and rebuilds the ship whenever a field changes.</summary>
public sealed class ShipParameters
{
    /// <summary>
    /// An independent copy. Generation runs on a worker thread while the UI keeps mutating the live
    /// instance, so the worker must be handed a snapshot -- reading fields that another thread is
    /// writing gives a ship built from half of one setting and half of the next.
    ///
    /// Copied by reflection rather than field by field for the same reason the silhouettes are: a
    /// parameter added later is carried without anyone remembering to add it here, and a snapshot
    /// that silently missed a field would be a very hard bug to see.
    ///
    /// The corollary, and the one rule a new parameter has to keep: anything that is not a value
    /// type must be immutable. Reflection copies a reference, so a mutable object here would be
    /// shared with the snapshot rather than copied into it, and the worker would read it while the
    /// UI wrote it -- the exact race this method exists to prevent, reintroduced silently.
    /// </summary>
    public ShipParameters Clone()
    {
        var copy = new ShipParameters();
        foreach (var property in typeof(ShipParameters).GetProperties())
            if (property.CanWrite)
                property.SetValue(copy, property.GetValue(this));
        return copy;
    }

    public HullClass HullClass { get; set; } = HullClass.Fighter;

    /// <summary>Whether the hulls sit side by side or stack fore-and-aft with a neck between them.
    /// <see cref="HullCount"/> and <see cref="HullSpacing"/> only apply to the parallel
    /// arrangement.</summary>
    public HullArrangement HullArrangement { get; set; } = HullArrangement.Parallel;

    /// <summary>Share of the ship's length the forward hull takes on a composite ship. Around 0.45
    /// is the Starfleet proportion; lower makes a small saucer on a long engineering hull.</summary>
    public float PrimaryHullFraction { get; set; } = 0.45f;

    /// <summary>How far the aft hull hangs below the forward one, as a multiple of the forward
    /// hull's half-height. Larger values mean a longer, more visible neck.</summary>
    public float SecondaryHullDrop { get; set; } = 1.6f;

    /// <summary>
    /// How much of the length available to it the secondary hull actually uses, 0.25 to 1.
    ///
    /// <see cref="Length"/> is the whole ship's length and every hull was sized from it, so the
    /// length slider stretched the outrigger or the engineering hull along with the main one and
    /// there was no way to have a short sponson beside a long hull, or an engineering hull that stops
    /// short of the stern. At 1 the secondary fills its span as it always did.
    /// </summary>
    public float SecondaryHullLength { get; set; } = 1f;

    /// <summary>
    /// Cross-section of the aft hull on a composite ship, as a multiple of the beam and depth the
    /// rest of the ship is sized from. The counterpart of <see cref="PrimaryHullBreadth"/>.
    ///
    /// The default is 0.82 and not 1 because that number was hard-coded here before it was a
    /// setting: it is the Starfleet proportion, a broad saucer ahead of a slimmer engineering hull.
    /// Above 1 it becomes the other arrangement entirely -- a small head in front of a body wider
    /// than the ship's nominal beam.
    /// </summary>
    public float SecondaryHullBreadth { get; set; } = 0.82f;

    /// <summary>
    /// Extra separation between the two hulls of a composite ship, as a fraction of the ship's
    /// length. At 0 they overlap as they always did and the join is a short dorsal blade; wound up,
    /// the aft hull moves back until the two no longer touch and the join becomes a boom.
    ///
    /// A long forward boom is not a Starfleet neck stretched -- it is a different structure, and
    /// without it a small head can only ever sit immediately against the body.
    /// </summary>
    public float NeckLength { get; set; }

    /// <summary>
    /// Cross-section of the forward hull on a composite ship, as a multiple of the beam and depth
    /// the rest of the ship is sized from.
    ///
    /// The aft hull already had one of these, fixed at 0.82, which encodes the Starfleet
    /// proportion: a broad saucer ahead of a slimmer engineering hull. Nothing could express the
    /// reverse. A Klingon bird of prey is a small command pod on a thin boom in front of a wide
    /// body, and at the same breadth as its body the pod is not a head, it is just where the hull
    /// happens to stop.
    /// </summary>
    public float PrimaryHullBreadth { get; set; } = 1f;

    /// <summary>Number of parallel hulls: 1 is a conventional single hull, 2 a catamaran (two
    /// full-size hulls either side of the centreline), 3 a trimaran (a full-size centre hull with
    /// a smaller outrigger each side). Multi-hull ships are joined by lateral spars.</summary>
    public int HullCount { get; set; } = 1;

    /// <summary>Multiplier on the lateral gap between hulls. Only meaningful when
    /// <see cref="HullCount"/> is above 1.</summary>
    public float HullSpacing { get; set; } = 1f;

    /// <summary>Planform of the main hull.</summary>
    public HullShape HullShape { get; set; } = HullShape.Dart;

    /// <summary>
    /// The hull's outline when <see cref="HullShape"/> is <see cref="HullShape.Custom"/>: half-width
    /// from bow to stern, as a fraction of the beam. Null until something draws one, which the
    /// generator reads as a dart.
    ///
    /// One pair of curves for the ship rather than one per hull. A composite ship's two hulls can
    /// already differ by breadth, length and fraction, and an outrigger by its scale; what a second
    /// pair of drawn curves would buy is a trimaran whose floats are a different *design* from its
    /// centre hull, which is a rarer ship than the amount of panel it would take to draw it. A
    /// secondary hull set to the drawn shape therefore takes the same outline at its own size.
    /// </summary>
    public HullProfile? CustomWidthProfile { get; set; }

    /// <summary>The same for the hull's depth: half-height from bow to stern, as a fraction of the
    /// moulded depth. The two are separate curves for the reason a wedge and a spindle are
    /// different ships -- one fans out sideways while staying flat, the other swells in both axes
    /// at once, and a single curve driving both cannot say which.</summary>
    public HullProfile? CustomHeightProfile { get; set; }

    /// <summary>
    /// The hollow down the middle of a drawn hull: the inner half-width from bow to stern, on the
    /// same scale as <see cref="CustomWidthProfile"/>. Null, and the hull is solid.
    ///
    /// The third curve, and the one that makes the drawn shape able to say anything the named ones
    /// can. An outline alone only ever describes a solid lens: no slot between two mandibles, no
    /// ring, no split bow. Every planform that has a hole in it has it because
    /// <see cref="HullShapeProfile.InnerFractionAt"/> puts it there, and until this existed a drawn
    /// hull had no way to ask.
    ///
    /// Absolute rather than a fraction of the outer width, which is what the named shapes use. A
    /// constant fraction on an outline that is closing draws a V -- that is exactly the bug the
    /// Falcon's jaws had -- and a curve someone drew as two parallel lines has to come out as two
    /// parallel lines.
    /// </summary>
    public HullProfile? CustomInnerProfile { get; set; }

    /// <summary>Planform of the outboard hulls. Separate from <see cref="HullShape"/> so a
    /// trimaran can pair, say, a wedge centre hull with spindle outriggers. Ignored when
    /// <see cref="HullCount"/> is 1.</summary>
    public HullShape SecondaryHullShape { get; set; } = HullShape.Spindle;

    /// <summary>
    /// Radial arms joining an annular hull's band to its centre, turning a bare torus into a wheel.
    /// Ignored by every other planform.
    /// </summary>
    public int WheelSpokes { get; set; } = 4;

    /// <summary>A body at the hub of a wheel: the docking core a rotating ring turns around.</summary>
    public bool WheelHub { get; set; } = true;

    /// <summary>Hub size, as a multiple of its default. The default is a fraction of the ring's own
    /// inner radius, so it stays proportionate whatever the ring's size.</summary>
    public float WheelHubSize { get; set; } = 1f;

    public float Length { get; set; } = 14f;
    public float Beam { get; set; } = 3.2f;

    /// <summary>
    /// Moulded depth: how tall the hull is, independent of how wide it is.
    ///
    /// Height used to be derived from the beam alone, so the width slider moved both and a hull
    /// could not be made wide and flat, or narrow and tall, at any setting. The class's
    /// <see cref="HullClassPreset.HeightRatio"/> still modulates this, so a freighter stays boxier
    /// than a cruiser at the same depth.
    /// </summary>
    public float Depth { get; set; } = 1.9f;
    public float Taper { get; set; } = 0.5f;
    public int Decks { get; set; } = 2;

    /// <summary>
    /// How much of the hull's depth is moved above its mid-line, and how much of the lower chamfer
    /// is removed. At 0 the section is the symmetric flat-decked trapezoid; at 1 the underside is a
    /// single flat plane and all the taper is on top, which is the knife cross-section an Imperial
    /// wedge has and the single biggest thing separating that look from a smooth hull.
    /// </summary>
    public float KeelFlatness { get; set; }

    /// <summary>A terraced ridge running down the centreline and rising toward the stern.</summary>
    public bool DorsalSpine { get; set; }

    /// <summary>Height of that ridge, as a multiple of its default.</summary>
    public float SpineHeight { get; set; } = 1f;

    public WingStyle WingStyle { get; set; } = WingStyle.Swept;
    public float WingSpan { get; set; } = 6f;
    public float WingSweepDegrees { get; set; } = 30f;

    /// <summary>
    /// Fore-and-aft depth of the wing at its root, as a multiple of the planform's own default.
    ///
    /// This is the difference between a wing and a delta. The chord was fixed per planform at about
    /// a quarter of the ship's length, which makes a broad triangle that merges into the hull -- the
    /// right answer for a fighter and the wrong one for anything carrying long slender blades, where
    /// the wing has to read as a separate structure bolted to the side of the ship.
    /// </summary>
    public float WingChord { get; set; } = 1f;

    /// <summary>
    /// How much of the root chord is lost by the tip: 0 keeps the wing the same depth all the way
    /// out, 1 closes it to a point. The planform default was fixed at 0.62.
    /// </summary>
    public float WingTaper { get; set; } = 0.62f;

    /// <summary>
    /// Thickness of the wing, as a multiple of the planform's own default.
    ///
    /// The default is derived from the mounting hull's half-height, which is reasonable for a wing
    /// growing out of a fighter's fuselage and wrong for a broad body: the thicker the hull, the
    /// chunkier the wings, until they read as arms rather than as surfaces. A blade needs its
    /// thickness set independently of what it is bolted to.
    /// </summary>
    public float WingThickness { get; set; } = 1f;

    /// <summary>
    /// Height of a <see cref="WingStyle.Panel"/> plate, as a multiple of its chord. Ignored by every
    /// other planform, which has no height to speak of.
    ///
    /// It was derived from the chord and fixed at one, on the reasoning that a panel is roughly
    /// square in its own plane and a second knob would only ever be set to match the first. A TIE's
    /// panels are about three times taller than they are deep, so that reasoning produced a ship
    /// with the right parts in the right places and entirely the wrong proportions.
    /// </summary>
    public float WingHeight { get; set; } = 1f;

    /// <summary>
    /// Where the wings meet the hull, 0 at the bow and 1 at the stern.
    ///
    /// This was a per-seed jitter around mid-hull and nothing else, so wings could never be put
    /// deliberately aft -- and a ship whose wings spring from the back of a compact body reads
    /// completely differently from one whose wings grow out of its waist. The seed's jitter is kept
    /// as an offset around whatever is asked for here, so a given seed still varies.
    /// </summary>
    public float WingPosition { get; set; } = 0.56f;

    /// <summary>
    /// Which hull the wings spring from on a composite ship.
    ///
    /// They always sprang from the forward one, which is the right answer while the forward hull is
    /// the big one -- a saucer with wings. Turn the ship around, put a small command head in front
    /// of a broad after body, and the wings end up rooted in the head: too small to hold them, so
    /// the pair detaches and the fragment sweep deletes it. That is exactly what happened the first
    /// time this ship was given a long neck, and it looked like the wings had simply not been built.
    /// </summary>
    public HullMount WingMount { get; set; } = HullMount.Primary;

    /// <summary>
    /// Angle the wings rise or fall as they go outboard: positive lifts the tips, negative droops
    /// them.
    ///
    /// Wings were grown flat at the hull's mid-height, which made every winged ship in the catalogue
    /// share one profile from ahead. Droop is not decoration -- it is the whole reason a Klingon bird
    /// of prey reads as a bird with its wings down rather than as a swept-wing fighter, and the
    /// sweep slider cannot express it because sweep moves the tip aft, not below.
    /// </summary>
    public float WingDihedralDegrees { get; set; }

    /// <summary>Gun barrels on the wingtips. On a cross planform that means four of them, which is
    /// most of what makes a snubfighter read as armed rather than as a shuttle.</summary>
    public bool WingtipCannons { get; set; }

    /// <summary>
    /// Bore of the barrel: how fat the gun is, and nothing else.
    ///
    /// This used to scale the length with it, on the argument that the two are not independent on a
    /// real gun and that a long thin barrel beside a short fat one reads as an error. That argument
    /// is wrong for the thing it most got in the way of: a bird of prey's disruptors are long and
    /// thin, and every setting that made them long also made them clubs. Length is now its own
    /// knob, and a proportion that reads as a mistake is the user's to avoid rather than the
    /// generator's to forbid.
    /// </summary>
    public float CannonSize { get; set; } = 1f;

    /// <summary>Reach of the barrel ahead of its mount, independent of the bore.</summary>
    public float CannonLength { get; set; } = 1f;

    public int EngineCount { get; set; } = 2;
    public EngineStyle EngineStyle { get; set; } = EngineStyle.Standard;

    public CockpitStyle CockpitStyle { get; set; } = CockpitStyle.Bubble;
    public float CockpitSize { get; set; } = 1f;

    /// <summary>
    /// Reach of a <see cref="CockpitStyle.SidePod"/> boom, independent of the pod on the end of it.
    ///
    /// The same split the cannons needed and for the same reason: one knob that grew the arm and the
    /// cockpit together could give a short stub with a small cabin or a long arm with an enormous
    /// one, and never the long thin tube with a small angular cabin that the ship it exists for
    /// actually carries.
    /// </summary>
    public float CockpitBoom { get; set; } = 1f;

    /// <summary>
    /// Where a <see cref="CockpitStyle.SidePod"/> boom leaves the hull, 0 at the bow and 1 at the
    /// stern. Ignored by the other styles.
    ///
    /// Only the side pod, and that is the distinction rather than an omission. A canopy is cut into
    /// the nose because that is where a canopy goes -- there is nothing to decide. A pod on an arm
    /// is a structure bolted to a flank, and where along the flank is the whole difference between a
    /// bridge set well forward and one carried amidships, which on a round hull is most of what says
    /// which ship it is.
    ///
    /// The default is the station it was fixed at before this was a setting, so no existing design
    /// moves.
    /// </summary>
    public float CockpitPosition { get; set; } = 0.36f;

    /// <summary>
    /// How thickly the whole exposed surface is built over with plates, conduits, recessed panels
    /// and lit ports. 0 leaves it alone.
    ///
    /// Distinct from <see cref="Greebles"/>, which only ever worked on the upper deck: every
    /// existing detail pass finds its surface by asking what the topmost filled voxel in a column
    /// is, so a hull's flanks, its underside and its bow were flat by construction. That is
    /// invisible on a ship read mostly from above and impossible to miss on a cube, whose five other
    /// faces are just as much in view as its roof.
    /// </summary>
    public float Encrustation { get; set; }

    /// <summary>
    /// How much of a disc hull's concentric staircase is applied. Ignored by every other planform.
    ///
    /// A disc rising in even steps from rim to crown is a Starfleet saucer, and it was the only
    /// profile available. A freighter's disc is the opposite: flat across most of its span, with the
    /// relief pushed out to a rim and in to a hub. At 0 the terracing goes and what is left is that
    /// flat field.
    /// </summary>
    public float DiscTerracing { get; set; } = 1f;

    /// <summary>
    /// A raised band around a disc's outer edge, as a fraction of the hull's crown height.
    ///
    /// The single most recognisable thing about a disc that is not a saucer: a continuous rim reads
    /// as a hull with an edge, where a disc that simply stops reads as a plate. Zero by default, so
    /// every disc built before this existed is unchanged.
    /// </summary>
    public float DiscRim { get; set; }

    /// <summary>
    /// Size of the raised platform at a disc's centre, as a multiple of its default.
    ///
    /// Its shape follows <see cref="DiscTerracing"/> rather than having a knob of its own, because
    /// it is the same question asked at the middle of the hull: a saucer's bridge is a stepped dome
    /// on a hull that is itself a staircase, and a freighter's is a flat platform on a hull that is
    /// otherwise flat. One of those two answers being unreachable was the last thing keeping the
    /// dorsal from reading as organised.
    /// </summary>
    public float DiscHub { get; set; } = 1f;

    public bool Greebles { get; set; } = true;
    public float GreebleDensity { get; set; } = 0.5f;
    public int TurretCount { get; set; } = 4;
    public int Seed { get; set; } = 2291;

    public bool Superstructure { get; set; } = true;
    public float SuperstructureSize { get; set; } = 1f;

    /// <summary>
    /// Where the command tower sits along its hull, 0 at the bow and 1 at the stern. Previously this
    /// was only ever a per-seed jitter around mid-hull, so the aft-mounted bridge that defines an
    /// Imperial silhouette was unreachable at any setting.
    /// </summary>
    public float TowerPosition { get; set; } = 0.42f;

    /// <summary>The pair of geodesic sensor globes flanking the top of the tower.</summary>
    public bool TowerDomes { get; set; }

    public bool Nacelles { get; set; } = true;

    /// <summary>Which hull the pylons spring from.</summary>
    public HullMount NacelleMount { get; set; } = HullMount.Widest;

    /// <summary>Whether the pods read as thrusters or as warp nacelles.</summary>
    public NacelleStyle NacelleStyle { get; set; } = NacelleStyle.Thruster;

    /// <summary>Fore-and-aft depth of the pylon, as a multiple of its default thickness. Low values
    /// give a thin strut, high values the broad swept blade Starfleet pylons are.</summary>
    public float PylonChord { get; set; } = 1f;

    /// <summary>A large emissive dish set into the bow of the aft hull. Only meaningful on a
    /// composite ship, which is the only arrangement that has an aft hull with a bow.</summary>
    public bool Deflector { get; set; } = true;

    /// <summary>Pod cross-section scale. Split from <see cref="NacelleLength"/> so a pod can be
    /// stubby-and-fat or long-and-slim, which is a big part of what distinguishes an engine pod
    /// from a drop tank -- a single "size" knob could only scale both together.</summary>
    public float NacelleWidth { get; set; } = 1f;

    /// <summary>Pod length along the hull axis.</summary>
    public float NacelleLength { get; set; } = 1f;

    /// <summary>How far outboard the pods hang, as a multiplier on the clearance between the hull
    /// flank and the pod's inner edge. Low values tuck the pods against the hull; high values put
    /// them on long pylons well clear of it.</summary>
    public float NacelleSpacing { get; set; } = 1f;

    /// <summary>Vertical offset of the pods relative to the hull's mid-line, as a multiple of the
    /// pod radius. Negative slings them underneath; positive lifts them above the hull on raised
    /// pylons, the arrangement Star Trek's ships use.</summary>
    public float NacelleRise { get; set; } = -1f;

    /// <summary>How far aft of its pylon root each pod sits, as a fraction of the ship's length.
    /// Together with <see cref="NacelleRise"/> this gives the swept-back, raised pylon that reads
    /// as a warp nacelle rather than a slung-under engine pod.</summary>
    public float NacelleSweep { get; set; } = 0f;

    /// <summary>
    /// Voxels placed, cleared or repainted by hand over the grown ship. Null until something is
    /// drawn, which is the same thing as an empty layer and cheaper to carry.
    ///
    /// The only parameter that is not a description of a ship but a correction to one, and the only
    /// one whose coordinates mean something absolute: every other setting is a proportion, so it
    /// survives the length slider moving. These do not. That is the cost of being able to say
    /// anything at all, and it is why the layer is applied last and kept separate rather than being
    /// folded into the grid the generator produces.
    /// </summary>
    public ShipEditLayer? Edits { get; set; }

    /// <summary>
    /// Geometry voxelised out of an imported mesh, laid into the ship before the surface passes run.
    ///
    /// The same carrier as <see cref="Edits"/> and a different moment, which is the entire
    /// distinction. A hand edit is the last word and goes on at the very end, untouched by anything;
    /// an imported part is meant to be *part of the ship*, so it goes in early enough to be panelled
    /// and lit with the rest. Neither ordering is right for both: a sculpted mast that the detail
    /// pass had chewed over would not be what was drawn, and an imported dish left bare would sit on
    /// the hull like a sticker.
    /// </summary>
    public ShipEditLayer? Imported { get; set; }

    /// <summary>
    /// A whole ship voxelised out of a mesh, standing in place of the generator rather than being
    /// added to it. Null, and the ship is grown as it always was.
    ///
    /// The other import lays a part into a generated hull; this one says there is no generated hull.
    /// Nothing is grown, no structure is seated, no surface pass runs -- the mesh *is* the ship, and
    /// every parameter that describes a shape stops meaning anything, which is the honest cost of
    /// bringing your own. The livery still applies, because colour is decided when the grid is
    /// meshed and not while it is built.
    ///
    /// The anchors go with the rest: they are derived from the layout and the envelopes, and an
    /// imported hull has neither. The interface stops drawing them rather than pointing them at
    /// nothing.
    /// </summary>
    public ShipEditLayer? ImportedHull { get; set; }

    /// <summary>Whether the ship comes from a file rather than from the parameters.</summary>
    public bool IsImportedHull => ImportedHull is { IsEmpty: false };

    public ShipColor HullColor { get; set; } = ShipColor.HullDefault;
    public ShipColor AccentColor { get; set; } = ShipColor.AccentDefault;
    public ShipColor EngineGlowColor { get; set; } = ShipColor.EngineGlowDefault;
    public ShipColor CockpitTintColor { get; set; } = ShipColor.CockpitTintDefault;
}
