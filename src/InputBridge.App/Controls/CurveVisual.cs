using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InputBridge.Analog;

namespace InputBridge.App.Controls;

/// <summary>
/// Plots the full mouse response: curve + anti-deadzone + max deflection, with the live input
/// position and a saturation warning. For piecewise curves the points can be dragged
/// (custom editable curve); edits keep the curve monotonic.
/// </summary>
public sealed class CurveVisual : FrameworkElement
{
    private const double Pad = 32;
    private static readonly Typeface Face = new("Segoe UI");
    private static readonly Brush Grid = new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x3A));
    private static readonly Brush Axis = new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xB2));
    private static readonly Brush CurveBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7B, 0xFD));
    private static readonly Brush LiveBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24));
    private static readonly Brush BadBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x44, 0x52));

    private int _dragIndex = -1;

    public event EventHandler? SpecEdited;

    public CurveSpec? Spec { get; set; }

    public float AntiDeadzone { get; set; }

    public float MaxDeflection { get; set; } = 1;

    public float LiveInput { get; set; }

    public bool Saturated { get; set; }

    public void Refresh() => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 360 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 260 : availableSize.Height);

    protected override void OnRender(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var plot = PlotRect();
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x17, 0x1A, 0x20)), null, new Rect(0, 0, ActualWidth, ActualHeight));
        var gridPen = new Pen(Grid, 1);
        for (var i = 0; i <= 4; i++)
        {
            var x = plot.Left + (plot.Width * i / 4);
            var y = plot.Top + (plot.Height * i / 4);
            dc.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            dc.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
        }

        Label(dc, "mouse speed (relative to full deflection) →", new Point(plot.Left, plot.Bottom + 6), dpi);
        Label(dc, "stick", new Point(4, plot.Top - 2), dpi);

        ResponseCurve curve;
        try
        {
            curve = ResponseCurve.FromSpec(Spec);
        }
        catch (ArgumentException ex)
        {
            Label(dc, "Invalid curve: " + ex.Message, new Point(plot.Left + 8, plot.Top + 8), dpi, BadBrush);
            return;
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(ToScreen(plot, 0, 0), false, false);
            for (var i = 1; i <= 120; i++)
            {
                var x = i / 120f;
                g.LineTo(ToScreen(plot, x, Output(curve, x)), true, false);
            }
        }

        dc.DrawGeometry(null, new Pen(CurveBrush, 2.5), geometry);

        if (Spec?.Kind == CurveKind.Piecewise)
        {
            foreach (var p in Spec.Points)
            {
                dc.DrawEllipse(Brushes.White, new Pen(CurveBrush, 2), ToScreen(plot, p.X, p.Y), 5, 5);
            }
        }

        var live = Math.Clamp(LiveInput, 0f, 1f);
        if (live > 0)
        {
            var point = ToScreen(plot, live, Output(curve, live));
            dc.DrawLine(new Pen(LiveBrush, 1) { DashStyle = DashStyles.Dash }, new Point(point.X, plot.Bottom), point);
            dc.DrawEllipse(LiveBrush, null, point, 6, 6);
        }

        if (Saturated)
        {
            var badge = new Rect(plot.Right - 104, plot.Top + 6, 98, 22);
            dc.DrawRoundedRectangle(BadBrush, null, badge, 6, 6);
            Label(dc, "SATURATED", new Point(badge.Left + 14, badge.Top + 3), dpi, Brushes.White);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Spec?.Kind != CurveKind.Piecewise)
        {
            return;
        }

        var plot = PlotRect();
        var p = e.GetPosition(this);
        for (var i = 0; i < Spec.Points.Count; i++)
        {
            var sp = ToScreen(plot, Spec.Points[i].X, Spec.Points[i].Y);
            if ((sp - p).Length < 10)
            {
                _dragIndex = i;
                CaptureMouse();
                e.Handled = true;
                return;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragIndex < 0 || Spec is null)
        {
            return;
        }

        var plot = PlotRect();
        var p = e.GetPosition(this);
        var points = Spec.Points;
        var x = (float)Math.Clamp((p.X - plot.Left) / plot.Width, 0, 1);
        var y = (float)Math.Clamp((plot.Bottom - p.Y) / plot.Height, 0, 1);
        const float gap = 0.01f;
        var minX = _dragIndex > 0 ? points[_dragIndex - 1].X + gap : 0f;
        var maxX = _dragIndex < points.Count - 1 ? points[_dragIndex + 1].X - gap : 1f;
        var minY = _dragIndex > 0 ? points[_dragIndex - 1].Y : 0f;
        var maxY = _dragIndex < points.Count - 1 ? points[_dragIndex + 1].Y : 1f;
        points[_dragIndex] = new CurvePoint(
            MathF.Round(Math.Clamp(x, minX, Math.Max(minX, maxX)), 3),
            MathF.Round(Math.Clamp(y, minY, Math.Max(minY, maxY)), 3));
        InvalidateVisual();
        SpecEdited?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _dragIndex = -1;
        ReleaseMouseCapture();
    }

    private float Output(ResponseCurve curve, float x)
    {
        var shaped = curve.Evaluate(x);
        var adz = Math.Clamp(AntiDeadzone, 0f, 0.95f);
        var output = shaped > 0 ? adz + ((1 - adz) * shaped) : 0;
        return Math.Min(output, Math.Clamp(MaxDeflection, 0f, 1f));
    }

    private Rect PlotRect() => new(Pad, 14, Math.Max(ActualWidth - Pad - 12, 10), Math.Max(ActualHeight - 14 - Pad, 10));

    private static Point ToScreen(Rect plot, float x, float y) => new(plot.Left + (x * plot.Width), plot.Bottom - (y * plot.Height));

    private static void Label(DrawingContext dc, string text, Point at, double dpi, Brush? brush = null)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11, brush ?? Axis, dpi);
        dc.DrawText(ft, at);
    }
}
