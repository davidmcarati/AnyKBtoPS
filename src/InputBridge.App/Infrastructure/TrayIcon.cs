using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace InputBridge.App.Infrastructure;

/// <summary>System tray icon with a small menu. The icon is drawn at runtime (no binary assets).</summary>
internal sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _image;
    private readonly nint _hicon;

    public TrayIcon(Action show, Action toggleCapture, Action emergency, Action exit)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var body = new SolidBrush(Color.FromArgb(0x3D, 0x7B, 0xFD));
            using var path = new GraphicsPath();
            path.AddEllipse(2, 10, 12, 16);
            path.AddEllipse(18, 10, 12, 16);
            path.AddRectangle(new Rectangle(8, 8, 16, 12));
            g.FillPath(body, path);
            using var dots = new SolidBrush(Color.White);
            g.FillEllipse(dots, 6, 13, 4, 4);
            g.FillEllipse(dots, 22, 13, 4, 4);
        }

        _hicon = bitmap.GetHicon();
        _image = Icon.FromHandle(_hicon);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show AnyKBtoPS", null, (_, _) => show());
        menu.Items.Add("Toggle capture", null, (_, _) => toggleCapture());
        menu.Items.Add("Emergency release", null, (_, _) => emergency());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "AnyKBtoPS",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _icon.DoubleClick += (_, _) => show();
    }

    public void SetTooltip(string text) => _icon.Text = text.Length > 63 ? text[..63] : text;

    /// <summary>Windows notification next to the tray icon.</summary>
    public void ShowHint(string title, string text) => _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
        DestroyIcon(_hicon);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint handle);
}
