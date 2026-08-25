using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using ShipDesign.App.ViewModels;
using ShipDesign.Core.Procedural;

namespace ShipDesign.App.Sculpting;

/// <summary>
/// Drives the brush: turns pointer positions into voxels, shows what is about to happen, and hands
/// a finished stroke to the view model.
///
/// It owns the pointer rather than the viewport doing so, because while the brush is live the left
/// button means something else entirely. Orbiting moves to the right button for as long as that
/// lasts, and the gestures are put back exactly as they were on the way out -- a viewer that stayed
/// subtly rewired after a visit to the sculpt tools would be a bug nobody could name.
///
/// Nothing here writes to the ship. A stroke is accumulated locally and shown as loose boxes over
/// the model; only on release does it become an edit, which is what makes one drag one undo step
/// and one rebuild rather than several hundred of each.
/// </summary>
public sealed class SculptController
{
    private readonly HelixViewport3D _viewport;
    private readonly MainViewModel _model;
    private readonly ModelVisual3D _overlay = new();

    /// <summary>The orbit gesture as it was before the brush took the left button, or null while
    /// nothing has been changed. Captured on activation and not in the constructor: the viewport's
    /// template has not been applied that early, so what is read there is a default the style may
    /// still overwrite.</summary>
    private MouseGesture? _rotateGesture;

    /// <summary>The stroke in progress, and the voxels already in it -- a drag crosses the same
    /// cell many times and each one must be decided once.</summary>
    private readonly Dictionary<(int X, int Y, int Z), VoxelMaterial?> _stroke = new();

    private bool _dragging;
    private VoxelHit? _hover;

    /// <summary>How much larger than a voxel the preview and hover boxes are drawn. Enough to win
    /// the depth test against the face they sit on: at exactly one voxel a repaint would be drawn
    /// in the same plane as the plating it replaces and would flicker against it.</summary>
    private const double Swell = 1.06;

    public SculptController(HelixViewport3D viewport, MainViewModel model)
    {
        _viewport = viewport;
        _model = model;

        viewport.Children.Add(_overlay);

        viewport.PreviewMouseLeftButtonDown += OnMouseDown;
        viewport.PreviewMouseMove += OnMouseMove;
        viewport.PreviewMouseLeftButtonUp += OnMouseUp;
        viewport.MouseLeave += (_, _) => ClearHover();

        model.PropertyChanged += OnModelChanged;
    }

    private bool Active => _model.Sculpting;

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_viewport.Dispatcher.CheckAccess())
        {
            _viewport.Dispatcher.BeginInvoke(new Action(() => OnModelChanged(sender, e)));
            return;
        }

        if (e.PropertyName == nameof(MainViewModel.Sculpting))
        {
            SwapOrbitGesture();

            if (!Active) Cancel();
            Redraw();
            return;
        }

        // The rebuilt ship now contains the stroke, so the boxes standing in for it have to go --
        // otherwise every committed stroke leaves a slightly larger ghost of itself behind.
        if ((e.PropertyName == nameof(MainViewModel.ShipModel)
             || e.PropertyName == nameof(MainViewModel.Buried)) && !_dragging)
        {
            _stroke.Clear();
            Redraw();
        }
    }

    /// <summary>
    /// Moves orbiting off the left button while the brush has it, and puts it back afterwards.
    ///
    /// Only when it would actually collide. The viewport already orbits on the right button by
    /// default, in which case there is nothing to move and moving it anyway would be the tool
    /// rearranging a viewer it has no quarrel with. Panning is left alone for the same reason.
    /// </summary>
    private void SwapOrbitGesture()
    {
        if (Active)
        {
            if (_viewport.RotateGesture?.MouseAction != MouseAction.LeftClick) return;

            _rotateGesture = _viewport.RotateGesture;
            _viewport.RotateGesture = new MouseGesture(MouseAction.RightClick);
            return;
        }

        if (_rotateGesture is null) return;

        _viewport.RotateGesture = _rotateGesture;
        _rotateGesture = null;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Active) return;

        _dragging = true;
        _viewport.CaptureMouse();
        Paint(e.GetPosition(_viewport));
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!Active) return;

        var position = e.GetPosition(_viewport);

        if (_dragging)
        {
            Paint(position);
            e.Handled = true;
            return;
        }

        var hit = Cast(position);
        if (hit.Equals(_hover)) return;

        _hover = hit;
        Redraw();
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;

        _dragging = false;
        _viewport.ReleaseMouseCapture();
        e.Handled = true;

        if (_stroke.Count == 0) return;

        // Handed over whole. The boxes stay on screen until the rebuilt ship replaces them, so the
        // stroke does not blink out of existence while the mesher works.
        _model.ApplyStroke(_stroke.Select(v => new ShipEdit(v.Key.X, v.Key.Y, v.Key.Z, v.Value)).ToList());
    }

    /// <summary>Drops a stroke in progress without applying it.</summary>
    private void Cancel()
    {
        if (_dragging) _viewport.ReleaseMouseCapture();

        _dragging = false;
        _stroke.Clear();
        _hover = null;
    }

    private void ClearHover()
    {
        if (_hover is null) return;

        _hover = null;
        Redraw();
    }

    /// <summary>The voxel under the pointer, cast against the grid rather than against the mesh.</summary>
    private VoxelHit? Cast(Point position)
    {
        if (_model.SculptTarget is not { } grid) return null;

        var ray = Viewport3DHelper.Point2DtoRay3D(_viewport.Viewport, position);
        if (ray is null) return null;

        // The meshers use identity transforms throughout, so world-to-voxel is the one division.
        var scale = VoxelShipGrower.VoxelSize;

        return VoxelRay.Cast(grid,
            new System.Numerics.Vector3(
                (float)(ray.Origin.X / scale), (float)(ray.Origin.Y / scale), (float)(ray.Origin.Z / scale)),
            new System.Numerics.Vector3(
                (float)ray.Direction.X, (float)ray.Direction.Y, (float)ray.Direction.Z));
    }

    private void Paint(Point position)
    {
        if (_model.SculptTarget is not { } grid) return;
        if (Cast(position) is not { } hit) return;

        _hover = hit;

        var (cx, cy, cz) = _model.SculptTool == SculptTool.Place ? hit.Against : hit.Voxel;
        var reach = _model.SculptRadius - 1;
        var added = false;

        for (var x = cx - reach; x <= cx + reach; x++)
        for (var y = cy - reach; y <= cy + reach; y++)
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            // A brush wider than one voxel would otherwise repaint the hull it is building against:
            // placing only fills what is empty, erasing and painting only touch what is there. The
            // grid consulted is the sculpted one, so voxels put down by an earlier stroke count.
            var filled = grid.IsFilled(x, y, z) || _stroke.TryGetValue((x, y, z), out var pending) && pending is not null;

            var wanted = _model.SculptTool switch
            {
                SculptTool.Place when !filled => (VoxelMaterial?)_model.SculptMaterial,
                SculptTool.Paint when filled => _model.SculptMaterial,
                SculptTool.Erase when filled => null,
                _ => (VoxelMaterial?)null,
            };

            if (_model.SculptTool != SculptTool.Erase && wanted is null) continue;
            if (_model.SculptTool == SculptTool.Erase && !filled) continue;

            if (_stroke.TryGetValue((x, y, z), out var already) && already == wanted) continue;

            _stroke[(x, y, z)] = wanted;
            added = true;
        }

        if (added) Redraw();
    }

    /// <summary>
    /// Rebuilds the overlay: the stroke so far, and a marker on the voxel the brush would act on.
    ///
    /// Rebuilt whole each time rather than appended to. A stroke is at most a few hundred boxes and
    /// this runs on a pointer move, which sounds like the wrong trade until you try keeping a
    /// mutable mesh in step with a brush that can revisit the same voxel with a different answer.
    /// </summary>
    private void Redraw()
    {
        // The notification that brings us here can arrive off the UI thread. Generation runs on a
        // worker and the continuation that assigns ShipModel resumes on whatever context was
        // captured; the bindings elsewhere survive that because WPF's binding engine marshals for
        // them, and a direct subscriber like this one gets no such favour -- it throws on the first
        // Children access instead. Cheap to check, and the alternative is a crash that only appears
        // when the timing is unlucky.
        if (!_overlay.Dispatcher.CheckAccess())
        {
            _overlay.Dispatcher.BeginInvoke(new Action(Redraw));
            return;
        }

        _overlay.Children.Clear();

        if (!Active) return;

        var scale = VoxelShipGrower.VoxelSize;
        var colours = VoxelMesher.BaseColours(_model.Parameters);
        var mirror = _model.SculptMirror;

        var byColour = new Dictionary<Color, List<(int X, int Y, int Z)>>();

        void Box(int x, int y, int z, Color colour)
        {
            if (!byColour.TryGetValue(colour, out var cells))
                byColour[colour] = cells = new List<(int, int, int)>();

            cells.Add((x, y, z));
        }

        foreach (var ((x, y, z), material) in _stroke)
        {
            // Erased voxels are still standing in the model until the rebuild lands, so they are
            // marked rather than hidden. Red, because it is the one thing on screen that is about
            // to be taken away.
            var colour = material is null
                ? Color.FromRgb(0xE0, 0x4C, 0x3B)
                : ToWpf(colours[material.Value]);

            Box(x, y, z, colour);
            if (mirror && x != 0) Box(-x, y, z, colour);
        }

        foreach (var (colour, cells) in byColour)
            _overlay.Children.Add(new ModelVisual3D { Content = Cubes(cells, scale, colour) });

        // Voxels the hull has grown over since they were drawn. Marked while the brush is live and
        // nowhere else: they are inside the ship, so the marker is the only way to know they are
        // there, and it would be a strange thing to show someone who is not sculpting.
        var lost = _model.Buried;
        if (lost.Count > 0)
        {
            var marker = new List<(int, int, int)>(lost.Count);
            foreach (var (x, y, z) in lost) marker.Add((x, y, z));

            _overlay.Children.Add(new ModelVisual3D
            {
                Content = Cubes(marker, scale, Color.FromArgb(0xB0, 0xE0, 0x4C, 0x3B)),
            });
        }

        if (_hover is not { } hit || _dragging) return;

        var (hx, hy, hz) = _model.SculptTool == SculptTool.Place ? hit.Against : hit.Voxel;

        // Translucent rather than solid: the marker has to say which cell without hiding what is in
        // it, and on the erase tool what is in it is the thing being aimed at.
        _overlay.Children.Add(new ModelVisual3D
        {
            Content = Cubes(new[] { (hx, hy, hz) }, scale, Color.FromArgb(0x88, 0xF2, 0xA6, 0x5C)),
        });
    }

    /// <summary>
    /// One model holding a cube per cell, drawn slightly oversized.
    ///
    /// Hand-built rather than taken from the toolkit, for the same reason the studio view builds
    /// its own geometry: this is six quads with flat normals, and a dependency buys nothing here.
    /// </summary>
    private static GeometryModel3D Cubes(IReadOnlyCollection<(int X, int Y, int Z)> cells, float scale, Color colour)
    {
        var mesh = new MeshGeometry3D();
        var half = scale * Swell / 2;

        foreach (var (x, y, z) in cells)
        {
            var cx = x * scale;
            var cy = y * scale;
            var cz = z * scale;

            Point3D At(int sx, int sy, int sz) => new(cx + sx * half, cy + sy * half, cz + sz * half);

            // Written out rather than derived from an axis and a sign. Six faces with the winding
            // spelled out is the same shape as the studio mesher's, reads at a glance, and cannot
            // get the corner order subtly wrong on two of the six.
            AddQuad(mesh, At(1, -1, 1), At(1, -1, -1), At(1, 1, -1), At(1, 1, 1), new Vector3D(1, 0, 0));
            AddQuad(mesh, At(-1, -1, -1), At(-1, -1, 1), At(-1, 1, 1), At(-1, 1, -1), new Vector3D(-1, 0, 0));
            AddQuad(mesh, At(-1, 1, 1), At(1, 1, 1), At(1, 1, -1), At(-1, 1, -1), new Vector3D(0, 1, 0));
            AddQuad(mesh, At(-1, -1, -1), At(1, -1, -1), At(1, -1, 1), At(-1, -1, 1), new Vector3D(0, -1, 0));
            AddQuad(mesh, At(-1, -1, 1), At(1, -1, 1), At(1, 1, 1), At(-1, 1, 1), new Vector3D(0, 0, 1));
            AddQuad(mesh, At(1, -1, -1), At(-1, -1, -1), At(-1, 1, -1), At(1, 1, -1), new Vector3D(0, 0, -1));
        }

        var material = new DiffuseMaterial(new SolidColorBrush(colour));
        return new GeometryModel3D(mesh, material) { BackMaterial = material };
    }

    private static void AddQuad(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d, Vector3D normal)
    {
        var i = mesh.Positions.Count;

        mesh.Positions.Add(a);
        mesh.Positions.Add(b);
        mesh.Positions.Add(c);
        mesh.Positions.Add(d);
        for (var k = 0; k < 4; k++) mesh.Normals.Add(normal);

        mesh.TriangleIndices.Add(i);
        mesh.TriangleIndices.Add(i + 1);
        mesh.TriangleIndices.Add(i + 2);
        mesh.TriangleIndices.Add(i);
        mesh.TriangleIndices.Add(i + 2);
        mesh.TriangleIndices.Add(i + 3);
    }

    private static Color ToWpf(ShipColor c) => Color.FromRgb(
        (byte)(Math.Clamp(c.R, 0f, 1f) * 255),
        (byte)(Math.Clamp(c.G, 0f, 1f) * 255),
        (byte)(Math.Clamp(c.B, 0f, 1f) * 255));
}
