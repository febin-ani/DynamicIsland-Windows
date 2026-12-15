using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DynamicIsland.UI;

/// <summary>
/// Freezes a screenshot of every monitor and shows a magnifier loupe under the cursor.
/// Click to pick, Esc or right-click to cancel. Works in physical pixels (process is Per-Monitor V2).
/// </summary>
internal sealed class EyedropperOverlay : Form
{
    private const int GridCells = 11;   // odd, so there is a centre pixel
    private const int CellSize = 12;
    private const int WM_DPICHANGED = 0x02E0;

    private readonly Bitmap _shot;
    private readonly Rectangle _virtual;
    private readonly Action<Color?> _done;
    private Point _cursor;
    private bool _finished;

    public EyedropperOverlay(Action<Color?> done)
    {
        _done = done;
        _virtual = SystemInformation.VirtualScreen;
        _shot = new Bitmap(_virtual.Width, _virtual.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(_shot))
            g.CopyFromScreen(_virtual.Location, Point.Empty, _virtual.Size, CopyPixelOperation.SourceCopy);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        DoubleBuffered = true;
        Bounds = _virtual;
        _cursor = PointToClient(Cursor.Position);
    }

    protected override void WndProc(ref Message m)
    {
        // The overlay spans monitors with different DPIs; never let Windows rescale it.
        if (m.Msg == WM_DPICHANGED) return;
        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = _virtual;
        Activate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var old = LoupeBounds(_cursor);
        _cursor = e.Location;
        Invalidate(Rectangle.Inflate(old, 4, 4));
        Invalidate(Rectangle.Inflate(LoupeBounds(_cursor), 4, 4));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Finish(PixelAt(e.Location));
        else Finish(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Finish(null);
        else if (e.KeyCode is Keys.Enter or Keys.Space) Finish(PixelAt(_cursor));
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Finish(null);
    }

    private void Finish(Color? color)
    {
        if (_finished) return;
        _finished = true;
        Close();
        _done(color);
    }

    private Color PixelAt(Point p)
    {
        int x = Math.Clamp(p.X, 0, _shot.Width - 1);
        int y = Math.Clamp(p.Y, 0, _shot.Height - 1);
        return _shot.GetPixel(x, y);
    }

    private Rectangle LoupeBounds(Point c)
    {
        int size = GridCells * CellSize;
        int x = c.X + 24, y = c.Y + 24;
        // Flip to the other side near the right/bottom edges of the monitor under the cursor.
        var screen = Screen.FromPoint(new Point(c.X + _virtual.X, c.Y + _virtual.Y)).Bounds;
        screen.Offset(-_virtual.X, -_virtual.Y);
        if (x + size > screen.Right) x = c.X - 24 - size;
        if (y + size + 30 > screen.Bottom) y = c.Y - 24 - size - 30;
        return new Rectangle(x, y, size, size + 30);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImage(_shot, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);

        var box = LoupeBounds(_cursor);
        var grid = new Rectangle(box.X, box.Y, box.Width, box.Width);
        int half = GridCells / 2;

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var src = new Rectangle(_cursor.X - half, _cursor.Y - half, GridCells, GridCells);
        using (var clip = Rounded(grid, 14))
        {
            g.SetClip(clip);
            g.FillRectangle(Brushes.Black, grid);
            g.DrawImage(_shot, grid, src, GraphicsUnit.Pixel);
            g.ResetClip();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var rim = new Pen(Color.FromArgb(220, 255, 255, 255), 2f);
            g.DrawPath(rim, clip);
        }

        g.SmoothingMode = SmoothingMode.None;
        var centre = new Rectangle(grid.X + half * CellSize, grid.Y + half * CellSize, CellSize, CellSize);
        g.DrawRectangle(Pens.White, centre);
        g.DrawRectangle(Pens.Black, Rectangle.Inflate(centre, 1, 1));

        var color = PixelAt(_cursor);
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        var label = new Rectangle(box.X, grid.Bottom + 6, box.Width, 24);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Rounded(label, 12))
        using (var bg = new SolidBrush(Color.FromArgb(235, 0, 0, 0)))
            g.FillPath(bg, path);
        using (var swatch = new SolidBrush(color))
            g.FillEllipse(swatch, label.X + 8, label.Y + 6, 12, 12);
        using var font = new Font("Segoe UI Semibold", 9f, GraphicsUnit.Point);
        TextRenderer.DrawText(g, hex, font, new Rectangle(label.X + 24, label.Y, label.Width - 28, label.Height),
            Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _shot.Dispose();
        base.Dispose(disposing);
    }
}
