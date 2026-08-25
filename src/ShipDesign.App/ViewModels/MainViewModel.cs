using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using ShipDesign.App.Converters;
using ShipDesign.App.Rendering;
using ShipDesign.App.Sculpting;
using ShipDesign.Core.Procedural;
using ShipDesign.Core.Serialization;

namespace ShipDesign.App.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly ShipParameters _parameters = new();
    private readonly Random _random = new();

    /// <summary>
    /// The last named planform the shape picker was on, so switching to the drawn shape can hand
    /// over the curves of the hull that was on screen a moment earlier.
    ///
    /// Not a parameter, and deliberately not saved: it is not part of the design, it is only what
    /// the reset button means by "the shape it came from". Reopening the application on a drawn
    /// hull leaves it at the dart, which is what the picker would have offered from cold anyway.
    /// </summary>
    private HullShape _shapeBeforeCustom = HullShape.Dart;

    /// <summary>Long enough to swallow a slider drag, short enough that letting go feels immediate.</summary>
    private readonly DispatcherTimer _rebuildDebounce = new() { Interval = TimeSpan.FromMilliseconds(140) };

    /// <summary>
    /// Ceiling on the bounding volume a ship may occupy. Raised from a million once generation moved
    /// off the UI thread, since a slow build no longer freezes the window -- but set from
    /// measurement, not from the fact that it can now be waited out.
    ///
    /// Measured on the full path, glTF included: 3.5M of box comes out around 1.6M voxels and 670k
    /// triangles in a little over four seconds and 550 MB. The next step up, 5.7M, takes seven and a
    /// half seconds and 866k triangles, which WPF's fixed-function viewport cannot orbit smoothly --
    /// so the binding constraint is what the preview can *show*, not what the machine can build.
    /// </summary>
    private const long MaxBoundingVoxels = 3_500_000;

    private SharpGLTF.Schema2.ModelRoot? _currentModel;

    /// <summary>
    /// The ship as grown, before any hand edits, kept between rebuilds.
    ///
    /// A brush stroke changes what is laid over the hull and never the hull, so regrowing it would
    /// be several hundred milliseconds spent reproducing the identical grid -- measured at 81 ms on
    /// a fighter and 792 on a star destroyer. Cleared by anything that is not a stroke, which is
    /// what <see cref="_regrowNeeded"/> tracks.
    ///
    /// It is also what the pointer is cast against: the sculpted grid is what is on screen, so it
    /// is the one the ray has to agree with.
    /// </summary>
    private VoxelGrid? _grownHull;
    private ShipAnchors? _grownAnchors;
    private VoxelGrid? _sculptedHull;
    private bool _regrowNeeded = true;

    private bool _buildInFlight;
    private bool _buildPending;
    private bool _isGenerating;
    private Model3D? _shipModel;
    private ShipAnchors? _anchors;
    private string _statusText = "";
    private string _seedText;
    private string _designation = "";
    private string _massClass = "";
    private int _triangleCount;

    /// <summary>The live parameter set, for views that build their own geometry from it rather
    /// than reusing the main viewport's model -- the studio view needs the voxel grid, which the
    /// meshed model no longer carries.</summary>
    public ShipParameters Parameters => _parameters;

    public IReadOnlyList<HullClass> HullClasses { get; } = Enum.GetValues<HullClass>();
    public IReadOnlyList<HullShape> HullShapes { get; } = Enum.GetValues<HullShape>();

    /// <summary>The planforms a random ship may be dealt: every one that describes a shape.
    /// <see cref="HullShape.Custom"/> describes none -- it is whatever someone drew -- so dealing
    /// it would hand back a hull built from the fallback with an editor full of curves nobody
    /// chose, which is not a random ship, it is a broken one.</summary>
    private static readonly HullShape[] NamedHullShapes =
        Enum.GetValues<HullShape>().Where(shape => shape != HullShape.Custom).ToArray();
    public IReadOnlyList<WingStyle> WingStyles { get; } = Enum.GetValues<WingStyle>();
    public IReadOnlyList<EngineStyle> EngineStyles { get; } = Enum.GetValues<EngineStyle>();
    public IReadOnlyList<CockpitStyle> CockpitStyles { get; } = Enum.GetValues<CockpitStyle>();
    /// <summary>The silhouettes as the sidebar offers them: one collapsible fold per universe.
    /// Built once, since neither the catalogue nor the grouping changes at runtime.</summary>
    public IReadOnlyList<SilhouetteGroupViewModel> SilhouetteGroups { get; } =
        ShipSilhouette.Groups.Select(g => new SilhouetteGroupViewModel(g)).ToArray();
    public IReadOnlyList<HullArrangement> HullArrangements { get; } = Enum.GetValues<HullArrangement>();
    public IReadOnlyList<HullMount> HullMounts { get; } = Enum.GetValues<HullMount>();
    public IReadOnlyList<NacelleStyle> NacelleStyles { get; } = Enum.GetValues<NacelleStyle>();

    /// <summary>Swatches taken from the reference voxel-ship art style: a cool greyscale ramp for
    /// hull and plating, deep blue for markings, warm amber/gold for lit ports, and cyan for
    /// exhaust. Ordered light-to-dark then warm-to-cool so the row reads as a coherent palette.</summary>
    /// <summary>
    /// The swatches offered under each of the four colours, each list drawn for the question above
    /// it. One shared list served all four before, so three quarters of every row was noise: a
    /// near-black is a canopy tint and never plating, a vivid cyan is an exhaust and never a hull,
    /// and the list had no green and no red in it at all.
    /// </summary>
    public IReadOnlyList<Color> HullSwatches { get; } = ShipPalette.Hull.Select(ToWpf).ToArray();
    public IReadOnlyList<Color> AccentSwatches { get; } = ShipPalette.Accent.Select(ToWpf).ToArray();
    public IReadOnlyList<Color> EngineGlowSwatches { get; } = ShipPalette.EngineGlow.Select(ToWpf).ToArray();
    public IReadOnlyList<Color> CockpitTintSwatches { get; } = ShipPalette.CockpitTint.Select(ToWpf).ToArray();

    /// <summary>Complete schemes, applied in one click. The counterpart of a silhouette, which
    /// deliberately leaves the four colours alone.</summary>
    public IReadOnlyList<ShipLivery> Liveries { get; } = ShipLivery.All;

    public HullClass HullClass { get => _parameters.HullClass; set { _parameters.HullClass = value; OnPropertyChanged(); Rebuild(); } }
    public HullShape HullShape
    {
        get => _parameters.HullShape;
        set
        {
            // Remembered before the shape changes, and only while it is a named one: this is what a
            // drawn hull starts from, and what the reset button goes back to.
            if (_parameters.HullShape != HullShape.Custom)
                _shapeBeforeCustom = _parameters.HullShape;

            _parameters.HullShape = value;

            // Picking the drawn shape with nothing drawn yet hands over the outline that was on
            // screen a moment ago. A blank editor would be a worse start than any of the eleven
            // planforms -- the first move on a drawn hull should be bending a curve rather than
            // building one out of a flat line -- and this is the only place the seeding can happen
            // while the shape it came from is still known.
            if (value == HullShape.Custom)
                SeedCustomProfiles(_shapeBeforeCustom);

            OnPropertyChanged();
            // The wheel controls only apply to an annular hull, so their visibility follows this.
            OnPropertyChanged(nameof(IsWheel));
            OnPropertyChanged(nameof(IsDiscHull));
            OnPropertyChanged(nameof(IsCustomHull));
            Rebuild();
        }
    }

    /// <summary>Whether the hull's outline is drawn rather than chosen, and so has curves to show.</summary>
    public bool IsCustomHull => _parameters.HullShape == HullShape.Custom;

    /// <summary>
    /// The two drawn curves. Assigned whole rather than mutated -- <see cref="HullProfile"/> is
    /// immutable, so moving a control point produces a new one -- which is what keeps the worker
    /// thread's snapshot from sharing the curve the pointer is still dragging.
    /// </summary>
    public HullProfile? CustomWidthProfile
    {
        get => _parameters.CustomWidthProfile;
        set { _parameters.CustomWidthProfile = value; OnPropertyChanged(); Rebuild(); }
    }

    public HullProfile? CustomHeightProfile
    {
        get => _parameters.CustomHeightProfile;
        set { _parameters.CustomHeightProfile = value; OnPropertyChanged(); Rebuild(); }
    }

    public HullProfile? CustomInnerProfile
    {
        get => _parameters.CustomInnerProfile;
        set { _parameters.CustomInnerProfile = value; OnPropertyChanged(); Rebuild(); }
    }

    /// <summary>Name of the planform the curves would be taken back to, so the button that does it
    /// can say which one it means. "Réinitialiser" alone, on a hull that no longer looks like
    /// anything in the picker, is a button whose effect cannot be guessed before pressing it.</summary>
    public string CustomProfileSourceName => EnumLabelConverter.Label(_shapeBeforeCustom);

    /// <summary>Fills the drawn curves from a named planform, leaving anything already drawn alone.
    /// Called on the way into the drawn shape; the reset command overwrites instead.</summary>
    private void SeedCustomProfiles(HullShape source, bool overwrite = false)
    {
        if (overwrite || _parameters.CustomWidthProfile is null)
            _parameters.CustomWidthProfile = HullProfile.WidthOf(source, _parameters.Taper);

        if (overwrite || _parameters.CustomHeightProfile is null)
            _parameters.CustomHeightProfile = HullProfile.HeightOf(source, _parameters.Taper);

        // Seeded even when it comes out flat, so the editor always has a curve to bend. A null third
        // profile and a drawn line of zeroes mean the same solid hull, and only one of them can be
        // dragged.
        if (overwrite || _parameters.CustomInnerProfile is null)
            _parameters.CustomInnerProfile = HullProfile.InnerOf(source, _parameters.Taper);

        OnPropertyChanged(nameof(CustomWidthProfile));
        OnPropertyChanged(nameof(CustomHeightProfile));
        OnPropertyChanged(nameof(CustomInnerProfile));
        OnPropertyChanged(nameof(CustomProfileSourceName));
    }

    private void ResetCustomProfiles()
    {
        SeedCustomProfiles(_shapeBeforeCustom, overwrite: true);
        StatusText = $"Profils repris sur la forme « {CustomProfileSourceName} ».";
        Rebuild();
    }

    /// <summary>Whether the main hull is annular, and so has a hole for spokes and a hub.</summary>
    public bool IsWheel => _parameters.HullShape == HullShape.Ring;

    public int WheelSpokes { get => _parameters.WheelSpokes; set { _parameters.WheelSpokes = value; OnPropertyChanged(); Rebuild(); } }
    public bool WheelHub { get => _parameters.WheelHub; set { _parameters.WheelHub = value; OnPropertyChanged(); Rebuild(); } }
    public float WheelHubSize { get => _parameters.WheelHubSize; set { _parameters.WheelHubSize = value; OnPropertyChanged(); Rebuild(); } }
    public HullShape SecondaryHullShape { get => _parameters.SecondaryHullShape; set { _parameters.SecondaryHullShape = value; OnPropertyChanged(); Rebuild(); } }

    public HullArrangement HullArrangement
    {
        get => _parameters.HullArrangement;
        set
        {
            _parameters.HullArrangement = value;
            OnPropertyChanged();
            // Half the hull panel applies to one arrangement and half to the other, so every
            // visibility flag has to be re-evaluated when it changes.
            OnPropertyChanged(nameof(HasSecondaryHulls));
            OnPropertyChanged(nameof(IsComposite));
            OnPropertyChanged(nameof(IsParallel));
            Rebuild();
        }
    }

    public bool IsComposite => _parameters.HullArrangement == HullArrangement.Composite;
    public bool IsParallel => _parameters.HullArrangement == HullArrangement.Parallel;

    public int HullCount
    {
        get => _parameters.HullCount;
        set
        {
            _parameters.HullCount = value;
            OnPropertyChanged();
            // The outrigger shape picker only applies to a trimaran, so its visibility follows
            // this property and has to be re-evaluated whenever the hull count changes.
            OnPropertyChanged(nameof(HasSecondaryHulls));
            Rebuild();
        }
    }

    /// <summary>Whether the ship has a second hull whose shape can differ from the main one. A
    /// catamaran is two copies of the primary hull, so only a trimaran qualifies -- but a composite
    /// ship always has one, since its engineering hull is a distinct volume.</summary>
    public bool HasSecondaryHulls => IsComposite || _parameters.HullCount >= 3;

    public float PrimaryHullFraction { get => _parameters.PrimaryHullFraction; set { _parameters.PrimaryHullFraction = value; OnPropertyChanged(); Rebuild(); } }
    public float PrimaryHullBreadth { get => _parameters.PrimaryHullBreadth; set { _parameters.PrimaryHullBreadth = value; OnPropertyChanged(); Rebuild(); } }
    public float SecondaryHullBreadth { get => _parameters.SecondaryHullBreadth; set { _parameters.SecondaryHullBreadth = value; OnPropertyChanged(); Rebuild(); } }
    public float NeckLength { get => _parameters.NeckLength; set { _parameters.NeckLength = value; OnPropertyChanged(); Rebuild(); } }
    public float SecondaryHullDrop { get => _parameters.SecondaryHullDrop; set { _parameters.SecondaryHullDrop = value; OnPropertyChanged(); Rebuild(); } }
    public float SecondaryHullLength { get => _parameters.SecondaryHullLength; set { _parameters.SecondaryHullLength = value; OnPropertyChanged(); Rebuild(); } }
    public float HullSpacing { get => _parameters.HullSpacing; set { _parameters.HullSpacing = value; OnPropertyChanged(); Rebuild(); } }
    public float Length { get => _parameters.Length; set { _parameters.Length = value; OnPropertyChanged(); Rebuild(); } }
    public float Beam { get => _parameters.Beam; set { _parameters.Beam = value; OnPropertyChanged(); Rebuild(); } }
    public float Depth { get => _parameters.Depth; set { _parameters.Depth = value; OnPropertyChanged(); Rebuild(); } }
    public float Taper { get => _parameters.Taper; set { _parameters.Taper = value; OnPropertyChanged(); Rebuild(); } }
    public float KeelFlatness { get => _parameters.KeelFlatness; set { _parameters.KeelFlatness = value; OnPropertyChanged(); Rebuild(); } }
    public int Decks { get => _parameters.Decks; set { _parameters.Decks = value; OnPropertyChanged(); Rebuild(); } }
    public bool DorsalSpine { get => _parameters.DorsalSpine; set { _parameters.DorsalSpine = value; OnPropertyChanged(); Rebuild(); } }
    public float SpineHeight { get => _parameters.SpineHeight; set { _parameters.SpineHeight = value; OnPropertyChanged(); Rebuild(); } }

    public WingStyle WingStyle
    {
        get => _parameters.WingStyle;
        set
        {
            _parameters.WingStyle = value;
            OnPropertyChanged();

            // The panel height slider only applies to one planform, so its visibility follows this.
            OnPropertyChanged(nameof(IsPanelWing));
            Rebuild();
        }
    }
    public float WingSpan { get => _parameters.WingSpan; set { _parameters.WingSpan = value; OnPropertyChanged(); Rebuild(); } }
    public float WingSweepDegrees { get => _parameters.WingSweepDegrees; set { _parameters.WingSweepDegrees = value; OnPropertyChanged(); Rebuild(); } }
    public float WingDihedralDegrees { get => _parameters.WingDihedralDegrees; set { _parameters.WingDihedralDegrees = value; OnPropertyChanged(); Rebuild(); } }
    public float WingChord { get => _parameters.WingChord; set { _parameters.WingChord = value; OnPropertyChanged(); Rebuild(); } }
    public float WingTaper { get => _parameters.WingTaper; set { _parameters.WingTaper = value; OnPropertyChanged(); Rebuild(); } }
    public float WingThickness { get => _parameters.WingThickness; set { _parameters.WingThickness = value; OnPropertyChanged(); Rebuild(); } }
    public float WingHeight { get => _parameters.WingHeight; set { _parameters.WingHeight = value; OnPropertyChanged(); Rebuild(); } }

    /// <summary>Panel height only means anything on a panel, so its slider only appears on one.</summary>
    public bool IsPanelWing => _parameters.WingStyle == WingStyle.Panel;
    public float WingPosition { get => _parameters.WingPosition; set { _parameters.WingPosition = value; OnPropertyChanged(); Rebuild(); } }
    public HullMount WingMount { get => _parameters.WingMount; set { _parameters.WingMount = value; OnPropertyChanged(); Rebuild(); } }
    public bool WingtipCannons { get => _parameters.WingtipCannons; set { _parameters.WingtipCannons = value; OnPropertyChanged(); Rebuild(); } }
    public float CannonSize { get => _parameters.CannonSize; set { _parameters.CannonSize = value; OnPropertyChanged(); Rebuild(); } }
    public float CannonLength { get => _parameters.CannonLength; set { _parameters.CannonLength = value; OnPropertyChanged(); Rebuild(); } }

    public int EngineCount { get => _parameters.EngineCount; set { _parameters.EngineCount = value; OnPropertyChanged(); Rebuild(); } }
    public EngineStyle EngineStyle { get => _parameters.EngineStyle; set { _parameters.EngineStyle = value; OnPropertyChanged(); Rebuild(); } }

    public CockpitStyle CockpitStyle
    {
        get => _parameters.CockpitStyle;
        set
        {
            _parameters.CockpitStyle = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSidePod));
            Rebuild();
        }
    }
    public float CockpitSize { get => _parameters.CockpitSize; set { _parameters.CockpitSize = value; OnPropertyChanged(); Rebuild(); } }
    public float CockpitBoom { get => _parameters.CockpitBoom; set { _parameters.CockpitBoom = value; OnPropertyChanged(); Rebuild(); } }
    public float CockpitPosition { get => _parameters.CockpitPosition; set { _parameters.CockpitPosition = value; OnPropertyChanged(); Rebuild(); } }
    public float DiscTerracing { get => _parameters.DiscTerracing; set { _parameters.DiscTerracing = value; OnPropertyChanged(); Rebuild(); } }
    public float DiscRim { get => _parameters.DiscRim; set { _parameters.DiscRim = value; OnPropertyChanged(); Rebuild(); } }
    public float DiscHub { get => _parameters.DiscHub; set { _parameters.DiscHub = value; OnPropertyChanged(); Rebuild(); } }

    /// <summary>The disc controls only apply to a disc planform, and the boom only to a side pod;
    /// both sets of sliders follow.</summary>
    public bool IsDiscHull => HullShapeProfile.IsDisc(_parameters.HullShape);
    public bool IsSidePod => _parameters.CockpitStyle == CockpitStyle.SidePod;

    public bool Greebles { get => _parameters.Greebles; set { _parameters.Greebles = value; OnPropertyChanged(); Rebuild(); } }
    public float GreebleDensity { get => _parameters.GreebleDensity; set { _parameters.GreebleDensity = value; OnPropertyChanged(); Rebuild(); } }
    public float Encrustation { get => _parameters.Encrustation; set { _parameters.Encrustation = value; OnPropertyChanged(); Rebuild(); } }
    public int TurretCount { get => _parameters.TurretCount; set { _parameters.TurretCount = value; OnPropertyChanged(); Rebuild(); } }

    public bool Superstructure { get => _parameters.Superstructure; set { _parameters.Superstructure = value; OnPropertyChanged(); Rebuild(); } }
    public float SuperstructureSize { get => _parameters.SuperstructureSize; set { _parameters.SuperstructureSize = value; OnPropertyChanged(); Rebuild(); } }
    public float TowerPosition { get => _parameters.TowerPosition; set { _parameters.TowerPosition = value; OnPropertyChanged(); Rebuild(); } }
    public bool TowerDomes { get => _parameters.TowerDomes; set { _parameters.TowerDomes = value; OnPropertyChanged(); Rebuild(); } }

    public bool Nacelles { get => _parameters.Nacelles; set { _parameters.Nacelles = value; OnPropertyChanged(); Rebuild(); } }
    public HullMount NacelleMount { get => _parameters.NacelleMount; set { _parameters.NacelleMount = value; OnPropertyChanged(); Rebuild(); } }
    public NacelleStyle NacelleStyle { get => _parameters.NacelleStyle; set { _parameters.NacelleStyle = value; OnPropertyChanged(); Rebuild(); } }
    public float PylonChord { get => _parameters.PylonChord; set { _parameters.PylonChord = value; OnPropertyChanged(); Rebuild(); } }
    public bool Deflector { get => _parameters.Deflector; set { _parameters.Deflector = value; OnPropertyChanged(); Rebuild(); } }
    public float NacelleWidth { get => _parameters.NacelleWidth; set { _parameters.NacelleWidth = value; OnPropertyChanged(); Rebuild(); } }
    public float NacelleLength { get => _parameters.NacelleLength; set { _parameters.NacelleLength = value; OnPropertyChanged(); Rebuild(); } }
    public float NacelleSpacing { get => _parameters.NacelleSpacing; set { _parameters.NacelleSpacing = value; OnPropertyChanged(); Rebuild(); } }
    public float NacelleRise { get => _parameters.NacelleRise; set { _parameters.NacelleRise = value; OnPropertyChanged(); Rebuild(); } }
    public float NacelleSweep { get => _parameters.NacelleSweep; set { _parameters.NacelleSweep = value; OnPropertyChanged(); Rebuild(); } }

    // ---- Sculpting ---------------------------------------------------------------------------

    /// <summary>
    /// The ship the pointer is cast against: what is actually on screen, hand edits included.
    ///
    /// It has to be the sculpted grid and not the grown one. Cast against the hull, a voxel someone
    /// placed a moment ago would be invisible to the ray and the next click would go straight
    /// through it -- and a voxel they erased would still be solid to the pointer while plainly gone
    /// from the view.
    /// </summary>
    public VoxelGrid? SculptTarget => _sculptedHull;

    private bool _sculpting;
    private SculptTool _sculptTool = SculptTool.Place;
    private VoxelMaterial _sculptMaterial = VoxelMaterial.Hull;
    private int _sculptRadius = 1;

    /// <summary>Whether the brush is live. While it is, the viewport gives its left button to the
    /// brush and orbits on the right instead -- and the auto-orbit stops, because sculpting a
    /// target that is turning under the pointer is not something anyone would choose.</summary>
    public bool Sculpting
    {
        get => _sculpting;
        set
        {
            if (_sculpting == value) return;

            _sculpting = value;
            OnPropertyChanged();
            StatusText = value
                ? "Sculpture : clic pour agir, clic droit pour orbiter. Ctrl+Z annule."
                : "Sculpture terminée.";
        }
    }

    public IReadOnlyList<SculptTool> SculptTools { get; } = Enum.GetValues<SculptTool>();

    /// <summary>The materials a brush can lay down. Every role the mesher knows, because each is a
    /// different thing on the ship -- a port light is not dark plating in another colour, it emits.</summary>
    public IReadOnlyList<VoxelMaterial> SculptMaterials { get; } = Enum.GetValues<VoxelMaterial>();

    public SculptTool SculptTool
    {
        get => _sculptTool;
        set { _sculptTool = value; OnPropertyChanged(); }
    }

    public VoxelMaterial SculptMaterial
    {
        get => _sculptMaterial;
        set { _sculptMaterial = value; OnPropertyChanged(); }
    }

    private bool _sculptBox;

    /// <summary>
    /// Whether a drag lays a rectangle instead of a freehand trail.
    ///
    /// A modifier on the three tools rather than a fourth tool, which is what makes it worth having:
    /// a rectangle to place is a panel, a rectangle to erase is a slot, and a rectangle to paint is
    /// a marking. Three more things from one switch, where a "box" tool would have given one.
    ///
    /// The gesture runs in the plane of the face that was first clicked, so it stays on the surface
    /// being worked even where the drag leaves the ship entirely -- a rectangle that had to keep
    /// hitting the hull could not reach its own far corner.
    /// </summary>
    public bool SculptBox
    {
        get => _sculptBox;
        set { _sculptBox = value; OnPropertyChanged(); }
    }

    /// <summary>Brush radius in voxels: 1 is a single voxel, larger is a cube of them. With the
    /// rectangle gesture it is the depth instead: how far the plate stands off the face, or how deep
    /// the slot is cut into it.</summary>
    public int SculptRadius
    {
        get => _sculptRadius;
        set { _sculptRadius = Math.Clamp(value, 1, 5); OnPropertyChanged(); }
    }

    /// <summary>
    /// Whether a stroke is echoed across the centreline. Lives on the layer rather than here, so
    /// that turning it off is itself part of the design and survives being saved.
    /// </summary>
    public bool SculptMirror
    {
        get => (_parameters.Edits ?? ShipEditLayer.Empty).Mirror;
        set
        {
            if (value == SculptMirror) return;

            // Not an undo step. It changes how the *next* stroke lands, and the strokes already
            // recorded are unchanged -- an entry on the stack that appeared to do nothing would be
            // worse than none.
            _parameters.Edits = (_parameters.Edits ?? ShipEditLayer.Empty).WithMirror(value);
            OnPropertyChanged();
            RebuildSculpt();
        }
    }

    /// <summary>How many voxels the sculpt is made of, for the HUD.</summary>
    public int SculptCount => _parameters.Edits?.Count ?? 0;

    /// <summary>
    /// Undo, for the sculpt only.
    ///
    /// Deliberately not general. Every parameter is a control the user can put back where it was by
    /// looking at it, so a stack over all of them would mostly duplicate what the panel already
    /// shows; a stroke is the opposite -- once a voxel is gone there is nothing on screen that says
    /// where it used to be.
    ///
    /// What it does have to cover, and does, is the layer being dropped wholesale: a silhouette, a
    /// random ship and an opened file all replace the parameters outright, and losing an afternoon's
    /// sculpting to a misplaced click is exactly the case an undo exists for.
    /// </summary>
    /// <summary>
    /// Both layers together, because both are geometry put there by hand and one history over the
    /// two is what a person means by "undo".
    ///
    /// Splitting them would give two stacks and no way to say which one Ctrl+Z should reach into --
    /// and the answer would have to be "whichever was touched last", which is a history, so it would
    /// end up back here anyway.
    /// </summary>
    private readonly record struct Sculpt(ShipEditLayer? Edits, ShipEditLayer? Imported, ShipEditLayer? Hull);

    private readonly Stack<Sculpt> _undo = new();
    private readonly Stack<Sculpt> _redo = new();

    private Sculpt Current => new(_parameters.Edits, _parameters.Imported, _parameters.ImportedHull);

    /// <summary>Depth of the stack. Bounded because a layer is a whole dictionary: fifty strokes on
    /// a large sculpt is memory worth keeping, five thousand is not.</summary>
    private const int MaxUndo = 50;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Records the layer as it stands, so the next change to it can be taken back.</summary>
    private void RecordForUndo()
    {
        // A Stack cannot drop its oldest entry, so it is rebuilt when it fills. Fifty deep and only
        // on overflow, which makes this rare enough not to matter and simpler than carrying a deque
        // for one operation.
        if (_undo.Count >= MaxUndo)
        {
            var kept = _undo.ToArray().Take(MaxUndo - 1).Reverse().ToArray();
            _undo.Clear();
            foreach (var layer in kept) _undo.Push(layer);
        }

        _undo.Push(Current);
        _redo.Clear();
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    /// <summary>
    /// Lays a whole brush stroke down as one edit and one undo step.
    ///
    /// A stroke and not a voxel, on both counts. The layer is immutable, so per-voxel application
    /// would copy the map once per voxel; and an undo that gave back one voxel of a drag would take
    /// as many presses to reverse as the drag took milliseconds.
    /// </summary>
    public void ApplyStroke(IReadOnlyCollection<ShipEdit> stroke)
    {
        if (stroke.Count == 0) return;

        RecordForUndo();

        // Rebased first, always. The stroke was aimed at the ship as it stands now, so it has to be
        // recorded against the anchors as they stand now -- and everything already in the layer has
        // to be brought forward to the same instant, or the old edits would be shifted a second time
        // while the new ones were not shifted at all.
        var layer = _parameters.Edits ?? ShipEditLayer.Empty;
        if (_grownAnchors is { } anchors) layer = layer.Rebased(anchors);

        _parameters.Edits = layer.With(stroke);
        OnPropertyChanged(nameof(SculptCount));
        RebuildSculpt();
    }

    /// <summary>
    /// Voxels the hull has grown over since they were drawn, which the brush marks in red while it
    /// is live and this can throw away.
    ///
    /// Counted after each build rather than on demand, because the HUD shows the number and a
    /// property the view reads has to already know the answer.
    /// </summary>
    public int BuriedCount => _buried.Count;

    private IReadOnlyList<(int X, int Y, int Z)> _buried = Array.Empty<(int, int, int)>();

    /// <summary>The buried voxels, in ship coordinates, for the overlay to mark.</summary>
    public IReadOnlyList<(int X, int Y, int Z)> Buried => _buried;

    private void CleanSculpt()
    {
        if (_buried.Count == 0 || _parameters.Edits is not { } layer) return;

        RecordForUndo();

        // Undone by position rather than by rebasing first: Buried already reports where the voxels
        // are now, and Without keys on the stored coordinate. Rebasing makes the two the same thing.
        if (_grownAnchors is { } anchors) layer = layer.Rebased(anchors);

        var count = _buried.Count;
        _parameters.Edits = layer.Without(_buried);
        StatusText = $"{count} retouche(s) enfouie(s) retirée(s). Ctrl+Z les rend.";
        OnPropertyChanged(nameof(SculptCount));
        RebuildSculpt();
    }

    private void Undo()
    {
        if (!CanUndo) return;

        _redo.Push(Current);
        Restore(_undo.Pop());
        AfterUndoRedo();
    }

    private void Redo()
    {
        if (!CanRedo) return;

        _undo.Push(Current);
        Restore(_redo.Pop());
        AfterUndoRedo();
    }

    private void Restore(Sculpt sculpt)
    {
        _parameters.Edits = sculpt.Edits;
        _parameters.Imported = sculpt.Imported;
        _parameters.ImportedHull = sculpt.Hull;
    }

    private void AfterUndoRedo()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(SculptCount));
        OnPropertyChanged(nameof(SculptMirror));
        OnPropertyChanged(nameof(HasImport));
        OnPropertyChanged(nameof(ImportedCount));
        OnPropertyChanged(nameof(IsImportedHull));
        OnPropertyChanged(nameof(IsProceduralHull));
        OnPropertyChanged(nameof(ImportedHullVoxels));
        StatusText = SculptCount == 0 && !HasImport
            ? "Sculpture vide."
            : $"Sculpture : {SculptCount} voxels, import {ImportedCount} voxels.";

        // A full rebuild, not a sculpt one. Undo can restore a layer that belonged to a different
        // ship -- the step recorded just before a silhouette replaced everything -- and the cached
        // hull is then the wrong one to lay it over.
        Rebuild();
    }

    /// <summary>
    /// Records the sculpt before something replaces the whole ship, so one press of Ctrl+Z brings
    /// it back.
    ///
    /// A silhouette, a random ship and an opened design all replace the parameters outright, which
    /// is right -- the coordinates in a sculpt mean nothing on a different hull, and carrying them
    /// over would strew voxels through empty space. What is not right is losing an afternoon of it
    /// to a misplaced click with nothing on screen that says it happened, which is the case an undo
    /// exists for.
    ///
    /// Nothing is recorded when there is nothing to lose, so the stack does not fill with entries
    /// that would appear to do nothing when they came up.
    /// </summary>
    private void ForgetSculpt(string what)
    {
        if ((_parameters.Edits is null || _parameters.Edits.IsEmpty) && !HasImport && !IsImportedHull) return;

        RecordForUndo();
        _parameters.Edits = null;

        // The import goes with it, and for the same reason: its coordinates were chosen against a
        // hull that is about to be replaced.
        _parameters.Imported = null;
        _importedSource = null;
        _importedName = "";

        // And an imported hull most of all: "build me this ship" and "the ship is this file" cannot
        // both be true, so choosing a silhouette is also how you get the generator back.
        _parameters.ImportedHull = null;
        _importedHullSource = null;
        _importedHullName = "";

        OnPropertyChanged(nameof(HasImport));
        OnPropertyChanged(nameof(HasImportSource));
        OnPropertyChanged(nameof(ImportedCount));
        OnPropertyChanged(nameof(SculptCount));
        AfterHullSourceChanged();

        StatusText = $"{what} — la sculpture précédente a été retirée, Ctrl+Z la rend.";
    }

    /// <summary>Throws the sculpt away, in one undoable step.</summary>
    private void ClearSculpt()
    {
        if (SculptCount == 0) return;

        RecordForUndo();
        _parameters.Edits = (_parameters.Edits ?? ShipEditLayer.Empty).WithMirror(SculptMirror).Without(
            _parameters.Edits!.Edits.Keys.ToList());
        OnPropertyChanged(nameof(SculptCount));
        StatusText = "Sculpture effacée. Ctrl+Z la rend.";
        RebuildSculpt();
    }

    // ---- A ship out of a file ----------------------------------------------------------------

    private IReadOnlyList<MeshVoxeliser.Triangle>? _importedHullSource;
    private string _importedHullName = "";
    /// <summary>Voxels along the longest side, to start with. Ninety-six because the default
    /// procedural fighter is ninety-three long, so an import lands at the resolution the rest of the
    /// application already works at -- and because the number rises as a cube: a solid shape at 110
    /// measured 1.37 million voxels, which is a ship nobody can orbit.</summary>
    private int _importedHullDetail = 96;
    private MeshOrientation _importedHullOrientation = MeshOrientation.Identity;

    /// <summary>Where an import stops being comfortable to orbit. Measured against the same ceiling
    /// the procedural budget was set from: past about a million voxels the viewport stops being able
    /// to turn the ship smoothly.</summary>
    private const int HeavyImport = 900_000;

    /// <summary>Whether the ship on screen came out of a file rather than out of the parameters.
    /// The anchored pins follow this: they describe where a family of settings attaches, and an
    /// imported hull has no settings to attach.</summary>
    public bool IsImportedHull => _parameters.IsImportedHull;

    public string ImportedHullName => _importedHullName;

    public int ImportedHullVoxels => _parameters.ImportedHull?.Count ?? 0;

    /// <summary>Whether the size and orientation controls can still act. The voxels outlive the
    /// source, but they cannot be rasterised again without it.</summary>
    public bool HasImportedHullSource => _importedHullSource is { Count: > 0 };

    /// <summary>
    /// Voxels along the ship's longest side.
    ///
    /// The one number that decides everything about an imported ship: too few and a modelled hull
    /// comes back as a lump, too many and the viewport has a million voxels to orbit. Its ceiling is
    /// the voxeliser's, which is a bound on the dense array the fill allocates rather than a matter
    /// of taste.
    /// </summary>
    public int ImportedHullDetail
    {
        get => _importedHullDetail;
        set
        {
            _importedHullDetail = Math.Clamp(value, 24, MeshVoxeliser.MaxSide);
            OnPropertyChanged();
            RevoxeliseHull();
        }
    }

    public string ImportedHullUpLabel => _importedHullOrientation.UpAxis;

    private void TurnImportedHull(object? axis)
    {
        _importedHullOrientation = Turn(_importedHullOrientation, axis);
        OnPropertyChanged(nameof(ImportedHullUpLabel));
        RevoxeliseHull();
    }

    /// <summary>The shared quarter-turn, so both imports mean the same thing by the same button.</summary>
    private static MeshOrientation Turn(MeshOrientation orientation, object? axis) => (axis as string) switch
    {
        "X" => orientation.PitchedUp(),
        "Y" => orientation.Yawed(),
        "Z" => orientation.Rolled(),
        _ => MeshOrientation.Identity,
    };

    private void ImportHull()
    {
        var dialog = new OpenFileDialog { Filter = MeshImport.DialogFilter };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var triangles = MeshImport.Read(dialog.FileName);
            if (triangles.Count == 0)
            {
                StatusText = "Ce fichier ne contient aucun triangle.";
                return;
            }

            _importedHullSource = triangles;
            _importedHullName = System.IO.Path.GetFileName(dialog.FileName);

            OnPropertyChanged(nameof(ImportedHullName));
            OnPropertyChanged(nameof(HasImportedHullSource));

            RevoxeliseHull(triangles.Count);
        }
        catch (Exception ex)
        {
            StatusText = $"Import impossible : {ex.Message}";
        }
    }

    private void RevoxeliseHull(int? triangleCount = null)
    {
        if (_importedHullSource is not { Count: > 0 } source) return;

        var oriented = MeshFile.Oriented(source, _importedHullOrientation);

        var stopwatch = Stopwatch.StartNew();
        var result = MeshVoxeliser.Voxelise(oriented, _importedHullDetail);
        stopwatch.Stop();

        if (result.IsEmpty)
        {
            StatusText = "Le maillage importé est vide.";
            return;
        }

        // Centred on the origin in the two axes the ship is symmetric about, and sitting from zero
        // along its length, so an imported hull occupies the same region a grown one does. The
        // viewport frames whatever it is given, but the grid lines and the studio's floor do not
        // move, and a ship built a hundred voxels off to one side reads as a mistake.
        var cells = new List<ShipEdit>(result.Cells.Count);
        foreach (var (x, y, z) in result.Cells)
            cells.Add(new ShipEdit(x - result.Width / 2, y - result.Height / 2, z, VoxelMaterial.Hull));

        _parameters.ImportedHull = new ShipEditLayer(cells, mirror: false);

        var solidity = result.Solid ? "plein" : "creux (maillage non étanche)";

        // The count rises as the cube of the resolution, and a solid shape at the top of the slider
        // is millions of voxels. Said out loud, because the slider that caused it gives no hint of
        // that curve and the wait that follows is otherwise unexplained.
        var heavy = cells.Count > HeavyImport
            ? $" Définition élevée : {cells.Count / 1000:N0}k voxels, la vue va ralentir."
            : "";

        StatusText = triangleCount is { } count
            ? $"Vaisseau « {_importedHullName} » importé : {count:N0} triangles → {cells.Count:N0} voxels " +
              $"en {stopwatch.ElapsedMilliseconds} ms, {result.Length}×{result.Width}×{result.Height}, {solidity}. " +
              "Les réglages de forme ne s'appliquent plus." + heavy
            : $"« {_importedHullName} » : {cells.Count:N0} voxels, " +
              $"{result.Length}×{result.Width}×{result.Height}.{heavy}";

        AfterHullSourceChanged();
    }

    /// <summary>Puts the generator back in charge.</summary>
    private void ReturnToGenerator()
    {
        if (!IsImportedHull) return;

        _parameters.ImportedHull = null;
        _importedHullSource = null;
        _importedHullName = "";

        StatusText = "Retour au vaisseau paramétrique.";
        AfterHullSourceChanged();
    }

    private void AfterHullSourceChanged()
    {
        OnPropertyChanged(nameof(IsImportedHull));
        OnPropertyChanged(nameof(IsProceduralHull));
        OnPropertyChanged(nameof(ImportedHullVoxels));
        OnPropertyChanged(nameof(HasImportedHullSource));
        OnPropertyChanged(nameof(ImportedHullName));
        Rebuild();
    }

    /// <summary>The other side of <see cref="IsImportedHull"/>, for the panels that only mean
    /// something while the generator is the one building.</summary>
    public bool IsProceduralHull => !_parameters.IsImportedHull;

    // ---- Imported geometry -------------------------------------------------------------------

    /// <summary>
    /// The triangles the current import came from, kept so its size and station can be changed
    /// without going back to the file.
    ///
    /// Not part of the design and not saved: what the design carries is the voxels, which is what
    /// makes a saved ship reopen the same on a machine that has never seen the source file. This is
    /// only what lets the two sliders stay live for as long as the application is open.
    /// </summary>
    private IReadOnlyList<MeshVoxeliser.Triangle>? _importedSource;

    private string _importedName = "";
    private float _importedScale = 0.25f;
    private float _importedStation = 0.5f;
    private MeshOrientation _importedOrientation = MeshOrientation.Identity;

    public string ImportedName => _importedName;

    /// <summary>Whether there is an import to adjust. The sliders below only mean anything while the
    /// source is loaded; the voxels outlive it, but they cannot be re-fitted.</summary>
    public bool HasImportSource => _importedSource is { Count: > 0 };

    public bool HasImport => _parameters.Imported is { IsEmpty: false };

    public int ImportedCount => _parameters.Imported?.Count ?? 0;

    /// <summary>Longest side of the part, as a fraction of the ship's length.</summary>
    public float ImportedScale
    {
        get => _importedScale;
        set { _importedScale = Math.Clamp(value, 0.03f, 1.5f); OnPropertyChanged(); Revoxelise(); }
    }

    /// <summary>Where along the ship it sits, 0 at the bow and 1 at the stern.</summary>
    public float ImportedStation
    {
        get => _importedStation;
        set { _importedStation = Math.Clamp(value, 0f, 1f); OnPropertyChanged(); Revoxelise(); }
    }

    /// <summary>Which way up the part is set down, and what the turn buttons act on.</summary>
    public string ImportedUpLabel => _importedOrientation.UpAxis;

    /// <summary>
    /// Turns the part a quarter turn about one of the ship's axes, or sets it back as authored.
    ///
    /// One button per axis and not a picker of which model axis is up, because nobody knows which
    /// way up their file is -- what they have is a part on screen that is lying wrong. Press the
    /// button that fixes it, look again. Four presses of any one of them returns to where it
    /// started, so nothing is ever stuck.
    /// </summary>
    private void TurnImport(object? axis)
    {
        _importedOrientation = Turn(_importedOrientation, axis);
        OnPropertyChanged(nameof(ImportedUpLabel));
        Revoxelise();
    }

    private void ImportMesh()
    {
        var dialog = new OpenFileDialog { Filter = MeshImport.DialogFilter };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var triangles = MeshImport.Read(dialog.FileName);
            if (triangles.Count == 0)
            {
                StatusText = "Ce fichier ne contient aucun triangle.";
                return;
            }

            _importedSource = triangles;
            _importedName = System.IO.Path.GetFileName(dialog.FileName);

            OnPropertyChanged(nameof(ImportedName));
            OnPropertyChanged(nameof(HasImportSource));

            // Recorded before the layer changes, so one press takes the whole import back.
            RecordForUndo();
            Revoxelise(triangles.Count);
        }
        catch (Exception ex)
        {
            StatusText = $"Import impossible : {ex.Message}";
        }
    }

    /// <summary>
    /// Rasterises the loaded mesh at the current size and drops it on the hull.
    ///
    /// Placed on the deck rather than at some coordinate: the ship is read from the grid that is
    /// already on screen, so the part lands on the surface at the station asked for and the two
    /// sliders are the only controls anyone needs to aim it. Centred across the beam, and the mirror
    /// is off -- a part put on the centreline and mirrored would be built twice in the same place.
    /// </summary>
    private void Revoxelise(int? triangleCount = null)
    {
        if (_importedSource is not { Count: > 0 } source) return;

        var oriented = MeshFile.Oriented(source, _importedOrientation);

        var shipLength = _grownHull is { IsEmpty: false } hull
            ? hull.MaxZ - hull.MinZ + 1
            : (int)MathF.Round(_parameters.Length / VoxelShipGrower.VoxelSize);

        var result = MeshVoxeliser.Voxelise(oriented, (int)MathF.Round(shipLength * _importedScale));
        if (result.IsEmpty)
        {
            StatusText = "Le maillage importé est vide à cette taille.";
            return;
        }

        var (offsetX, offsetY, offsetZ) = Seat(result, shipLength);

        var cells = new List<ShipEdit>(result.Cells.Count);
        foreach (var (x, y, z) in result.Cells)
            cells.Add(new ShipEdit(x + offsetX, y + offsetY, z + offsetZ, VoxelMaterial.Hull));

        _parameters.Imported = new ShipEditLayer(cells, mirror: false);

        var solidity = result.Solid ? "plein" : "creux (maillage non étanche)";
        StatusText = triangleCount is { } count
            ? $"« {_importedName} » importé : {count:N0} triangles → {cells.Count:N0} voxels, " +
              $"{result.Length}×{result.Width}×{result.Height}, {solidity}."
            : $"« {_importedName} » : {cells.Count:N0} voxels, {result.Length}×{result.Width}×{result.Height}.";

        // Raised here and not only where the file was chosen: the controls that adjust an import
        // hang off these, and anything that sets a source and rasterises it has to bring them with
        // it. One caller doing the notifying is one caller away from a panel that never appears.
        OnPropertyChanged(nameof(HasImportSource));
        OnPropertyChanged(nameof(ImportedName));
        OnPropertyChanged(nameof(HasImport));
        OnPropertyChanged(nameof(ImportedCount));
        Rebuild();
    }

    /// <summary>Where the part goes: centred across the beam, at the requested station, standing on
    /// whatever surface is under it.</summary>
    private (int X, int Y, int Z) Seat(MeshVoxeliser.Result part, int shipLength)
    {
        var hull = _grownHull;

        var minZ = hull?.MinZ ?? 0;
        var centreZ = minZ + (int)MathF.Round(_importedStation * (shipLength - 1));

        var offsetX = -part.Width / 2;
        var offsetZ = centreZ - part.Length / 2;

        // The deck under the middle of where the part will sit. Sampled across the part's own
        // footprint rather than at one column: a single probe on a hull with a slot down it can
        // easily find the bottom of the slot and bury the part in the hull.
        var deck = int.MinValue;

        if (hull is { IsEmpty: false })
        {
            for (var x = offsetX; x < offsetX + part.Width; x++)
            for (var z = offsetZ; z < offsetZ + part.Length; z++)
            for (var y = hull.MaxY; y >= hull.MinY; y--)
            {
                if (!hull.IsFilled(x, y, z)) continue;

                if (y > deck) deck = y;
                break;
            }
        }

        // Nothing under it -- a station off the end of the ship -- so it goes on the mid-line rather
        // than at the bottom of the world.
        if (deck == int.MinValue) deck = hull?.MinY ?? 0;

        return (offsetX, deck + 1, offsetZ);
    }

    private void ClearImport()
    {
        if (!HasImport) return;

        RecordForUndo();
        _parameters.Imported = null;
        _importedSource = null;
        _importedName = "";

        StatusText = "Import retiré. Ctrl+Z le rend.";
        OnPropertyChanged(nameof(HasImport));
        OnPropertyChanged(nameof(HasImportSource));
        OnPropertyChanged(nameof(ImportedName));
        OnPropertyChanged(nameof(ImportedCount));
        Rebuild();
    }

    public string SeedText { get => _seedText; set { _seedText = value; OnPropertyChanged(); } }

    public Color HullColor { get => ToWpf(_parameters.HullColor); set { _parameters.HullColor = ToShip(value); OnPropertyChanged(); Rebuild(); } }
    public Color AccentColor { get => ToWpf(_parameters.AccentColor); set { _parameters.AccentColor = ToShip(value); OnPropertyChanged(); Rebuild(); } }
    public Color EngineGlowColor { get => ToWpf(_parameters.EngineGlowColor); set { _parameters.EngineGlowColor = ToShip(value); OnPropertyChanged(); Rebuild(); } }
    public Color CockpitTintColor { get => ToWpf(_parameters.CockpitTintColor); set { _parameters.CockpitTintColor = ToShip(value); OnPropertyChanged(); Rebuild(); } }

    /// <summary>
    /// The same four colours as text, so any colour at all is reachable rather than only the twenty
    /// on offer -- and in the same #RRGGBB the design file is written in, so a livery can be copied
    /// between the two by hand.
    ///
    /// Unparseable text is ignored rather than rejected: the box is edited a character at a time,
    /// and "#2F6" on the way to "#2F66AD" is not an error, it is halfway through one.
    /// </summary>
    public string HullColorHex
    {
        get => Hex(HullColor);
        set { if (TryHex(value, out var c)) HullColor = c; OnPropertyChanged(); }
    }

    public string AccentColorHex
    {
        get => Hex(AccentColor);
        set { if (TryHex(value, out var c)) AccentColor = c; OnPropertyChanged(); }
    }

    public string EngineGlowColorHex
    {
        get => Hex(EngineGlowColor);
        set { if (TryHex(value, out var c)) EngineGlowColor = c; OnPropertyChanged(); }
    }

    public string CockpitTintColorHex
    {
        get => Hex(CockpitTintColor);
        set { if (TryHex(value, out var c)) CockpitTintColor = c; OnPropertyChanged(); }
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static bool TryHex(string? text, out Color colour)
    {
        colour = default;
        var hex = (text ?? string.Empty).Trim().TrimStart('#');
        if (hex.Length != 6) return false;

        if (!byte.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            return false;

        colour = Color.FromRgb(r, g, b);
        return true;
    }

    public Model3D? ShipModel { get => _shipModel; private set { _shipModel = value; OnPropertyChanged(); } }

    /// <summary>Where each family of settings attaches to the ship on screen, in voxel coordinates.
    /// Null until the first build finishes.</summary>
    public ShipAnchors? Anchors { get => _anchors; private set { _anchors = value; OnPropertyChanged(); } }

    /// <summary>Whether a generation is running. Drives the busy indicator, so a build that takes
    /// seconds looks like work in progress rather than like a frozen application.</summary>
    public bool IsGenerating { get => _isGenerating; private set { _isGenerating = value; OnPropertyChanged(); } }
    public string StatusText { get => _statusText; private set { _statusText = value; OnPropertyChanged(); } }
    public string Designation { get => _designation; private set { _designation = value; OnPropertyChanged(); } }
    public string MassClass { get => _massClass; private set { _massClass = value; OnPropertyChanged(); } }
    public int TriangleCount { get => _triangleCount; private set { _triangleCount = value; OnPropertyChanged(); } }

    public ICommand ApplySeedCommand { get; }
    public ICommand RerollSeedCommand { get; }
    public ICommand RandomizeShipCommand { get; }
    public ICommand VaryShipCommand { get; }
    public ICommand ApplySilhouetteCommand { get; }
    public ICommand SetHullColorCommand { get; }
    public ICommand SetAccentColorCommand { get; }
    public ICommand SetEngineGlowColorCommand { get; }
    public ICommand SetCockpitTintColorCommand { get; }
    public ICommand ApplyLiveryCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand SaveDesignCommand { get; }
    public ICommand OpenDesignCommand { get; }
    public ICommand ResetCustomProfilesCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand ClearSculptCommand { get; }
    public ICommand CleanSculptCommand { get; }
    public ICommand ImportMeshCommand { get; }
    public ICommand ClearImportCommand { get; }
    public ICommand ImportHullCommand { get; }
    public ICommand ReturnToGeneratorCommand { get; }
    public ICommand TurnImportCommand { get; }
    public ICommand TurnImportedHullCommand { get; }

    public MainViewModel()
    {
        _seedText = _parameters.Seed.ToString();

        ApplySeedCommand = new RelayCommand(_ => ApplySeed());
        RerollSeedCommand = new RelayCommand(_ => RerollSeed());
        RandomizeShipCommand = new RelayCommand(_ => Randomize());
        VaryShipCommand = new RelayCommand(_ => Vary());
        ApplySilhouetteCommand = new RelayCommand(s => ApplySilhouette((ShipSilhouette)s!));
        SetHullColorCommand = new RelayCommand(c => HullColor = (Color)c!);
        SetAccentColorCommand = new RelayCommand(c => AccentColor = (Color)c!);
        SetEngineGlowColorCommand = new RelayCommand(c => EngineGlowColor = (Color)c!);
        SetCockpitTintColorCommand = new RelayCommand(c => CockpitTintColor = (Color)c!);
        ApplyLiveryCommand = new RelayCommand(l => ApplyLivery((ShipLivery)l!));
        ExportCommand = new RelayCommand(_ => Export(), _ => _currentModel is not null);

        // Always available, unlike the .glb export: a design is the parameters, which exist from
        // the first frame, whereas the export needs a built mesh to write.
        ResetCustomProfilesCommand = new RelayCommand(_ => ResetCustomProfiles());
        UndoCommand = new RelayCommand(_ => Undo(), _ => CanUndo);
        RedoCommand = new RelayCommand(_ => Redo(), _ => CanRedo);
        ClearSculptCommand = new RelayCommand(_ => ClearSculpt(), _ => SculptCount > 0);
        CleanSculptCommand = new RelayCommand(_ => CleanSculpt(), _ => BuriedCount > 0);
        ImportMeshCommand = new RelayCommand(_ => ImportMesh());
        ClearImportCommand = new RelayCommand(_ => ClearImport(), _ => HasImport);
        ImportHullCommand = new RelayCommand(_ => ImportHull());
        ReturnToGeneratorCommand = new RelayCommand(_ => ReturnToGenerator(), _ => IsImportedHull);
        TurnImportCommand = new RelayCommand(TurnImport);
        TurnImportedHullCommand = new RelayCommand(TurnImportedHull);
        SaveDesignCommand = new RelayCommand(_ => SaveDesign());
        OpenDesignCommand = new RelayCommand(_ => OpenDesign());

        _rebuildDebounce.Tick += (_, _) => { _rebuildDebounce.Stop(); RebuildNow(); };

        RebuildNow();
    }

    private void ApplySeed()
    {
        if (int.TryParse(SeedText, out var seed))
        {
            _parameters.Seed = seed;
            Rebuild();
        }
        else
        {
            StatusText = $"Seed invalide : '{SeedText}'";
        }
    }

    private void RerollSeed()
    {
        _parameters.Seed = _random.Next(1000, 9999);
        SeedText = _parameters.Seed.ToString();
        Rebuild();
    }

    /// <summary>Applies a named silhouette and refreshes the whole panel, since it moves most of
    /// the parameters at once.</summary>
    private void ApplySilhouette(ShipSilhouette silhouette)
    {
        // Before the silhouette, which copies every parameter across and would take the layer with
        // it silently.
        ForgetSculpt($"Silhouette « {silhouette.Name} »");

        silhouette.ApplyTo(_parameters);
        OnPropertyChanged(string.Empty);
        StatusText = $"Silhouette « {silhouette.Name} » appliquée — {silhouette.Summary}.";
        Rebuild();
    }

    /// <summary>
    /// Another individual of the same kind of ship.
    ///
    /// Everything that decides *what* the ship is stays put -- hull arrangement, both planforms,
    /// wing style, engine and cockpit style, nacelle mount and lighting, and every on/off switch.
    /// Only the continuous proportions move, and only a little, plus a fresh seed.
    ///
    /// This is deliberately not "reroll the seed", which the ↻ beside the seed field already does:
    /// the seed alone varies where the greebles fall and roughly where the wings and tower sit, but
    /// every ship it produces has exactly the same proportions. Nor is it the full randomiser, which
    /// throws the silhouette away. What was missing is the middle: a second ship of the same class.
    /// </summary>
    private void Vary()
    {
        var p = _parameters;

        p.Seed = _random.Next(1, 1_000_000);
        _seedText = p.Seed.ToString();

        p.Length = Drift(p.Length, 4f, 90f);
        p.Beam = Drift(p.Beam, 0.6f, 18f);
        p.Depth = Drift(p.Depth, 0.3f, 12f);
        p.Taper = Drift(p.Taper, 0f, 1f);
        p.KeelFlatness = Drift(p.KeelFlatness, 0f, 1f);
        p.HullSpacing = Drift(p.HullSpacing, 0.1f, 6f);
        p.PrimaryHullFraction = Drift(p.PrimaryHullFraction, 0.2f, 0.8f);
        p.PrimaryHullBreadth = Drift(p.PrimaryHullBreadth, 0.3f, 1.5f);
        p.SecondaryHullBreadth = Drift(p.SecondaryHullBreadth, 0.3f, 1.5f);
        p.NeckLength = Drift(p.NeckLength, 0f, 0.4f);
        p.SecondaryHullDrop = Drift(p.SecondaryHullDrop, 0.2f, 4f);
        p.SecondaryHullLength = Drift(p.SecondaryHullLength, 0.25f, 1f);

        p.WingSpan = Drift(p.WingSpan, 0.5f, 36f);
        p.WingSweepDegrees = Drift(p.WingSweepDegrees, -30f, 85f);
        p.WingDihedralDegrees = Drift(p.WingDihedralDegrees, -60f, 60f);
        p.WingChord = Drift(p.WingChord, 0.2f, 3f);
        p.WingTaper = Drift(p.WingTaper, 0f, 1f);
        p.WingThickness = Drift(p.WingThickness, 0.2f, 3f);
        p.WingHeight = Drift(p.WingHeight, 0.2f, 4f);
        p.WingPosition = Drift(p.WingPosition, 0.3f, 0.8f);

        // Only when the ship already has some. Drifting it up from zero would put an encrusted
        // variant beside a plain one and call them the same kind of ship, and it is by far the most
        // expensive thing in the generator to turn on by accident.
        if (p.Encrustation > 0f) p.Encrustation = Drift(p.Encrustation, 0.1f, 1f);
        p.CannonSize = Drift(p.CannonSize, 0.2f, 4f);
        p.CannonLength = Drift(p.CannonLength, 0.2f, 5f);

        p.CockpitSize = Drift(p.CockpitSize, 0.15f, 4f);
        p.SuperstructureSize = Drift(p.SuperstructureSize, 0.15f, 5f);
        p.TowerPosition = Drift(p.TowerPosition, 0.08f, 0.95f);
        p.SpineHeight = Drift(p.SpineHeight, 0.1f, 4f);

        p.NacelleWidth = Drift(p.NacelleWidth, 0.1f, 4f);
        p.NacelleLength = Drift(p.NacelleLength, 0.1f, 4f);
        p.NacelleSpacing = Drift(p.NacelleSpacing, 0.05f, 6f);
        p.NacelleRise = Drift(p.NacelleRise, -4f, 4f);
        p.NacelleSweep = Drift(p.NacelleSweep, 0f, 0.95f);
        p.PylonChord = Drift(p.PylonChord, 0.2f, 6f);

        p.GreebleDensity = Drift(p.GreebleDensity, 0f, 1f);
        p.DiscTerracing = Drift(p.DiscTerracing, 0f, 1f);
        p.DiscRim = Drift(p.DiscRim, 0f, 1.5f);
        p.DiscHub = Drift(p.DiscHub, 0f, 2.5f);
        p.CockpitBoom = Drift(p.CockpitBoom, 0.2f, 4f);
        p.WheelHubSize = Drift(p.WheelHubSize, 0.2f, 3f);

        // Counts move by at most one. A fighter that grew from two engines to six would no longer
        // be a variation of anything.
        p.Decks = Step(p.Decks, 1, 12);
        p.EngineCount = Step(p.EngineCount, 0, 10);
        p.TurretCount = Step(p.TurretCount, 0, 24);
        p.WheelSpokes = Step(p.WheelSpokes, 0, 12);

        OnPropertyChanged(string.Empty);
        StatusText = $"Variante générée sur la même silhouette — graine {p.Seed}.";
        Rebuild();
    }

    /// <summary>
    /// Moves a value by up to 18% of its own magnitude, clamped to the range its slider offers.
    ///
    /// Proportional rather than a fixed step, since the same absolute nudge that barely shows on a
    /// 90 m hull would double a 0.2 pylon chord. The span is added in as a floor so a value sitting
    /// at zero -- flat keel, no taper -- can still move; multiplied alone it would be stuck there
    /// forever.
    /// </summary>
    private float Drift(float value, float min, float max)
    {
        var amplitude = 0.18f * (Math.Abs(value) + (max - min) * 0.08f);
        var moved = value + ((float)_random.NextDouble() * 2f - 1f) * amplitude;
        return Math.Clamp(moved, min, max);
    }

    private int Step(int value, int min, int max) =>
        Math.Clamp(value + _random.Next(-1, 2), min, max);

    private void Randomize()
    {
        // Cleared deliberately. Unlike a silhouette this does not copy a template over the
        // parameters, so a sculpt left alone here would survive onto an entirely different ship --
        // which is worse than losing it: the voxels would still be at their old coordinates, now
        // hanging in the space beside whatever was drawn instead.
        ForgetSculpt("Vaisseau aléatoire");

        _parameters.HullClass = HullClasses[_random.Next(HullClasses.Count)];

        // The composite arrangement is a distinctive read, so it turns up sometimes rather than
        // half the time -- but it does turn up. Leaving it out entirely, which this method did when
        // the arrangement was added, made a whole half of the generator unreachable by the one
        // button most likely to be pressed first.
        _parameters.HullArrangement = _random.NextDouble() < 0.25
            ? HullArrangement.Composite
            : HullArrangement.Parallel;
        _parameters.PrimaryHullFraction = 0.32f + (float)_random.NextDouble() * 0.26f;
        _parameters.SecondaryHullDrop = 0.9f + (float)_random.NextDouble() * 1.6f;
        _parameters.SecondaryHullLength = 0.45f + (float)_random.NextDouble() * 0.55f;
        _parameters.Deflector = _random.NextDouble() > 0.2;

        // Single hull most of the time: catamarans and trimarans are a distinctive silhouette,
        // and making them as common as the conventional layout would dilute that.
        _parameters.HullCount = _random.NextDouble() switch { < 0.65 => 1, < 0.85 => 2, _ => 3 };
        _parameters.HullSpacing = 0.6f + (float)_random.NextDouble() * 1.1f;

        _parameters.HullShape = NamedHullShapes[_random.Next(NamedHullShapes.Length)];
        _parameters.SecondaryHullShape = NamedHullShapes[_random.Next(NamedHullShapes.Length)];
        _parameters.Length = 6f + (float)_random.NextDouble() * 30f;
        _parameters.Beam = 1f + (float)_random.NextDouble() * 7f;
        // Drawn independently of the beam, which is the whole point of it being its own dimension:
        // random ships now include wide flat hulls and narrow deep ones, not only scaled cubes.
        _parameters.Depth = 0.8f + (float)_random.NextDouble() * 4f;
        _parameters.Taper = (float)_random.NextDouble();

        // Mostly hulls with some keel chamfer left, but a flat-bottomed wedge turns up regularly
        // enough to be part of the vocabulary rather than a curiosity.
        _parameters.KeelFlatness = _random.NextDouble() < 0.3 ? 0.7f + (float)_random.NextDouble() * 0.3f
                                                             : (float)_random.NextDouble() * 0.4f;
        _parameters.DorsalSpine = _random.NextDouble() < 0.3;
        _parameters.SpineHeight = 0.7f + (float)_random.NextDouble() * 1.4f;
        _parameters.TowerPosition = 0.2f + (float)_random.NextDouble() * 0.7f;
        _parameters.TowerDomes = _random.NextDouble() < 0.35;
        _parameters.Decks = 1 + _random.Next(4);
        _parameters.WingStyle = WingStyles[_random.Next(WingStyles.Count)];
        _parameters.WingSpan = 2f + (float)_random.NextDouble() * 10f;
        _parameters.WingSweepDegrees = _random.Next(61);

        // Mostly level, occasionally drooping or gulled. Drawn uniformly, wings would be crooked
        // more often than straight, and a random fleet where nothing sits flat reads as broken
        // rather than as varied.
        _parameters.WingDihedralDegrees = _random.NextDouble() < 0.6 ? 0f : _random.Next(-45, 31);
        _parameters.WingtipCannons = _random.NextDouble() < 0.35;
        _parameters.CannonSize = 0.5f + (float)_random.NextDouble() * 1.5f;
        _parameters.EngineCount = 1 + _random.Next(4);
        _parameters.EngineStyle = EngineStyles[_random.Next(EngineStyles.Count)];
        _parameters.CockpitStyle = CockpitStyles[_random.Next(CockpitStyles.Count)];
        _parameters.CockpitSize = 0.6f + (float)_random.NextDouble();
        _parameters.Greebles = _random.NextDouble() > 0.15;
        _parameters.GreebleDensity = (float)_random.NextDouble();
        _parameters.TurretCount = _random.Next(9);
        _parameters.Superstructure = _random.NextDouble() > 0.2;
        _parameters.SuperstructureSize = 0.7f + (float)_random.NextDouble() * 0.8f;
        _parameters.Nacelles = _random.NextDouble() > 0.35;
        // Drawn independently, so random ships get stubby and elongated pods rather than only
        // uniformly-scaled ones -- the reason the knob was split in the first place.
        _parameters.NacelleWidth = 0.6f + (float)_random.NextDouble() * 0.9f;
        _parameters.NacelleLength = 0.6f + (float)_random.NextDouble() * 0.9f;
        _parameters.NacelleSpacing = 0.5f + (float)_random.NextDouble() * 1.3f;
        // Straddle both mounting idioms: slung underneath, or raised and swept back.
        _parameters.NacelleRise = -1.2f + (float)_random.NextDouble() * 2.6f;
        _parameters.NacelleSweep = (float)_random.NextDouble() * 0.4f;
        _parameters.NacelleMount = HullMounts[_random.Next(HullMounts.Count)];
        _parameters.NacelleStyle = _random.NextDouble() < 0.4 ? NacelleStyle.Warp : NacelleStyle.Thruster;
        _parameters.PylonChord = 0.6f + (float)_random.NextDouble() * 2.4f;

        // Composite ships get their shape choices narrowed, last so nothing above overrides them.
        // Two hulls drawn independently from the full set would as often as not hang a slab under a
        // slab, which is not a composite ship so much as two ships sharing a neck; and a saucer
        // ship with wings on it stops reading as either thing.
        if (_parameters.HullArrangement == HullArrangement.Composite)
        {
            _parameters.HullShape = _random.NextDouble() < 0.7 ? HullShape.Saucer : HullShape.Hammerhead;
            _parameters.SecondaryHullShape = _random.NextDouble() < 0.6 ? HullShape.Spindle : HullShape.Dart;
            _parameters.WingStyle = WingStyle.None;
            _parameters.Nacelles = true;
            _parameters.NacelleMount = HullMount.Secondary;
            _parameters.NacelleStyle = NacelleStyle.Warp;
            _parameters.NacelleRise = 0.8f + (float)_random.NextDouble() * 1.6f;
            _parameters.PylonChord = 2f + (float)_random.NextDouble() * 2.5f;

            // A composite ship is two hulls deep, so the same beam that suits one hull makes a
            // gaunt pair. Kept off the bottom of the range rather than widened outright, which
            // would push the far corner of length x beam past what the budget allows.
            _parameters.Beam = MathF.Max(_parameters.Beam, 4f);
        }

        // The far corner of length x beam is over budget, and a composite ship stacks two hulls so
        // it gets there sooner. Shrunk until it fits rather than drawn from ranges narrow enough to
        // be safe everywhere: the button's whole job is to produce a ship, and one that lands on
        // "gabarit trop grand" has produced nothing at all.
        while (VoxelShipGrower.EstimateBoundingVoxels(_parameters) > MaxBoundingVoxels
               && _parameters.Length > 5f)
        {
            _parameters.Length *= 0.9f;
            _parameters.Beam *= 0.93f;
        }

        _parameters.Seed = _random.Next(1000, 9999);
        // Half the time one of the named schemes, half the time a fresh draw.
        //
        // The ranges below keep a random ship inside the reference art style, which is what they
        // are for and equally their limit: they can produce a pale hull with a mid-dark marking and
        // never a Borg green, a rusted ochre or a stealth black. Pulling a whole livery some of the
        // time widens the fleet without loosening the ranges into ships that no longer match.
        if (_random.NextDouble() < 0.5)
        {
            ShipLivery.All[_random.Next(ShipLivery.All.Count)].ApplyTo(_parameters);
        }
        else
        {
            _parameters.HullColor = ShipColor.RandomHsl(_random, 4, 18, 72, 90);
            _parameters.AccentColor = ShipColor.RandomHsl(_random, 45, 75, 32, 52);
            _parameters.EngineGlowColor = ShipColor.RandomHsl(_random, 60, 95, 58, 76);
            _parameters.CockpitTintColor = ShipColor.RandomHsl(_random, 15, 40, 12, 24);
        }

        SeedText = _parameters.Seed.ToString();
        OnPropertyChanged(string.Empty); // refresh every bound property at once
        Rebuild();
    }

    /// <summary>
    /// Asks for a rebuild soon rather than now. A slider raises its value on every mouse move, and
    /// generation is a whole-volume rebuild that runs to a second or more at the wide end of the
    /// ranges -- rebuilding per tick would mean dragging a slider queues dozens of them and the
    /// window stops responding. Waiting for the drag to settle gives one rebuild per gesture.
    /// </summary>
    private void Rebuild()
    {
        // Any change that is not a brush stroke invalidates the cached hull. Set here rather than
        // in each of the sixty setters: every one of them already calls this, and a parameter added
        // later would otherwise be the one that quietly kept sculpting a hull it had changed.
        _regrowNeeded = true;
        _rebuildDebounce.Stop();
        _rebuildDebounce.Start();
    }

    /// <summary>Asks for a rebuild that reuses the grown hull. Only the edit layer may do this --
    /// everything else goes through <see cref="Rebuild"/>, which drops the cache.</summary>
    private void RebuildSculpt()
    {
        _rebuildDebounce.Stop();
        _rebuildDebounce.Start();
    }

    /// <summary>
    /// Runs one generation at a time on a worker thread, and remembers whether another was asked for
    /// while it ran.
    ///
    /// Serialised rather than fired per request on purpose. Starting a second build concurrently
    /// would have two multi-hundred-megabyte voxel grids alive at once, which is the one thing the
    /// budget exists to prevent; queueing every request instead would work through a backlog of ships
    /// nobody wants to see any more. One in flight plus "the newest request wins" gives both bounded
    /// memory and the right final answer.
    ///
    /// The flags are only ever touched on the UI thread -- this is async void on the dispatcher, so
    /// the continuation after each await comes back to it -- which is why they need no locking.
    /// </summary>
    private async void RebuildNow()
    {
        if (_buildInFlight)
        {
            _buildPending = true;
            return;
        }

        _buildInFlight = true;
        IsGenerating = true;

        try
        {
            do
            {
                _buildPending = false;

                // Snapshotted before crossing to the worker: the UI keeps mutating the live
                // parameters while the build runs, and a ship grown from half of one setting and
                // half of the next is not a ship anyone asked for.
                var snapshot = _parameters.Clone();

                // Length, beam and depth multiply -- the grid is a volume -- so the far corner is far
                // more expensive than any one slider suggests. Refused rather than silently clamped:
                // a slider that moves while the ship ignores it is worse than being told why nothing
                // happened, and the previous ship stays on screen meanwhile.
                // The budget is a product of length, beam and depth, none of which describes an
                // imported hull. What bounds that one is the voxeliser's own ceiling on the side it
                // will rasterise into.
                var box = VoxelShipGrower.BoundingBoxFor(snapshot);
                if (!snapshot.IsImportedHull && box.Voxels > MaxBoundingVoxels)
                {
                    // Names the dimension actually responsible. "Reduce the length or the beam" was
                    // useless advice on a disc planform, whose width *is* its length.
                    // Nommer la dimension responsable. « Réduire la longueur ou le maître-bau »
                    // n'aide pas sur une forme dont la longueur *est* la largeur, et le cube va plus
                    // loin encore : elle y fixe les trois arêtes, donc le budget grimpe au cube.
                    var disc = snapshot.HullShape == HullShape.Cube
                        ? " (sur un cube, la longueur fixe les trois arêtes)"
                        : HullShapeProfile.IsDisc(snapshot.HullShape)
                            ? " (sur une soucoupe ou un anneau, la longueur fixe aussi la largeur)"
                            : "";

                    StatusText = $"Gabarit trop grand : encombrement {box.Length} × {box.Width} × {box.Height} voxels " +
                                 $"= {box.Voxels / 1000:N0}k, maximum {MaxBoundingVoxels / 1000:N0}k. " +
                                 $"Réduire {box.Dominant}{disc}.";
                    continue;
                }

                if (!snapshot.IsImportedHull)
                    StatusText = $"Génération en cours — encombrement {box.Voxels / 1000:N0}k voxels…";

                // Read before the await and cleared with it, so a parameter change landing while a
                // build is in flight cannot have its regrow swallowed by the sculpt path.
                var cached = !_regrowNeeded && _grownHull is not null && _grownAnchors is not null
                    ? (_grownHull, _grownAnchors)
                    : ((VoxelGrid, ShipAnchors)?)null;
                _regrowNeeded = false;

                var stopwatch = Stopwatch.StartNew();
                try
                {
                    var built = await Task.Run(() => Generate(snapshot, cached));
                    stopwatch.Stop();

                    _currentModel = built.Model;
                    _grownHull = built.Hull;
                    _grownAnchors = built.Anchors;
                    _sculptedHull = built.Sculpted;
                    _buried = built.Buried;
                    OnPropertyChanged(nameof(BuriedCount));
                    OnPropertyChanged(nameof(Buried));

                    // Assigned in the same block as the visual, never separately: markers describing
                    // a different ship from the one on screen would be worse than no markers.
                    // Null for an imported hull, which is what makes the pins disappear rather than
                    // point at the origin. They describe where a family of settings attaches, and a
                    // ship out of a file has no settings to attach.
                    Anchors = snapshot.IsImportedHull ? null : built.Anchors;
                    ShipModel = built.Visual;
                    Designation = built.Designation;
                    MassClass = built.MassClass;
                    TriangleCount = built.Triangles;
                    StatusText = $"Vaisseau '{built.Designation}' généré ({built.Triangles:N0} triangles, " +
                                 $"{stopwatch.Elapsed.TotalSeconds:0.0} s).";
                }
                catch (Exception ex)
                {
                    StatusText = $"Erreur de génération : {ex.Message}";
                }
            }
            while (_buildPending);
        }
        finally
        {
            _buildInFlight = false;
            IsGenerating = false;
        }
    }

    private sealed record Built(
        SharpGLTF.Schema2.ModelRoot Model, Model3D Visual, string Designation, string MassClass, int Triangles,
        ShipAnchors Anchors, VoxelGrid Hull, VoxelGrid Sculpted,
        IReadOnlyList<(int X, int Y, int Z)> Buried);

    /// <summary>
    /// Everything that can be done off the UI thread. The visual comes back frozen, which is what
    /// makes it legal to hand a WPF object built on a worker to the dispatcher.
    /// </summary>
    /// <param name="cached">A hull already grown from these parameters, with its anchors, when only
    /// the edit layer has changed since. Null grows a new one.
    ///
    /// The anchors travel with the hull rather than being recomputed, because they come out of
    /// growth and this path exists precisely to skip it. They are derived from the layout and the
    /// envelopes, neither of which a brush stroke touches, so the ones already on screen are still
    /// the right ones.</param>
    private static Built Generate(ShipParameters p, (VoxelGrid Hull, ShipAnchors Anchors)? cached)
    {
        VoxelGrid hull;
        ShipAnchors anchors;

        if (cached is { } ready)
            (hull, anchors) = ready;
        else
            hull = ProceduralShipBuilder.GrowHull(p, out anchors);

        var sculpted = ProceduralShipBuilder.Sculpted(p, hull, anchors);
        var model = ProceduralShipBuilder.Build(p, sculpted);
        return new Built(
            model,
            GltfMeshConverter.ToModel3DGroup(model),
            ProceduralShipBuilder.Designation(p),
            ProceduralShipBuilder.MassClass(p),
            ProceduralShipBuilder.CountTriangles(model),
            anchors, hull, sculpted,
            p.Edits?.Buried(sculpted, anchors) ?? Array.Empty<(int, int, int)>());
    }

    /// <summary>
    /// Writes the parameters to a design file.
    ///
    /// Note what is not saved: the mesh. Everything downstream is deterministic from the parameters
    /// and the seed, so a couple of kilobytes of JSON rebuild the ship exactly -- and unlike a saved
    /// mesh, they can be read, diffed and edited afterwards. The .glb export beside it answers the
    /// other question: what Unity needs, which is the geometry and none of the knobs.
    /// </summary>
    private void SaveDesign()
    {
        var dialog = new SaveFileDialog
        {
            FileName = Designation.ToLowerInvariant() + ShipDesignFile.Extension,
            Filter = ShipDesignFile.DialogFilter,
            DefaultExt = ShipDesignFile.Extension,
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            ShipDesignFile.Save(_parameters, dialog.FileName, Designation);
            StatusText = $"Design enregistré dans {dialog.FileName}";
        }
        catch (Exception ex)
        {
            StatusText = $"Échec de l'enregistrement : {ex.Message}";
        }
    }

    /// <summary>
    /// Reads a design file over the current ship.
    ///
    /// Follows the silhouette path exactly -- mutate the live parameters, tell the whole panel to
    /// re-read, rebuild -- because a file moves nearly every parameter at once and raising forty
    /// individual notifications would be both slower and easy to leave one out of.
    /// </summary>
    private void OpenDesign()
    {
        var dialog = new OpenFileDialog
        {
            Filter = ShipDesignFile.DialogFilter,
            CheckFileExists = true,
        };

        if (dialog.ShowDialog() != true)
            return;

        ShipDesignFile.LoadResult loaded;
        try
        {
            loaded = ShipDesignFile.Load(dialog.FileName);
        }
        catch (Exception ex)
        {
            StatusText = $"Impossible d'ouvrir ce fichier : {ex.Message}";
            return;
        }

        ForgetSculpt("Design ouvert");

        // Copied field by field into the instance the whole UI is already bound to. Replacing
        // _parameters with the loaded object would leave every existing binding pointing at the
        // old one, and the panel would show the previous ship while the viewport showed the new.
        foreach (var property in typeof(ShipParameters).GetProperties())
            if (property.CanWrite)
                property.SetValue(_parameters, property.GetValue(loaded.Parameters));

        // A file can name the drawn shape and carry no curves -- hand-written, or written by a
        // version that had the shape and not the profiles. Filled from the last named planform
        // rather than left blank, and before the rebuild below, so the ship is built from the same
        // curves the panel shows: two empty frames beside a hull that plainly has a shape is the
        // panel disagreeing with the viewport.
        if (_parameters.HullShape == HullShape.Custom)
            SeedCustomProfiles(_shapeBeforeCustom);

        // Not bound to a parameter: the seed box holds text the user may be part-way through
        // editing, so it has its own state and has to be told separately.
        SeedText = _parameters.Seed.ToString();

        OnPropertyChanged(string.Empty);

        var name = System.IO.Path.GetFileName(dialog.FileName);
        StatusText = loaded.Warnings.Count == 0
            ? $"Design « {loaded.Document.Designation ?? name} » chargé."
            : $"Design « {loaded.Document.Designation ?? name} » chargé avec " +
              $"{loaded.Warnings.Count} réserve(s) : {string.Join(" ", loaded.Warnings)}";

        Rebuild();
    }

    /// <summary>Paints the ship and changes nothing else. Refreshes the whole panel rather than
    /// four properties, since the hex boxes mirror the swatches and both have to follow.</summary>
    private void ApplyLivery(ShipLivery livery)
    {
        livery.ApplyTo(_parameters);
        OnPropertyChanged(string.Empty);
        StatusText = $"Livrée « {livery.Name} » appliquée — {livery.Summary}.";
        Rebuild();
    }

    private void Export()
    {
        if (_currentModel is null)
            return;

        var dialog = new SaveFileDialog
        {
            FileName = $"{Designation.ToLowerInvariant()}.glb",
            Filter = "glTF binaire (*.glb)|*.glb"
        };

        if (dialog.ShowDialog() == true)
        {
            _currentModel.SaveGLB(dialog.FileName);
            StatusText = $"Exporté vers {dialog.FileName}";
        }
    }

    private static Color ToWpf(ShipColor c) => Color.FromRgb(
        (byte)(Math.Clamp(c.R, 0f, 1f) * 255),
        (byte)(Math.Clamp(c.G, 0f, 1f) * 255),
        (byte)(Math.Clamp(c.B, 0f, 1f) * 255));

    private static ShipColor ToShip(Color c) => ShipColor.FromBytes(c.R, c.G, c.B);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
