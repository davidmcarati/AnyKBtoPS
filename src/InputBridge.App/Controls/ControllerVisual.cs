using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InputBridge.Core.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Controls;

/// <summary>
/// Live DualShock 4 drawing: buttons light up, sticks move, trigger bars fill. Clicking a control
/// raises <see cref="ActionClicked"/> (click-to-bind in the controller editor).
/// </summary>
public sealed class ControllerVisual : FrameworkElement
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(ControllerState), typeof(ControllerVisual),
        new FrameworkPropertyMetadata(ControllerState.Neutral, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
        nameof(Highlight), typeof(ControllerAction), typeof(ControllerVisual),
        new FrameworkPropertyMetadata(ControllerAction.None, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double DesignWidth = 520;
    private const double DesignHeight = 330;

    private static readonly Brush BodyBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x2B, 0x30, 0x3B), Color.FromRgb(0x1D, 0x21, 0x29), 90));
    private static readonly Brush Idle = Frozen(new SolidColorBrush(Color.FromRgb(0x33, 0x39, 0x46)));
    private static readonly Brush IdleStrong = Frozen(new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x31)));
    private static readonly Brush Lit = Frozen(new SolidColorBrush(Color.FromRgb(0x3D, 0x7B, 0xFD)));
    private static readonly Brush HighlightBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xC8, 0xCE, 0xDA)));
    private static readonly Pen Outline = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x44, 0x4B, 0x5A)), 1.2));
    private static readonly Pen HighlightPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)), 2.5));
    private static readonly Typeface Face = new("Segoe UI");

    private readonly List<(ControllerAction Action, Rect Bounds)> _hitAreas = [];

    public event EventHandler<ControllerAction>? ActionClicked;

    public ControllerState State
    {
        get => (ControllerState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public ControllerAction Highlight
    {
        get => (ControllerAction)GetValue(HighlightProperty);
        set => SetValue(HighlightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? DesignWidth : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? width * DesignHeight / DesignWidth : availableSize.Height;
        return new Size(width, Math.Min(height, width * DesignHeight / DesignWidth));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var (scale, offset) = Transform();
        var p = e.GetPosition(this);
        var design = new Point((p.X - offset.X) / scale, (p.Y - offset.Y) / scale);
        foreach (var (action, bounds) in _hitAreas)
        {
            if (bounds.Contains(design))
            {
                ActionClicked?.Invoke(this, action);
                e.Handled = true;
                return;
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        _hitAreas.Clear();
        var (scale, offset) = Transform();
        dc.PushTransform(new TranslateTransform(offset.X, offset.Y));
        dc.PushTransform(new ScaleTransform(scale, scale));

        var s = State;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Triggers.
        TriggerBar(dc, ControllerAction.L2, new Rect(70, 6, 110, 18), s.LeftTrigger, "L2", dpi);
        TriggerBar(dc, ControllerAction.R2, new Rect(340, 6, 110, 18), s.RightTrigger, "R2", dpi);

        // Shoulders.
        Pill(dc, ControllerAction.L1, new Rect(70, 32, 110, 16), Has(s, ControllerButtons.L1), "L1", dpi);
        Pill(dc, ControllerAction.R1, new Rect(340, 32, 110, 16), Has(s, ControllerButtons.R1), "R1", dpi);

        // Body with grips.
        var body = new CombinedGeometry(
            GeometryCombineMode.Union,
            new RectangleGeometry(new Rect(40, 56, 440, 170), 56, 56),
            new CombinedGeometry(
                GeometryCombineMode.Union,
                new EllipseGeometry(new Point(112, 238), 74, 78),
                new EllipseGeometry(new Point(408, 238), 74, 78)));
        dc.DrawGeometry(BodyBrush, Outline, body);

        // Touchpad, Share, Options, PS.
        var touch = new Rect(185, 62, 150, 82);
        Area(ControllerAction.TouchpadClick, touch);
        dc.DrawRoundedRectangle(Has(s, ControllerButtons.TouchpadClick) ? Lit : IdleStrong, PenFor(ControllerAction.TouchpadClick), touch, 10, 10);
        Text(dc, "touchpad", new Point(260, 103), 11, dpi);
        Pill(dc, ControllerAction.Share, new Rect(150, 70, 22, 12), Has(s, ControllerButtons.Share), string.Empty, dpi);
        Pill(dc, ControllerAction.Options, new Rect(348, 70, 22, 12), Has(s, ControllerButtons.Options), string.Empty, dpi);
        Text(dc, "share", new Point(161, 92), 9, dpi);
        Text(dc, "options", new Point(359, 92), 9, dpi);
        Circle(dc, ControllerAction.Ps, new Point(260, 196), 11, Has(s, ControllerButtons.Ps));
        Text(dc, "PS", new Point(260, 196), 9, dpi);

        // D-pad.
        var d = s.DPad;
        DPadArm(dc, ControllerAction.DPadUp, new Rect(103, 104, 24, 26), d is DPadDirection.North or DPadDirection.NorthEast or DPadDirection.NorthWest);
        DPadArm(dc, ControllerAction.DPadDown, new Rect(103, 150, 24, 26), d is DPadDirection.South or DPadDirection.SouthEast or DPadDirection.SouthWest);
        DPadArm(dc, ControllerAction.DPadLeft, new Rect(77, 128, 26, 24), d is DPadDirection.West or DPadDirection.NorthWest or DPadDirection.SouthWest);
        DPadArm(dc, ControllerAction.DPadRight, new Rect(127, 128, 26, 24), d is DPadDirection.East or DPadDirection.NorthEast or DPadDirection.SouthEast);

        // Face buttons.
        FaceButton(dc, ControllerAction.Triangle, new Point(405, 108), Has(s, ControllerButtons.Triangle), Color.FromRgb(0x3C, 0xCB, 0x7F));
        FaceButton(dc, ControllerAction.Circle, new Point(437, 140), Has(s, ControllerButtons.Circle), Color.FromRgb(0xF0, 0x44, 0x52));
        FaceButton(dc, ControllerAction.Cross, new Point(405, 172), Has(s, ControllerButtons.Cross), Color.FromRgb(0x6F, 0xA8, 0xFF));
        FaceButton(dc, ControllerAction.Square, new Point(373, 140), Has(s, ControllerButtons.Square), Color.FromRgb(0xE0, 0x7B, 0xD8));

        // Sticks.
        Stick(dc, ControllerAction.L3, new Point(190, 206), s.LeftStick, Has(s, ControllerButtons.L3), "L3", dpi);
        Stick(dc, ControllerAction.R3, new Point(330, 206), s.RightStick, Has(s, ControllerButtons.R3), "R3", dpi);

        dc.Pop();
        dc.Pop();
    }

    private static bool Has(in ControllerState s, ControllerButtons b) => (s.Buttons & b) != 0;

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private (double Scale, Point Offset) Transform()
    {
        var scale = Math.Min(ActualWidth / DesignWidth, ActualHeight / DesignHeight);
        if (scale <= 0 || double.IsNaN(scale))
        {
            scale = 1;
        }

        return (scale, new Point((ActualWidth - (DesignWidth * scale)) / 2, (ActualHeight - (DesignHeight * scale)) / 2));
    }

    private Pen PenFor(ControllerAction action) => Highlight == action ? HighlightPen : Outline;

    private void Area(ControllerAction action, Rect bounds) => _hitAreas.Add((action, bounds));

    private void TriggerBar(DrawingContext dc, ControllerAction action, Rect r, float value, string label, double dpi)
    {
        Area(action, r);
        dc.DrawRoundedRectangle(IdleStrong, PenFor(action), r, 6, 6);
        if (value > 0)
        {
            dc.DrawRoundedRectangle(Lit, null, new Rect(r.X, r.Y, Math.Max(r.Width * value, 6), r.Height), 6, 6);
        }

        Text(dc, $"{label}  {value * 100:0}%", new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2)), 11, dpi);
    }

    private void Pill(DrawingContext dc, ControllerAction action, Rect r, bool pressed, string label, double dpi)
    {
        Area(action, r);
        dc.DrawRoundedRectangle(pressed ? Lit : Idle, PenFor(action), r, r.Height / 2, r.Height / 2);
        if (label.Length > 0)
        {
            Text(dc, label, new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2)), 11, dpi);
        }
    }

    private void Circle(DrawingContext dc, ControllerAction action, Point c, double radius, bool pressed)
    {
        Area(action, new Rect(c.X - radius, c.Y - radius, radius * 2, radius * 2));
        dc.DrawEllipse(pressed ? Lit : Idle, PenFor(action), c, radius, radius);
    }

    private void DPadArm(DrawingContext dc, ControllerAction action, Rect r, bool pressed)
    {
        Area(action, r);
        dc.DrawRoundedRectangle(pressed ? Lit : Idle, PenFor(action), r, 4, 4);
    }

    private void FaceButton(DrawingContext dc, ControllerAction action, Point c, bool pressed, Color symbol)
    {
        const double r = 15;
        Area(action, new Rect(c.X - r, c.Y - r, r * 2, r * 2));
        dc.DrawEllipse(pressed ? Lit : IdleStrong, PenFor(action), c, r, r);
        var pen = new Pen(new SolidColorBrush(pressed ? Colors.White : symbol), 2);
        pen.Freeze();
        switch (action)
        {
            case ControllerAction.Triangle:
                var tri = new StreamGeometry();
                using (var g = tri.Open())
                {
                    g.BeginFigure(new Point(c.X, c.Y - 7), false, true);
                    g.LineTo(new Point(c.X + 7, c.Y + 5), true, false);
                    g.LineTo(new Point(c.X - 7, c.Y + 5), true, false);
                }

                dc.DrawGeometry(null, pen, tri);
                break;
            case ControllerAction.Circle:
                dc.DrawEllipse(null, pen, c, 6.5, 6.5);
                break;
            case ControllerAction.Cross:
                dc.DrawLine(pen, new Point(c.X - 6, c.Y - 6), new Point(c.X + 6, c.Y + 6));
                dc.DrawLine(pen, new Point(c.X + 6, c.Y - 6), new Point(c.X - 6, c.Y + 6));
                break;
            default:
                dc.DrawRectangle(null, pen, new Rect(c.X - 6, c.Y - 6, 12, 12));
                break;
        }
    }

    private void Stick(DrawingContext dc, ControllerAction click, Point c, StickPosition p, bool pressed, string label, double dpi)
    {
        const double baseRadius = 32;
        Area(click, new Rect(c.X - baseRadius, c.Y - baseRadius, baseRadius * 2, baseRadius * 2));
        dc.DrawEllipse(IdleStrong, PenFor(click), c, baseRadius, baseRadius);
        var cross = new Pen(Idle, 1);
        cross.Freeze();
        dc.DrawLine(cross, new Point(c.X - baseRadius + 6, c.Y), new Point(c.X + baseRadius - 6, c.Y));
        dc.DrawLine(cross, new Point(c.X, c.Y - baseRadius + 6), new Point(c.X, c.Y + baseRadius - 6));
        var knob = new Point(c.X + (p.X * (baseRadius - 12)), c.Y - (p.Y * (baseRadius - 12)));
        dc.DrawEllipse(pressed ? Lit : (p.Magnitude > 0.01f ? HighlightBrush : Idle), Outline, knob, 13, 13);
        Text(dc, label, knob, 9, dpi);
    }

    private static void Text(DrawingContext dc, string text, Point center, double size, double dpi)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, TextBrush, dpi);
        dc.DrawText(ft, new Point(center.X - (ft.Width / 2), center.Y - (ft.Height / 2)));
    }
}
