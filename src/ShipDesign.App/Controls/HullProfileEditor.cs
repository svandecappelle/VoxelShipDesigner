using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ShipDesign.Core.Procedural;

namespace ShipDesign.App.Controls;

/// <summary>
/// Draws a <see cref="HullProfile"/> as the outline it produces, and lets its control points be
/// dragged.
///
/// The curve is shown mirrored about the axis rather than as a graph of half-widths, because what
/// is being decided is a hull's plan or profile and not a function: someone aiming for a pinched
/// waist is looking for the waist, which a half-curve only implies. The axis is the ship's
/// centreline in the plan view and its mid-line in the side view.
///
/// Which end is which is left to the panel around it. A pair of labels inside the frame is where
/// the first version put them, and at the height this sits at they land on the hull: the outline
/// reaches the padding at full width, which is exactly where the stern label was.
///
/// Points move vertically only. That is a property of the profile -- its stations are evenly spaced
/// -- and it is also what makes the control safe to drag quickly: there is no ordering to violate,
/// no point to drop on top of another, and no drag that has to be refused halfway through.
/// </summary>
public sealed class HullProfileEditor : FrameworkElement
{
    /// <summary>The curve being edited. Two-way by default: this control exists to write it.</summary>
    public static readonly DependencyProperty ProfileProperty = DependencyProperty.Register(
        nameof(Profile), typeof(HullProfile), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// A second curve drawn behind the editable one and not touched by the pointer.
    ///
    /// The hollow needs it. Drawn on its own, an inner edge is a curve with nothing to be inner
    /// *to* -- the one thing you need to see is how much material is left between it and the hull,
    /// and that is a comparison the eye can only make if both are in the same box.
    /// </summary>
    public static readonly DependencyProperty ReferenceProperty = DependencyProperty.Register(
        nameof(Reference), typeof(HullProfile), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background), typeof(Brush), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(Frozen(0xFF, 0x0A, 0x1E, 0x30), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(Frozen(0xFF, 0x7F, 0xD4, 0xE8), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(Frozen(0x2E, 0x7F, 0xD4, 0xE8), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Colour of the point under the pointer or being dragged. Amber everywhere else in
    /// the application means "this is the thing you are acting on"; it means the same here.</summary>
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(HullProfileEditor),
        new FrameworkPropertyMetadata(Frozen(0xFF, 0xF2, 0xA6, 0x5C), FrameworkPropertyMetadataOptions.AffectsRender));

    public HullProfile? Profile
    {
        get => (HullProfile?)GetValue(ProfileProperty);
        set => SetValue(ProfileProperty, value);
    }

    public HullProfile? Reference
    {
        get => (HullProfile?)GetValue(ReferenceProperty);
        set => SetValue(ReferenceProperty, value);
    }

    public Brush Background { get => (Brush)GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    /// <summary>Room for a point to sit at 0 or at 1 without being clipped by the frame, and for
    /// the pointer to reach it.</summary>
    private const double PaddingX = 12;
    private const double PaddingY = 10;

    /// <summary>Half-side of a control point's square. The grab radius is a multiple of this: a
    /// point that has to be hit exactly is a point that gets missed.</summary>
    private const double PointHalf = 3.5;

    /// <summary>Points along the outline. The curve is a spline through nine stations, so this is
    /// about ten samples a span -- past that the extra vertices land in the same pixel.</summary>
    private const int Samples = 96;

    private int _activeStation = -1;
    private bool _dragging;

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        // Drawn first and over the whole control, so the frame is also what makes the empty parts
        // of it hit-testable -- a click a few pixels off a point still lands here.
        dc.DrawRectangle(Background, new Pen(Faded(Stroke, 0.35), 1), new Rect(0.5, 0.5, width - 1, height - 1));

        var profile = Profile;
        if (profile is null) return;

        var mid = height / 2;
        var halfSpan = Math.Max(1, height / 2 - PaddingY);
        var left = PaddingX;
        var span = Math.Max(1, width - 2 * PaddingX);

        var axisPen = new Pen(Faded(Stroke, 0.3), 1) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) };
        dc.DrawLine(axisPen, new Point(left, mid), new Point(left + span, mid));

        // Behind everything, and unfilled: it is there to be measured against, not to be read as a
        // shape in its own right.
        if (Reference is { } reference)
            dc.DrawGeometry(null, new Pen(Faded(Stroke, 0.34), 1), Outline(reference, left, span, mid, halfSpan));

        dc.DrawGeometry(Fill, new Pen(Stroke, 1.4), Outline(profile, left, span, mid, halfSpan));

        // Handles on the upper edge only. Both edges are the same number and dragging either would
        // work, but two handles a station reads as two things to set.
        var count = profile.Stations.Count;
        for (var i = 0; i < count; i++)
        {
            var x = left + i / (double)(count - 1) * span;
            var y = mid - profile.Stations[i] * halfSpan;
            var active = i == _activeStation;

            dc.DrawRectangle(active ? Accent : Background, new Pen(active ? Accent : Stroke, 1.4),
                new Rect(x - PointHalf, y - PointHalf, PointHalf * 2, PointHalf * 2));
        }

    }

    /// <summary>The curve as a closed figure: out along the top edge, back along its mirror. One
    /// figure and not two curves, so what gets filled is the hull rather than the space above it.</summary>
    private static StreamGeometry Outline(HullProfile profile, double left, double span, double mid, double halfSpan)
    {
        var outline = new StreamGeometry();

        using (var ctx = outline.Open())
        {
            ctx.BeginFigure(new Point(left, mid - profile.At(0f) * halfSpan), isFilled: true, isClosed: true);

            for (var i = 1; i <= Samples; i++)
            {
                var u = i / (float)Samples;
                ctx.LineTo(new Point(left + u * span, mid - profile.At(u) * halfSpan), true, false);
            }

            for (var i = Samples; i >= 0; i--)
            {
                var u = i / (float)Samples;
                ctx.LineTo(new Point(left + u * span, mid + profile.At(u) * halfSpan), true, false);
            }
        }

        outline.Freeze();
        return outline;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Profile is null) return;

        var position = e.GetPosition(this);
        _dragging = true;
        _activeStation = NearestStation(position.X);
        CaptureMouse();
        MoveStation(position.Y);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Profile is null) return;

        var position = e.GetPosition(this);

        if (_dragging)
        {
            MoveStation(position.Y);
            return;
        }

        // Highlight only what is actually within reach, so the control says whether a click will
        // grab a point before the click is made.
        var nearest = NearestStation(position.X);
        var hovered = Math.Abs(position.X - StationX(nearest)) <= PointHalf * 3 ? nearest : -1;
        if (hovered == _activeStation) return;

        _activeStation = hovered;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_dragging) return;

        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_dragging || _activeStation < 0) return;

        _activeStation = -1;
        InvalidateVisual();
    }

    private void MoveStation(double y)
    {
        var profile = Profile;
        if (profile is null || _activeStation < 0) return;

        var halfSpan = Math.Max(1, ActualHeight / 2 - PaddingY);
        var moved = profile.With(_activeStation, (float)((ActualHeight / 2 - y) / halfSpan));

        // Compared before assigning: a drag that stays inside one pixel would otherwise write an
        // identical profile several times a second, and every write restarts the rebuild timer --
        // so holding the mouse still on a grabbed point would keep the ship from ever regenerating.
        if (Math.Abs(moved.Stations[_activeStation] - profile.Stations[_activeStation]) < 1e-4f) return;

        Profile = moved;
    }

    private int NearestStation(double x)
    {
        var count = Profile?.Stations.Count ?? 0;
        if (count < 2) return -1;

        var span = Math.Max(1, ActualWidth - 2 * PaddingX);
        return Math.Clamp((int)Math.Round((x - PaddingX) / span * (count - 1)), 0, count - 1);
    }

    private double StationX(int station)
    {
        var count = Profile?.Stations.Count ?? 0;
        if (count < 2 || station < 0) return double.NegativeInfinity;

        return PaddingX + station / (double)(count - 1) * Math.Max(1, ActualWidth - 2 * PaddingX);
    }

    private static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush Faded(Brush brush, double opacity)
    {
        if (brush is not SolidColorBrush solid) return brush;

        var faded = new SolidColorBrush(solid.Color) { Opacity = opacity };
        faded.Freeze();
        return faded;
    }
}
