namespace ShipDesign.Core.Procedural;

/// <summary>
/// A named starting point: the twenty-odd knobs that together make a recognisable kind of ship.
///
/// The parameters are individually meaningful but the combinations that read as something are not
/// obvious from any one of them. Reaching the Starfleet layout, for instance, means setting the
/// arrangement, both hull shapes, the nacelle mount, the nacelle lighting, the pylon chord, the
/// pod rise and sweep, and turning the wings off -- nine decisions, none of which does much alone.
/// A silhouette is that whole set under one name.
///
/// Applied onto existing parameters rather than replacing them, and deliberately leaving the seed
/// and the four livery colours alone: those are the user's, and a preset that repainted the ship
/// and reshuffled it would be a reset button wearing a different label.
///
/// Each silhouette is a *complete* parameter set rather than a list of edits, and
/// <see cref="ApplyTo"/> copies every field across. A silhouette that only wrote the fields it
/// cared about would leave the previous one's values showing through wherever the two disagreed
/// about what was worth mentioning -- which is how clicking "Chasseur" after "Croiseur Starfleet"
/// produces a fighter with a cruiser's canopy. Copying wholesale also means a parameter added later
/// is carried by every silhouette without any of them being touched.
/// </summary>
public sealed record ShipSilhouette(string Universe, string Name, string Summary, Func<ShipParameters> Template)
{
    /// <summary>What a silhouette must not touch: the seed and the livery belong to the user, not
    /// to the shape.</summary>
    private static readonly HashSet<string> Preserved = new()
    {
        nameof(ShipParameters.Seed),
        nameof(ShipParameters.HullColor),
        nameof(ShipParameters.AccentColor),
        nameof(ShipParameters.EngineGlowColor),
        nameof(ShipParameters.CockpitTintColor),
    };

    public void ApplyTo(ShipParameters target)
    {
        var template = Template();
        foreach (var property in typeof(ShipParameters).GetProperties())
            if (property.CanWrite && !Preserved.Contains(property.Name))
                property.SetValue(target, property.GetValue(template));
    }

    private static ShipSilhouette Of(string universe, string name, string summary, Action<ShipParameters> build) =>
        new(universe, name, summary, () => { var p = new ShipParameters(); build(p); return p; });

    /// <summary>Names of the universes, in the order they should be offered. Free-form strings
    /// rather than an enum on purpose: adding a variant for a new franchise should be one entry in
    /// <see cref="All"/> and nothing else, with the group appearing by itself.</summary>
    public const string StarTrek = "Star Trek";
    public const string StarWars = "Star Wars";
    public const string Archetypes = "Archétypes";

    public static IReadOnlyList<ShipSilhouette> All { get; } = new[]
    {
        Of(StarTrek, "Croiseur Starfleet",
            "Soucoupe portée devant et au-dessus d'une coque d'ingénierie, nacelles warp sur pylônes en lame",
            p =>
            {
                p.HullClass = HullClass.Cruiser;
                p.HullArrangement = HullArrangement.Composite;
                p.HullShape = HullShape.Saucer;
                p.SecondaryHullShape = HullShape.Spindle;
                p.PrimaryHullFraction = 0.45f;
                p.SecondaryHullDrop = 1.6f;
                p.Deflector = true;
                p.Length = 24f;
                p.Beam = 6f;
                p.Depth = 2.6f;
                p.Taper = 0.45f;
                p.Decks = 3;
                p.WingStyle = WingStyle.None;
                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;
                p.Superstructure = true;
                p.SuperstructureSize = 1.1f;
                p.Nacelles = true;
                p.NacelleMount = HullMount.Secondary;
                p.NacelleStyle = NacelleStyle.Warp;
                p.NacelleWidth = 0.9f;
                p.NacelleLength = 1.3f;
                p.NacelleSpacing = 2.2f;
                p.NacelleRise = 1.8f;
                p.NacelleSweep = 0.12f;
                p.PylonChord = 3.5f;
                p.TurretCount = 2;
                p.GreebleDensity = 0.55f;
            }),

        Of(StarTrek, "Cube borg",
            "Un cube, exactement : six faces plates, encroûtées de superstructure, sans proue ni poupe",
            p =>
            {
                // A Borg cube has no bow, no bridge, no wings and no engines you can point at. Every
                // one of those is a switch turned off below, and what is left carrying the whole
                // design is the shape and the surface density.
                p.HullClass = HullClass.Freighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Cube;

                // The only dimension that matters: on a cube the length sets all three edges, the
                // way it already sets a saucer's diameter. Eleven metres is about 73 voxels a side,
                // which is dense enough to carry surface detail without being a solid block of a
                // million cells.
                p.Length = 11f;
                p.Beam = 6f;
                p.Depth = 4f;

                p.Taper = 0f;
                p.KeelFlatness = 0f;
                p.Decks = 4;

                p.WingStyle = WingStyle.None;
                p.EngineCount = 0;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;
                p.Superstructure = false;
                p.DorsalSpine = false;
                p.Nacelles = false;
                p.Deflector = false;

                // What a cube has instead of a silhouette. The encrustation is the whole design:
                // a cube's six faces are all equally in view, and a plain one is a grey box.
                p.Encrustation = 1f;
                p.TurretCount = 10;
                p.GreebleDensity = 1f;
            }),

        Of(StarTrek, "Oiseau de proie klingon",
            "Petite tête au bout d'un long col, corps large en arrière, ailes plongeantes en flèche inversée armées en bout",
            p =>
            {
                p.HullClass = HullClass.Corvette;

                // Composite, for the neck. The head is a separate forward hull rather than a bulge
                // on the front of one body, which is the whole reason the profile reads as a bird
                // and not as a fish. Small, at the minimum fraction: on the reference the command
                // pod is a fifth of the ship and the rest is boom and body.
                p.HullArrangement = HullArrangement.Composite;
                p.HullShape = HullShape.Spindle;
                p.SecondaryHullShape = HullShape.Wedge;
                p.PrimaryHullFraction = 0.2f;

                // Under half the body's breadth, which is what turns the forward hull into a head
                // and the overlap into a boom instead of leaving the ship one continuous tube.
                p.PrimaryHullBreadth = 0.34f;

                // A shallow drop: the head sits just below the body, where a Klingon head sits. The
                // Starfleet value of 1.6 would hang it off a strut like a saucer.
                p.SecondaryHullDrop = 0.45f;
                p.SecondaryHullLength = 0.85f;

                // The after body is wider than the ship's nominal beam, not narrower. This is the
                // reverse of the Starfleet proportion the composite layout was written around.
                p.SecondaryHullBreadth = 1.35f;

                // Enough separation that the two hulls stop touching and the join becomes a boom.
                p.NeckLength = 0.18f;
                p.Deflector = false;

                p.Length = 17f;
                p.Beam = 3.6f;
                p.Depth = 1.7f;
                p.Taper = 0.75f;
                p.KeelFlatness = 0.55f;
                p.Decks = 2;

                // Six settings, and the ship is unrecognisable without any one of them. Mounted on
                // the after body, because wings rooted in a command pod that size tear off and get
                // swept away as debris. Swept forward so the tips reach ahead of their root.
                // Drooped, which is the attack posture. Broad in chord and barely thick, because a
                // bird of prey's wings are plates and not arms -- the thickness used to follow the
                // hull's own depth, so widening the body thickened the wings with it. And barely
                // tapered, so the plate keeps its width out to the gun rather than closing to a
                // point like a delta.
                p.WingStyle = WingStyle.Swept;
                p.WingMount = HullMount.Secondary;
                p.WingPosition = 0.62f;
                p.WingSpan = 10f;
                p.WingSweepDegrees = -24f;
                p.WingDihedralDegrees = -32f;
                p.WingChord = 2.6f;
                p.WingTaper = 0.25f;
                p.WingThickness = 0.22f;

                // Long and thin, which is what the reference carries and what a single size knob
                // could never produce: every setting that made the guns long also made them clubs.
                p.WingtipCannons = true;
                p.CannonSize = 0.9f;
                p.CannonLength = 2.4f;

                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;

                // The pair of domes over the after body, which the reference carries and which the
                // tower parameters already provide.
                p.Superstructure = true;
                p.SuperstructureSize = 0.9f;
                p.TowerPosition = 0.6f;
                p.TowerDomes = true;

                p.DorsalSpine = false;
                p.Nacelles = false;
                p.TurretCount = 2;
                p.GreebleDensity = 0.75f;
            }),

        Of(StarTrek, "Oiseau de proie romulien",
            "Fuselage cylindrique, grandes ailes delta plongeant vers l'arrière, nacelles warp sous les ailes",
            p =>
            {
                p.HullClass = HullClass.Corvette;

                // Deliberately the opposite of the Klingon on the settings that read at a glance:
                // one hull instead of a head on a boom, wings swept back instead of forward, a
                // shallower droop, and pods under them instead of guns on their tips. Two ships
                // called the same thing that shared a silhouette would be one entry with two names.
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Spindle;

                p.Length = 15f;
                p.Beam = 3f;
                p.Depth = 2.2f;
                p.Taper = 0.5f;
                p.KeelFlatness = 0.15f;
                p.Decks = 2;

                p.WingStyle = WingStyle.Delta;
                p.WingSpan = 13f;
                p.WingSweepDegrees = 52f;
                p.WingDihedralDegrees = -18f;
                p.WingtipCannons = false;

                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;
                p.Superstructure = true;
                p.SuperstructureSize = 0.7f;
                p.TowerPosition = 0.3f;
                p.DorsalSpine = false;

                p.Nacelles = true;
                p.NacelleMount = HullMount.Widest;
                p.NacelleStyle = NacelleStyle.Warp;
                p.NacelleWidth = 0.85f;
                p.NacelleLength = 1.2f;
                p.NacelleSpacing = 1.6f;
                p.NacelleRise = -1.2f;
                p.NacelleSweep = 0.18f;
                p.PylonChord = 1.6f;

                p.TurretCount = 2;
                p.GreebleDensity = 0.5f;
            }),

        Of(StarWars, "Destroyer impérial",
            "Coin à quille plate, arête dorsale étagée montant vers une passerelle arrière coiffée de dômes",
            p =>
            {
                p.HullClass = HullClass.Cruiser;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Wedge;
                p.Length = 34f;
                p.Beam = 9f;
                p.Depth = 3.4f;

                // The taper is what makes the planform a dagger rather than a doorstop, and the flat
                // keel is what makes its section a knife. Neither alone reads as Imperial.
                p.Taper = 0.85f;
                p.KeelFlatness = 1f;

                p.Decks = 4;
                p.DorsalSpine = true;
                p.SpineHeight = 1.5f;

                p.WingStyle = WingStyle.None;
                p.EngineCount = 3;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;

                // Right at the stern, where an Imperial bridge sits. This is the setting that did
                // not exist before -- the tower's station used to be seed jitter and nothing else.
                p.Superstructure = true;
                p.SuperstructureSize = 1.3f;
                p.TowerPosition = 0.9f;
                p.TowerDomes = true;

                p.Nacelles = false;
                p.TurretCount = 10;
                p.GreebleDensity = 0.85f;
            }),

        Of(StarWars, "Chasseur X",
            "Fuselage court, quatre ailerons en croix, canons en bout d'aile",
            p =>
            {
                p.HullClass = HullClass.Fighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Spindle;
                p.Length = 8f;
                p.Beam = 2f;
                p.Depth = 1.1f;
                p.Taper = 0.7f;
                p.KeelFlatness = 0.2f;
                p.Decks = 1;

                p.WingStyle = WingStyle.Cross;
                p.WingSpan = 6f;
                p.WingSweepDegrees = 8f;
                p.WingtipCannons = true;
                p.CannonSize = 1f;

                p.EngineCount = 4;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.Bubble;
                p.CockpitSize = 1.4f;
                p.Superstructure = false;
                p.Nacelles = false;
                p.TurretCount = 0;
                p.GreebleDensity = 0.3f;
            }),

        Of(StarWars, "Faucon millénaire",
            "Disque cargo à mandibules avant, cockpit déporté sur un bras à tribord, banc de tuyères en poupe",
            p =>
            {
                p.HullClass = HullClass.Freighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;

                // The mandibles are the planform, not an attachment -- and the planform has to be a
                // *disc*, which a fork is not. Being a disc decides more than the outline: it is
                // what gets the hull concentric decks and radial ribs instead of terraces running
                // bow to stern, and terraces across a round hull is what made the first attempt at
                // this ship read as a lumpy oval rather than a saucer with jaws.
                p.HullShape = HullShape.SlottedDisc;
                p.Length = 13f;
                p.Beam = 11f;
                p.Depth = 2.4f;
                p.Taper = 0.3f;
                p.KeelFlatness = 0.2f;
                p.Decks = 4;

                // Flat across its span with the relief pushed out to a continuous rim, which is the
                // opposite of a saucer's even staircase and the reason the dorsal read as a field of
                // plates with no hierarchy.
                p.DiscTerracing = 0.15f;
                p.DiscRim = 0.9f;

                // A wide flat pad rather than a dome: the quad turret stands on a platform, and at
                // this terracing the hub comes out flat-topped by itself.
                p.DiscHub = 1.5f;

                p.WingStyle = WingStyle.None;

                // One wide slot rather than a row of bells.
                p.EngineCount = 1;
                p.EngineStyle = EngineStyle.Bank;

                // The reason this ship needed anything new: a bridge slung out on one side, which
                // no amount of mirrored geometry can express. Long arm, small cabin.
                p.CockpitStyle = CockpitStyle.SidePod;
                p.CockpitBoom = 1.5f;
                p.CockpitSize = 0.8f;

                // Amidships rather than well forward. The arm rakes forward as it goes out, so a
                // root at the default third put the cabin off the mandible's shoulder, level with
                // the jaws; on the reference the tube leaves the disc at about its widest point and
                // the cabin ends up alongside the slot, not ahead of it.
                p.CockpitPosition = 0.47f;

                p.Superstructure = false;
                p.DorsalSpine = false;
                p.Nacelles = false;
                p.Deflector = false;

                // The two quad turrets, above and below the disc.
                p.TurretCount = 2;

                // Low, and not to save voxels. The rim, the radial ribs and the hub are the ship's
                // organisation, and greebles at the density a freighter would otherwise take bury
                // all three under an even field of clutter.
                p.GreebleDensity = 0.3f;
            }),

        Of(StarWars, "Chasseur TIE",
            "Bille de cockpit entre deux panneaux hexagonaux dressés de chant",
            p =>
            {
                p.HullClass = HullClass.Fighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;

                // An actual ball. A spindle at equal length, beam and depth is the same outline and
                // not the same shape: its profile is not symmetric fore and aft, and the section's
                // dorsal rise makes a teardrop out of it.
                p.HullShape = HullShape.Sphere;
                p.Length = 6f;
                p.Beam = 6f;
                p.Depth = 6f;
                p.Taper = 0.5f;
                p.KeelFlatness = 0f;
                p.Decks = 1;

                // Panels rather than wings: plates standing on edge, held clear of the ball on short
                // struts. Taper cuts their corners into the hexagon.
                p.WingStyle = WingStyle.Panel;
                p.WingSpan = 3f;
                p.WingChord = 1.5f;

                // Three times taller than deep, which is the proportion that reads as a TIE and the
                // one a chord-derived height could not express at any setting.
                p.WingHeight = 3f;
                p.WingTaper = 0.6f;
                p.WingThickness = 1.1f;
                p.WingSweepDegrees = 0f;
                p.WingtipCannons = false;

                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.Bubble;
                p.CockpitSize = 1.5f;

                p.Superstructure = false;
                p.DorsalSpine = false;
                p.Nacelles = false;
                p.Deflector = false;
                p.TurretCount = 0;
                p.GreebleDensity = 0.35f;
            }),

        Of(StarWars, "Intercepteur TIE",
            "Même bille, panneaux en dague inclinés vers l'avant et pointes découpées",
            p =>
            {
                p.HullClass = HullClass.Fighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Sphere;
                p.Length = 6f;
                p.Beam = 6f;
                p.Depth = 6f;
                p.Taper = 0.5f;
                p.KeelFlatness = 0f;
                p.Decks = 1;

                // The same two settings that shape the fighter's panel, wound the other way: cut
                // hard enough that the plate closes to points, and canted so the top leans back.
                // Nothing else separates the two ships, which is exactly right -- nothing else
                // separates them on screen either.
                p.WingStyle = WingStyle.Panel;
                p.WingSpan = 3.4f;
                p.WingChord = 1.7f;
                p.WingHeight = 2.6f;
                p.WingTaper = 0.9f;
                p.WingThickness = 1f;
                p.WingSweepDegrees = 22f;
                p.WingtipCannons = false;

                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.Bubble;
                p.CockpitSize = 1.4f;

                p.Superstructure = false;
                p.DorsalSpine = false;
                p.Nacelles = false;
                p.Deflector = false;
                p.TurretCount = 0;
                p.GreebleDensity = 0.3f;
            }),

        Of(Archetypes, "Chasseur",
            "Coque en dard, ailes en flèche, pods de propulsion suspendus sous les ailes",
            p =>
            {
                p.HullClass = HullClass.Fighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Dart;
                p.Length = 9f;
                p.Beam = 2.6f;
                p.Depth = 1.4f;
                p.Taper = 0.65f;
                p.Decks = 1;
                p.WingStyle = WingStyle.Swept;
                p.WingSpan = 7f;
                p.WingSweepDegrees = 38f;
                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.Bubble;
                p.CockpitSize = 1.2f;
                p.Superstructure = false;
                p.Nacelles = true;
                p.NacelleMount = HullMount.Widest;
                p.NacelleStyle = NacelleStyle.Thruster;
                p.NacelleWidth = 0.8f;
                p.NacelleLength = 0.8f;
                p.NacelleSpacing = 0.6f;
                p.NacelleRise = -1.1f;
                p.NacelleSweep = 0f;
                p.PylonChord = 1f;
                p.TurretCount = 0;
                p.GreebleDensity = 0.35f;
            }),

        Of(Archetypes, "Cargo lourd",
            "Coque en bloc, ponts empilés, tuyères en anneau, hérissé de superstructures",
            p =>
            {
                p.HullClass = HullClass.Freighter;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Slab;
                // Held back from the top of both ranges on purpose: a freighter is the boxiest
                // class, so the same numbers that make a lean cruiser make three times the volume
                // here, and a preset button that takes a second to answer feels broken.
                p.Length = 26f;
                p.Beam = 7.5f;

                // Boxy, but a freighter's class ratio already deepens it by 40% and the bridge mast
                // scales off the hull's half-height -- asking for 5.5 m here gave a 26 m ship a mast
                // a hundred voxels tall.
                p.Depth = 3.2f;
                p.Taper = 0.15f;
                p.Decks = 6;
                p.WingStyle = WingStyle.None;
                p.EngineCount = 4;
                p.EngineStyle = EngineStyle.Ring;
                p.CockpitStyle = CockpitStyle.FlatCanopy;
                p.CockpitSize = 0.9f;
                p.Superstructure = true;
                p.SuperstructureSize = 1.8f;
                p.Nacelles = false;
                p.TurretCount = 3;
                p.GreebleDensity = 0.9f;
            }),

        Of(Archetypes, "Catamaran",
            "Deux coques en coin reliées par des entretoises, ailerons verticaux",
            p =>
            {
                p.HullClass = HullClass.Corvette;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 2;
                p.HullSpacing = 1.3f;
                p.HullShape = HullShape.Wedge;
                p.Length = 18f;
                p.Beam = 3.4f;
                p.Depth = 2.0f;
                p.Taper = 0.5f;
                p.Decks = 2;
                p.WingStyle = WingStyle.TwinFin;
                p.WingSpan = 5f;
                p.EngineCount = 2;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.FlatCanopy;
                p.Superstructure = true;
                p.SuperstructureSize = 0.8f;
                p.Nacelles = false;
                p.TurretCount = 4;
                p.GreebleDensity = 0.6f;
            }),

        Of(Archetypes, "Soucoupe",
            "Un seul disque terrassé, sans ailes ni pods : la soucoupe classique",
            p =>
            {
                p.HullClass = HullClass.Cruiser;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Saucer;
                p.Length = 20f;
                p.Beam = 5f;
                p.Taper = 0.4f;
                p.Depth = 1.6f;
                p.Decks = 5;
                p.WingStyle = WingStyle.None;
                p.EngineCount = 3;
                p.EngineStyle = EngineStyle.Standard;
                p.CockpitStyle = CockpitStyle.None;
                p.Superstructure = true;
                p.SuperstructureSize = 1.6f;
                p.Nacelles = false;
                p.TurretCount = 6;
                p.GreebleDensity = 0.7f;
            }),

        Of(Archetypes, "Anneau",
            "Roue : bande annulaire, six rayons, moyeu central et fuseau axial — une station, sans propulsion",
            p =>
            {
                p.HullClass = HullClass.Cruiser;
                p.HullArrangement = HullArrangement.Parallel;
                p.HullCount = 1;
                p.HullShape = HullShape.Ring;
                p.WheelSpokes = 6;
                p.WheelHub = true;
                p.WheelHubSize = 1.1f;
                p.Length = 20f;
                p.Beam = 5f;
                p.Taper = 0.3f;
                p.Depth = 2.2f;
                p.Decks = 3;
                p.WingStyle = WingStyle.None;
                p.EngineCount = 0;   // une station ne va nulle part
                p.EngineStyle = EngineStyle.Ring;
                p.CockpitStyle = CockpitStyle.None;
                p.Superstructure = true;
                p.SuperstructureSize = 1.2f;
                p.Nacelles = true;
                p.NacelleMount = HullMount.Widest;
                p.NacelleStyle = NacelleStyle.Warp;
                p.NacelleWidth = 0.8f;
                p.NacelleLength = 1.1f;
                p.NacelleSpacing = 1.2f;
                p.NacelleRise = 0.4f;
                p.NacelleSweep = 0.2f;
                p.PylonChord = 2f;
                p.TurretCount = 4;
                p.GreebleDensity = 0.6f;
            }),
    };

    /// <summary>
    /// The silhouettes grouped by universe, each group in the order its first member appears in
    /// <see cref="All"/>. Built from <see cref="All"/> rather than declared separately so the two
    /// cannot drift: a silhouette added to the list is in a group by construction, and one whose
    /// universe is misspelled shows up as its own group instead of vanishing.
    /// </summary>
    public static IReadOnlyList<SilhouetteGroup> Groups { get; } = All
        .GroupBy(s => s.Universe)
        .Select(g => new SilhouetteGroup(g.Key, g.ToArray()))
        .ToArray();
}

/// <summary>One franchise's worth of silhouettes, for a sidebar that offers them a family at a
/// time rather than as one undifferentiated column.</summary>
public sealed record SilhouetteGroup(string Universe, IReadOnlyList<ShipSilhouette> Silhouettes);
