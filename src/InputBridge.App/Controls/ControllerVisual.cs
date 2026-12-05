using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InputBridge.Core.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Controls;

/// <summary>
/// Live controller drawing in DualSense style (the console receives DualSense input; the button
/// layout is identical to the virtual DualShock 4). Buttons glow when pressed, sticks move, trigger
/// pressure fills L2/R2. Clicking a control raises <see cref="ActionClicked"/> (click-to-bind).
/// </summary>
public sealed class ControllerVisual : FrameworkElement
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(ControllerState), typeof(ControllerVisual),
        new FrameworkPropertyMetadata(ControllerState.Neutral, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
        nameof(Highlight), typeof(ControllerAction), typeof(ControllerVisual),
        new FrameworkPropertyMetadata(ControllerAction.None, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double W = 560;
    private const double H = 360;

    private static readonly Color AccentColor = Color.FromRgb(0x3D, 0x7B, 0xFD);
    private static readonly Brush Shell = Freeze(new LinearGradientBrush(
        new GradientStopCollection { new(Color.FromRgb(0xFA, 0xFB, 0xFD), 0), new(Color.FromRgb(0xE3, 0xE6, 0xEC), 0.55), new(Color.FromRgb(0xC4, 0xC9, 0xD3), 1) },
        90));
    private static readonly Brush CenterPlate = Freeze(new LinearGradientBrush(Color.FromRgb(0x23, 0x26, 0x2D), Color.FromRgb(0x10, 0x12, 0x16), 90));
    private static readonly Brush Touchpad = Freeze(new LinearGradientBrush(Color.FromRgb(0xF4, 0xF5, 0xF8), Color.FromRgb(0xDA, 0xDE, 0xE5), 90));
    private static readonly Brush ButtonDark = Freeze(new RadialGradientBrush(Color.FromRgb(0x3A, 0x3F, 0x4A), Color.FromRgb(0x1C, 0x1F, 0x26)));
    private static readonly Brush StickCap = Freeze(new RadialGradientBrush(Color.FromRgb(0x4A, 0x50, 0x5C), Color.FromRgb(0x17, 0x19, 0x1E)) { GradientOrigin = new Point(0.35, 0.3) });
    private static readonly Brush StickWell = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x0F)));
    private static readonly Brush TriggerBase = Freeze(new LinearGradientBrush(Color.FromRgb(0xE9, 0xEB, 0xF0), Color.FromRgb(0xB9, 0xBE, 0xC8), 90));
    private static readonly Brush Glow = Freeze(new RadialGradientBrush(Color.FromArgb(0xFF, 0x6E, 0x9E, 0xFF), AccentColor));
    private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(AccentColor));
    private static readonly Brush LightBar = Freeze(new LinearGradientBrush(Color.FromArgb(0x00, 0x3D, 0x7B, 0xFD), Color.FromArgb(0xFF, 0x5A, 0x9B, 0xFF), 90));
    private static readonly Brush LabelDark = Freeze(new SolidColorBrush(Color.FromRgb(0x5B, 0x62, 0x70)));
    private static readonly Brush LabelLight = Freeze(new SolidColorBrush(Color.FromRgb(0xD6, 0xDA, 0xE2)));
    private static readonly Pen ShellEdge = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xAE)), 1.2));
    private static readonly Pen DarkEdge = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x05, 0x06, 0x08)), 1));
    private static readonly Pen HighlightPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)), 3));
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Geometry Body = BuildBody();
    private static readonly Geometry Plate = BuildPlate();
    private static readonly Geometry Pad = BuildTouchpad();

    private readonly List<(ControllerAction Action, Rect Bounds)> _hit = [];
    private IReadOnlyDictionary<ControllerAction, string>? _keyLabels;

    private IReadOnlyList<string>? _comboLabels;

    /// <summary>Keys that press several buttons at once, drawn under the controller ("L3+R3: Caps").</summary>
    public IReadOnlyList<string>? ComboLabels
    {
        get => _comboLabels;
        set
        {
            _comboLabels = value;
            InvalidateVisual();
        }
    }

    /// <summary>Key names drawn next to each control (null = no labels).</summary>
    public IReadOnlyDictionary<ControllerAction, string>? KeyLabels
    {
        get => _keyLabels;
        set
        {
            _keyLabels = value;
            InvalidateVisual();
        }
    }

    public event EventHandler<ControllerAction>? ActionClicked;

    public event EventHandler<ControllerAction>? ActionDoubleClicked;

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
        var width = double.IsInfinity(availableSize.Width) ? W : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? width * H / W : availableSize.Height;
        return new Size(width, Math.Min(height, width * H / W));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var (scale, offset) = Transform();
        var p = e.GetPosition(this);
        var design = new Point((p.X - offset.X) / scale, (p.Y - offset.Y) / scale);
        for (var i = _hit.Count - 1; i >= 0; i--)
        {
            if (_hit[i].Bounds.Contains(design))
            {
                if (e.ClickCount >= 2)
                {
                    ActionDoubleClicked?.Invoke(this, _hit[i].Action);
                }
                else
                {
                    ActionClicked?.Invoke(this, _hit[i].Action);
                }

                e.Handled = true;
                return;
            }
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        _hit.Clear();
        var (scale, offset) = Transform();
        dc.PushTransform(new TranslateTransform(offset.X, offset.Y));
        dc.PushTransform(new ScaleTransform(scale, scale));
        var s = State;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Triggers and bumpers sit behind the body.
        Trigger(dc, ControllerAction.L2, new Rect(100, 0, 88, 44), s.LeftTrigger, "L2", dpi);
        Trigger(dc, ControllerAction.R2, new Rect(372, 0, 88, 44), s.RightTrigger, "R2", dpi);
        Bumper(dc, ControllerAction.L1, new Rect(92, 38, 104, 20), Has(s, ControllerButtons.L1), "L1", dpi);
        Bumper(dc, ControllerAction.R1, new Rect(364, 38, 104, 20), Has(s, ControllerButtons.R1), "R1", dpi);

        // Body, shadow, center plate, touchpad, light bar.
        dc.PushTransform(new TranslateTransform(0, 6));
        dc.DrawGeometry(Freeze(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0))), null, Body);
        dc.Pop();
        dc.DrawGeometry(Shell, ShellEdge, Body);
        dc.DrawGeometry(CenterPlate, DarkEdge, Plate);
        Area(ControllerAction.TouchpadClick, new Rect(190, 66, 180, 96));
        dc.DrawGeometry(Has(s, ControllerButtons.TouchpadClick) ? Glow : Touchpad, PenFor(ControllerAction.TouchpadClick, ShellEdge), Pad);
        dc.DrawRoundedRectangle(LightBar, null, new Rect(184, 70, 4, 86), 2, 2);
        dc.DrawRoundedRectangle(LightBar, null, new Rect(372, 70, 4, 86), 2, 2);

        // Create / Options.
        SmallPill(dc, ControllerAction.Share, new Rect(156, 76, 9, 22), Has(s, ControllerButtons.Share));
        SmallPill(dc, ControllerAction.Options, new Rect(395, 76, 9, 22), Has(s, ControllerButtons.Options));
        Text(dc, "create", new Point(160, 108), 9, LabelDark, dpi);
        Text(dc, "options", new Point(400, 108), 9, LabelDark, dpi);

        // D-pad.
        var d = s.DPad;
        DPadKey(dc, ControllerAction.DPadUp, new Point(122, 150), 0, d is DPadDirection.North or DPadDirection.NorthEast or DPadDirection.NorthWest);
        DPadKey(dc, ControllerAction.DPadRight, new Point(122, 150), 90, d is DPadDirection.East or DPadDirection.NorthEast or DPadDirection.SouthEast);
        DPadKey(dc, ControllerAction.DPadDown, new Point(122, 150), 180, d is DPadDirection.South or DPadDirection.SouthEast or DPadDirection.SouthWest);
        DPadKey(dc, ControllerAction.DPadLeft, new Point(122, 150), 270, d is DPadDirection.West or DPadDirection.NorthWest or DPadDirection.SouthWest);

        // Face buttons.
        FaceButton(dc, ControllerAction.Triangle, new Point(438, 118), Has(s, ControllerButtons.Triangle), Color.FromRgb(0x3C, 0xCB, 0x7F));
        FaceButton(dc, ControllerAction.Circle, new Point(470, 150), Has(s, ControllerButtons.Circle), Color.FromRgb(0xF0, 0x55, 0x60));
        FaceButton(dc, ControllerAction.Cross, new Point(438, 182), Has(s, ControllerButtons.Cross), Color.FromRgb(0x7A, 0xB0, 0xFF));
        FaceButton(dc, ControllerAction.Square, new Point(406, 150), Has(s, ControllerButtons.Square), Color.FromRgb(0xE4, 0x86, 0xDC));

        // Sticks, PS button, mute.
        Stick(dc, ControllerAction.L3, new Point(212, 222), s.LeftStick, Has(s, ControllerButtons.L3), "L3", dpi);
        Stick(dc, ControllerAction.R3, new Point(348, 222), s.RightStick, Has(s, ControllerButtons.R3), "R3", dpi);
        PsButton(dc, new Point(280, 232), Has(s, ControllerButtons.Ps), dpi);
        dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x37))), null, new Rect(270, 254, 20, 6), 3, 3);

        if (_keyLabels is { Count: > 0 } labels)
        {
            DrawKeyLabels(dc, labels, dpi);
        }

        if (_comboLabels is { Count: > 0 } combos)
        {
            for (var i = 0; i < combos.Count; i++)
            {
                DrawChip(dc, combos[i], new Point(280, 318 + (i * 22)), 0, dpi, ComboPen);
            }
        }

        dc.Pop();
        dc.Pop();
    }

    private static bool Has(in ControllerState s, ControllerButtons b) => (s.Buttons & b) != 0;

    private static T Freeze<T>(T f)
        where T : Freezable
    {
        f.Freeze();
        return f;
    }

    private static PathGeometry Mirror(string rightHalf)
    {
        var right = Geometry.Parse(rightHalf);
        var left = right.Clone();
        left.Transform = new MatrixTransform(-1, 0, 0, 1, W, 0);
        var union = new CombinedGeometry(GeometryCombineMode.Union, left, right);
        return union.GetFlattenedPathGeometry(0.15, ToleranceType.Absolute);
    }

    /// <summary>Right half of the body; the left half is its mirror image.</summary>
    private static Geometry BuildBody()
    {
        var g = Mirror(
            "M 276,60 L 372,58 C 420,54 458,58 482,82 C 506,106 520,150 532,206 " +
            "C 542,256 548,300 530,326 C 512,350 470,352 446,330 C 426,312 410,284 392,268 " +
            "C 372,252 330,246 276,246 Z");
        g.Freeze();
        return g;
    }

    private static Geometry BuildPlate()
    {
        var g = Mirror(
            "M 276,150 L 372,150 C 388,168 396,196 398,224 C 400,248 392,262 382,268 " +
            "C 360,256 326,250 276,250 Z");
        g.Freeze();
        return g;
    }

    private static Geometry BuildTouchpad()
    {
        var g = Geometry.Parse("M 196,66 L 364,66 C 368,66 370,70 370,74 L 366,150 C 365,158 360,162 352,162 L 208,162 C 200,162 195,158 194,150 L 190,74 C 190,70 192,66 196,66 Z");
        g.Freeze();
        return g;
    }

    private (double Scale, Point Offset) Transform()
    {
        var scale = Math.Min(ActualWidth / W, ActualHeight / H);
        if (scale <= 0 || double.IsNaN(scale))
        {
            scale = 1;
        }

        return (scale, new Point((ActualWidth - (W * scale)) / 2, (ActualHeight - (H * scale)) / 2));
    }

    private Pen PenFor(ControllerAction action, Pen normal) => Highlight == action ? HighlightPen : normal;

    private void Area(ControllerAction action, Rect bounds) => _hit.Add((action, bounds));

    private void Trigger(DrawingContext dc, ControllerAction action, Rect r, float value, string label, double dpi)
    {
        Area(action, r);
        var shape = new RectangleGeometry(r, 14, 14);
        dc.DrawGeometry(TriggerBase, PenFor(action, ShellEdge), shape);
        if (value > 0)
        {
            dc.PushClip(shape);
            var fill = new Rect(r.X, r.Bottom - (r.Height * value), r.Width, r.Height * value);
            dc.DrawRectangle(Glow, null, fill);
            dc.Pop();
        }

        Text(dc, $"{label} {value * 100:0}%", new Point(r.X + (r.Width / 2), r.Y + 17), 11, value > 0.55f ? Brushes.White : LabelDark, dpi);
    }

    private void Bumper(DrawingContext dc, ControllerAction action, Rect r, bool pressed, string label, double dpi)
    {
        Area(action, r);
        dc.DrawRoundedRectangle(pressed ? Glow : ButtonDark, PenFor(action, DarkEdge), r, 9, 9);
        Text(dc, label, new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2)), 10, LabelLight, dpi);
    }

    private void SmallPill(DrawingContext dc, ControllerAction action, Rect r, bool pressed)
    {
        Area(action, new Rect(r.X - 6, r.Y - 4, r.Width + 12, r.Height + 8));
        dc.DrawRoundedRectangle(pressed ? Glow : ButtonDark, PenFor(action, DarkEdge), r, 4, 4);
    }

    private void DPadKey(DrawingContext dc, ControllerAction action, Point center, double angle, bool pressed)
    {
        // An arrow-ish key pointing outwards, drawn for "up" and rotated.
        var key = Geometry.Parse("M -11,-44 L 11,-44 C 14,-44 15,-42 15,-39 L 15,-20 L 0,-8 L -15,-20 L -15,-39 C -15,-42 -14,-44 -11,-44 Z").Clone();
        var transform = new TransformGroup();
        transform.Children.Add(new RotateTransform(angle));
        transform.Children.Add(new TranslateTransform(center.X, center.Y));
        key.Transform = transform;
        Area(action, key.Bounds);
        dc.DrawGeometry(pressed ? Glow : ButtonDark, PenFor(action, DarkEdge), key);
        var arrow = Geometry.Parse("M -5,-30 L 5,-30 L 0,-37 Z").Clone();
        arrow.Transform = transform;
        dc.DrawGeometry(pressed ? Brushes.White : LabelDark, null, arrow);
    }

    private void FaceButton(DrawingContext dc, ControllerAction action, Point c, bool pressed, Color symbol)
    {
        const double r = 16;
        Area(action, new Rect(c.X - r, c.Y - r, r * 2, r * 2));
        dc.DrawEllipse(pressed ? Glow : ButtonDark, PenFor(action, DarkEdge), c, r, r);
        var pen = new Pen(new SolidColorBrush(pressed ? Colors.White : symbol), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        switch (action)
        {
            case ControllerAction.Triangle:
                var tri = new StreamGeometry();
                using (var g = tri.Open())
                {
                    g.BeginFigure(new Point(c.X, c.Y - 7.5), false, true);
                    g.LineTo(new Point(c.X + 7.5, c.Y + 5.5), true, false);
                    g.LineTo(new Point(c.X - 7.5, c.Y + 5.5), true, false);
                }

                dc.DrawGeometry(null, pen, tri);
                break;
            case ControllerAction.Circle:
                dc.DrawEllipse(null, pen, c, 7, 7);
                break;
            case ControllerAction.Cross:
                dc.DrawLine(pen, new Point(c.X - 6.5, c.Y - 6.5), new Point(c.X + 6.5, c.Y + 6.5));
                dc.DrawLine(pen, new Point(c.X + 6.5, c.Y - 6.5), new Point(c.X - 6.5, c.Y + 6.5));
                break;
            default:
                dc.DrawRectangle(null, pen, new Rect(c.X - 6.5, c.Y - 6.5, 13, 13));
                break;
        }
    }

    private void Stick(DrawingContext dc, ControllerAction click, Point c, StickPosition p, bool pressed, string label, double dpi)
    {
        const double well = 33;
        const double travel = 15;
        Area(click, new Rect(c.X - well, c.Y - well, well * 2, well * 2));
        dc.DrawEllipse(StickWell, PenFor(click, DarkEdge), c, well, well);
        var ring = new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x30, 0x38))), 1);
        ring.Freeze();
        dc.DrawEllipse(null, ring, c, travel, travel);
        var knob = new Point(c.X + (p.X * travel), c.Y - (p.Y * travel));
        var active = p.Magnitude > 0.01f;
        dc.DrawEllipse(pressed ? Glow : StickCap, active ? new Pen(AccentBrush, 2.5) : DarkEdge, knob, 22, 22);
        dc.DrawEllipse(null, ring, knob, 16, 16);
        Text(dc, label, knob, 10, LabelLight, dpi);
    }

    private void PsButton(DrawingContext dc, Point c, bool pressed, double dpi)
    {
        Area(ControllerAction.Ps, new Rect(c.X - 12, c.Y - 12, 24, 24));
        dc.DrawEllipse(pressed ? Glow : ButtonDark, PenFor(ControllerAction.Ps, DarkEdge), c, 11, 11);
        Text(dc, "PS", c, 9, LabelLight, dpi);
    }

// Where each key label goes: anchor point and horizontal alignment (-1 right-aligned, 0 centered, 1 left-aligned).
    private static readonly Dictionary<ControllerAction, (Point Anchor, int Align)> LabelSpots = new()
    {
        [ControllerAction.L2] = (new Point(94, 22), -1),
        [ControllerAction.R2] = (new Point(466, 22), 1),
        [ControllerAction.L1] = (new Point(86, 48), -1),
        [ControllerAction.R1] = (new Point(474, 48), 1),
        [ControllerAction.Share] = (new Point(150, 70), -1),
        [ControllerAction.Options] = (new Point(410, 70), 1),
        [ControllerAction.DPadUp] = (new Point(122, 96), 0),
        [ControllerAction.DPadDown] = (new Point(122, 204), 0),
        [ControllerAction.DPadLeft] = (new Point(74, 150), -1),
        [ControllerAction.DPadRight] = (new Point(168, 150), 1),
        [ControllerAction.Triangle] = (new Point(438, 92), 0),
        [ControllerAction.Circle] = (new Point(490, 150), 1),
        [ControllerAction.Cross] = (new Point(438, 208), 0),
        [ControllerAction.Square] = (new Point(386, 150), -1),
        [ControllerAction.TouchpadClick] = (new Point(280, 140), 0),
        [ControllerAction.L3] = (new Point(212, 266), 0),
        [ControllerAction.R3] = (new Point(348, 266), 0),
        [ControllerAction.LeftStickUp] = (new Point(212, 288), 0),
        [ControllerAction.RightStickUp] = (new Point(348, 288), 0),
        [ControllerAction.Ps] = (new Point(280, 284), 0),
    };

    private static readonly Brush ChipBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xF0, 0x1A, 0x1E, 0x27)));
    private static readonly Pen ChipPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x7B, 0xFD)), 1));

    private static void DrawKeyLabels(DrawingContext dc, IReadOnlyDictionary<ControllerAction, string> labels, double dpi)
    {
        foreach (var (action, text) in labels)
        {
            if (string.IsNullOrEmpty(text) || !LabelSpots.TryGetValue(action, out var spot))
            {
                continue;
            }

            DrawChip(dc, text, spot.Anchor, spot.Align, dpi, ChipPen);
        }
    }

    private static readonly Pen ComboPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)), 1.2));

    private static void DrawChip(DrawingContext dc, string text, Point anchor, int align, double dpi, Pen border)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, Brushes.White, dpi);
        var width = ft.Width + 10;
        var height = ft.Height + 4;
        var x = align switch
        {
            < 0 => anchor.X - width,
            > 0 => anchor.X,
            _ => anchor.X - (width / 2),
        };
        var rect = new Rect(x, anchor.Y - (height / 2), width, height);
        dc.DrawRoundedRectangle(ChipBrush, border, rect, 5, 5);
        dc.DrawText(ft, new Point(rect.X + 5, rect.Y + 2));
    }

    private static void Text(DrawingContext dc, string text, Point center, double size, Brush brush, double dpi)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush, dpi);
        dc.DrawText(ft, new Point(center.X - (ft.Width / 2), center.Y - (ft.Height / 2)));
    }
}
