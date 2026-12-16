using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DynamicIsland.Services;

namespace DynamicIsland.UI;

internal enum MagnifierMode { Lens, Fullscreen }

/// <summary>
/// Two magnifiers:
///  - Lens: a live, click-through loupe that follows the cursor, with the rest of the desktop dimmed.
///  - Fullscreen: a frozen snapshot of the monitor under the cursor, zoomed and panned with the mouse
///    (presentation zoom). A live fullscreen zoom would need UIAccess to route clicks correctly.
/// </summary>
internal sealed class MagnifierController : IDisposable
{
    public static readonly int[] Steps = { 125, 150, 200, 300, 400, 500 };

    private LensOverlay? _lens;
    private DimOverlay? _dim;
    private ZoomOverlay? _zoom;

    public MagnifierMode Mode { get; private set; } = MagnifierMode.Lens;
    public int Percent { get; private set; } = 200;
    public bool IsActive => _lens != null || _zoom != null;
    public bool IsFullscreenActive => _zoom != null;

    /// <summary>Raised on the UI thread whenever the mode, zoom, or active state changes.</summary>
    public event Action? Changed;

    /// <summary>Called right before the fullscreen snapshot so the host can hide itself from it.</summary>
    public Func<IDisposable>? HideHostForSnapshot { get; set; }

    public void Toggle(MagnifierMode mode)
    {
        if (IsActive && Mode == mode) Stop();
        else Start(mode);
    }

    public void SwitchMode() => Start(Mode == MagnifierMode.Lens ? MagnifierMode.Fullscreen : MagnifierMode.Lens);

    public void Start(MagnifierMode mode)
    {
        CloseOverlays();
        Mode = mode;
        try
        {
            if (mode == MagnifierMode.Lens)
            {
                _dim = new DimOverlay();
                _dim.Show();
                _lens = new LensOverlay(Percent / 100f);
                _lens.Show();
            }
            else
            {
                using (HideHostForSnapshot?.Invoke())
                    _zoom = new ZoomOverlay(this, Percent / 100f);
                _zoom.FormClosed += (_, _) => { if (_zoom != null) { _zoom = null; Changed?.Invoke(); } };
                _zoom.Show();
                _zoom.Activate();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Magnifier failed to start", ex);
            CloseOverlays();
        }
        Changed?.Invoke();
    }

    public bool CanZoomIn => Percent < Steps[^1];
    public bool CanZoomOut => Percent > Steps[0];

    public void ZoomIn()
    {
        if (!IsActive) { Start(Mode); return; }
        SetPercent(Steps.FirstOrDefault(s => s > Percent, Steps[^1]));
    }

    public void ZoomOut()
    {
        if (!IsActive) return;
        var lower = Steps.Where(s => s < Percent).ToArray();
        if (lower.Length == 0) Stop();
        else SetPercent(lower[^1]);
    }

    private void SetPercent(int percent)
    {
        Percent = percent;
        _lens?.SetZoom(percent / 100f);
        _zoom?.SetZoom(percent / 100f);
        Changed?.Invoke();
    }

    public void Stop()
    {
        if (!IsActive) return;
        CloseOverlays();
        Changed?.Invoke();
    }

    private void CloseOverlays()
    {
        var zoom = _zoom;
        _zoom = null; // cleared first so FormClosed doesn't raise a second Changed
        zoom?.Close();
        _lens?.Close();
        _lens = null;
        _dim?.Close();
        _dim = null;
    }

    public void Dispose() => CloseOverlays();
}

internal static class MagNative
{
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WM_DPICHANGED = 0x02E0;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll")]
    public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromPoint(Point pt, uint flags);

    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    public static extern int DwmFlush();

    public static double ScaleAt(Point p)
    {
        var mon = MonitorFromPoint(p, 2 /* MONITOR_DEFAULTTONEAREST */);
        return GetDpiForMonitor(mon, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Click-through black veil over every monitor, hidden from screen capture.</summary>
internal sealed class DimOverlay : Form
{
    public DimOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        Bounds = SystemInformation.VirtualScreen;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= MagNative.WS_EX_LAYERED | MagNative.WS_EX_TRANSPARENT | MagNative.WS_EX_TOOLWINDOW |
                          MagNative.WS_EX_TOPMOST | MagNative.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        MagNative.SetLayeredWindowAttributes(Handle, 0, 115, 2 /* LWA_ALPHA, ~45% */);
        MagNative.SetWindowDisplayAffinity(Handle, MagNative.WDA_EXCLUDEFROMCAPTURE);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == MagNative.WM_DPICHANGED) return;
        base.WndProc(ref m);
    }
}

/// <summary>Live loupe that follows the cursor. Click-through and invisible to its own capture.</summary>
internal sealed class LensOverlay : Form
{
    private const int BaseWidth = 560, BaseHeight = 360;
    private static readonly Color Accent = Color.FromArgb(255, 10, 132, 255);

    private readonly Timer _timer = new() { Interval = 15 };
    private float _zoom;
    private Bitmap? _capture;
    private Graphics? _captureGraphics;
    private Point _cursorInLens;
    private double _scale = -1;

    public LensOverlay(float zoom)
    {
        _zoom = zoom;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = Color.Black;
        _timer.Tick += (_, _) => Tick();
        Tick();
        _timer.Start();
    }

    public void SetZoom(float zoom)
    {
        _zoom = zoom;
        Tick();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= MagNative.WS_EX_LAYERED | MagNative.WS_EX_TRANSPARENT | MagNative.WS_EX_TOOLWINDOW |
                          MagNative.WS_EX_TOPMOST | MagNative.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        MagNative.SetLayeredWindowAttributes(Handle, 0, 255, 2);
        // Without this the lens would capture itself: a mirror inside a mirror.
        MagNative.SetWindowDisplayAffinity(Handle, MagNative.WDA_EXCLUDEFROMCAPTURE);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == MagNative.WM_DPICHANGED) return; // size is managed in Tick()
        base.WndProc(ref m);
    }

    private void Tick()
    {
        var p = Cursor.Position;
        var screen = Screen.FromPoint(p).Bounds;

        double scale = MagNative.ScaleAt(p);
        int w = (int)(BaseWidth * scale), h = (int)(BaseHeight * scale);
        w = Math.Min(w, screen.Width); h = Math.Min(h, screen.Height);
        if (scale != _scale || Width != w || Height != h)
        {
            _scale = scale;
            Size = new Size(w, h);
            using var path = MagNative.Rounded(new RectangleF(0, 0, w, h), (float)(18 * scale));
            Region = new Region(path);
        }

        int x = Math.Clamp(p.X - w / 2, screen.Left, screen.Right - w);
        int y = Math.Clamp(p.Y - h / 2, screen.Top, screen.Bottom - h);
        Interop.Native.SetWindowPos(Handle, Interop.Native.HWND_TOPMOST, x, y, 0, 0,
            Interop.Native.SWP_NOSIZE | Interop.Native.SWP_NOACTIVATE);

        // Source area: the lens size divided by zoom, centred on the cursor, kept on the monitor.
        int cw = (int)Math.Ceiling(w / _zoom), ch = (int)Math.Ceiling(h / _zoom);
        if (_capture == null || _capture.Width != cw || _capture.Height != ch)
        {
            _captureGraphics?.Dispose();
            _capture?.Dispose();
            _capture = new Bitmap(cw, ch, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            _captureGraphics = Graphics.FromImage(_capture);
        }
        int sx = Math.Clamp(p.X - cw / 2, screen.Left, Math.Max(screen.Left, screen.Right - cw));
        int sy = Math.Clamp(p.Y - ch / 2, screen.Top, Math.Max(screen.Top, screen.Bottom - ch));
        try
        {
            _captureGraphics!.CopyFromScreen(sx, sy, 0, 0, new Size(cw, ch), CopyPixelOperation.SourceCopy);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Secure desktop (UAC prompt, lock screen): keep the last frame.
        }
        _cursorInLens = new Point((int)((p.X - sx) * _zoom), (int)((p.Y - sy) * _zoom));
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_capture == null) return;

        g.InterpolationMode = _zoom >= 3 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_capture, new Rectangle(0, 0, (int)(_capture.Width * _zoom), (int)(_capture.Height * _zoom)));

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        float s = (float)_scale;

        // Reticle at the real cursor position (the system cursor itself is not in the capture).
        using (var hair = new Pen(Color.FromArgb(90, Accent), 1.2f * s))
        {
            g.DrawLine(hair, 0, _cursorInLens.Y, Width, _cursorInLens.Y);
            g.DrawLine(hair, _cursorInLens.X, 0, _cursorInLens.X, Height);
        }
        using (var dot = new SolidBrush(Accent))
        using (var dotRim = new Pen(Color.White, 1.5f * s))
        {
            float r = 4.5f * s;
            g.FillEllipse(dot, _cursorInLens.X - r, _cursorInLens.Y - r, r * 2, r * 2);
            g.DrawEllipse(dotRim, _cursorInLens.X - r, _cursorInLens.Y - r, r * 2, r * 2);
        }

        // Rim: accent outside, thin white inside, so it reads on any background.
        using (var outer = MagNative.Rounded(new RectangleF(1.5f * s, 1.5f * s, Width - 3 * s, Height - 3 * s), 17 * s))
        using (var accent = new Pen(Accent, 3f * s))
            g.DrawPath(accent, outer);
        using (var inner = MagNative.Rounded(new RectangleF(4 * s, 4 * s, Width - 8 * s, Height - 8 * s), 14 * s))
        using (var white = new Pen(Color.FromArgb(200, 255, 255, 255), 1f * s))
            g.DrawPath(white, inner);

        // Zoom badge.
        string label = $"{Math.Round(_zoom * 100)}%";
        using var font = new Font("Segoe UI Semibold", 12f * s, GraphicsUnit.Pixel);
        var size = TextRenderer.MeasureText(label, font);
        var badge = new RectangleF(Width - size.Width - 26 * s, 12 * s, size.Width + 14 * s, 22 * s);
        using (var pill = MagNative.Rounded(badge, 11 * s))
        using (var bg = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
            g.FillPath(bg, pill);
        TextRenderer.DrawText(g, label, font, Rectangle.Round(badge), Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _captureGraphics?.Dispose();
            _capture?.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// Presentation zoom: a frozen snapshot of the monitor under the cursor, panned by moving the mouse.
/// Wheel zooms, Esc or right-click exits.
/// </summary>
internal sealed class ZoomOverlay : Form
{
    private readonly MagnifierController _owner;
    private readonly Bitmap _shot;
    private readonly Timer _timer = new() { Interval = 15 };
    private float _zoom, _shownZoom;
    private float _srcX, _srcY;
    private bool _first = true;

    public ZoomOverlay(MagnifierController owner, float zoom)
    {
        _owner = owner;
        _zoom = _shownZoom = zoom;
        var bounds = Screen.FromPoint(Cursor.Position).Bounds;

        _shot = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(_shot))
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = Color.Black;
        Bounds = bounds;

        _timer.Tick += (_, _) => Pan();
        _timer.Start();
    }

    public void SetZoom(float zoom) => _zoom = zoom;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == MagNative.WM_DPICHANGED) return;
        base.WndProc(ref m);
    }

    private void Pan()
    {
        // Ease the zoom level, then put the point under the cursor at the same relative spot on screen.
        _shownZoom += (_zoom - _shownZoom) * 0.25f;
        if (Math.Abs(_zoom - _shownZoom) < 0.002f) _shownZoom = _zoom;

        var p = PointToClient(Cursor.Position);
        float fx = Math.Clamp(p.X / (float)Width, 0, 1);
        float fy = Math.Clamp(p.Y / (float)Height, 0, 1);
        float viewW = Width / _shownZoom, viewH = Height / _shownZoom;
        float tx = fx * (Width - viewW), ty = fy * (Height - viewH);

        if (_first) { _srcX = tx; _srcY = ty; _first = false; }
        float nx = _srcX + (tx - _srcX) * 0.35f, ny = _srcY + (ty - _srcY) * 0.35f;
        if (Math.Abs(nx - _srcX) > 0.05f || Math.Abs(ny - _srcY) > 0.05f || _shownZoom != _zoom)
        {
            _srcX = nx; _srcY = ny;
            Invalidate();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        float viewW = Width / _shownZoom, viewH = Height / _shownZoom;
        g.DrawImage(_shot, new Rectangle(0, 0, Width, Height), _srcX, _srcY, viewW, viewH, GraphicsUnit.Pixel);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e.Delta > 0) _owner.ZoomIn();
        else _owner.ZoomOut();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) _owner.Stop();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Escape: _owner.Stop(); break;
            case Keys.Add or Keys.Oemplus or Keys.Up: _owner.ZoomIn(); break;
            case Keys.Subtract or Keys.OemMinus or Keys.Down: _owner.ZoomOut(); break;
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        // Switching away (Alt+Tab, Win key) ends the zoom rather than leaving a frozen screen behind.
        // Focus moving to our own island (its zoom buttons) is not switching away: take focus back instead.
        BeginInvoke(new Action(() =>
        {
            MagNative.GetWindowThreadProcessId(MagNative.GetForegroundWindow(), out uint pid);
            if (pid == (uint)Environment.ProcessId) Activate();
            else _owner.Stop();
        }));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _shot.Dispose();
        }
        base.Dispose(disposing);
    }
}
