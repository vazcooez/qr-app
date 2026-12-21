using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace CodeSnap;

/// <summary>
/// Full-screen overlay over every monitor showing a frozen screenshot. The user drags a rectangle;
/// the selected part is returned. Esc or right-click cancels.
/// </summary>
internal sealed class RegionCaptureForm : Form
{
    private const int WM_DPICHANGED = 0x02E0;

    private readonly Bitmap _screen;
    private readonly Bitmap _dimmed;
    private readonly Rectangle _virtual;
    private Point _start;
    private Point _current;
    private bool _dragging;

    /// <summary>The selected region, set when the dialog returns OK.</summary>
    public Bitmap? Selection { get; private set; }

    private RegionCaptureForm(Bitmap screen, Rectangle virtualScreen)
    {
        _screen = screen;
        _virtual = virtualScreen;
        _dimmed = MakeDimmed(screen);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        Text = "CodeSnap - select a region";
        Bounds = virtualScreen;
    }

    /// <summary>Freezes all screens and lets the user drag a region. Returns null if cancelled.</summary>
    public static Bitmap? SelectRegion()
    {
        var vs = SystemInformation.VirtualScreen;
        var screen = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb);
        screen.SetResolution(96, 96);
        using (var g = Graphics.FromImage(screen))
            g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);

        using var form = new RegionCaptureForm(screen, vs);
        return form.ShowDialog() == DialogResult.OK ? form.Selection : null;
    }

    private static Bitmap MakeDimmed(Bitmap src)
    {
        var dim = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        dim.SetResolution(96, 96);
        using var g = Graphics.FromImage(dim);
        var r = new Rectangle(0, 0, src.Width, src.Height);
        g.DrawImage(src, r, r, GraphicsUnit.Pixel);
        using var shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0));
        g.FillRectangle(shade, r);
        return dim;
    }

    private Rectangle SelectionRect => Rectangle.FromLTRB(
        Math.Min(_start.X, _current.X), Math.Min(_start.Y, _current.Y),
        Math.Max(_start.X, _current.X), Math.Max(_start.Y, _current.Y));

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Re-apply in case Windows moved or resized the window while showing it.
        Bounds = _virtual;
        Activate();
    }

    protected override void WndProc(ref Message m)
    {
        // The overlay spans monitors with different scaling; never let Windows rescale it.
        if (m.Msg == WM_DPICHANGED) return;
        base.WndProc(ref m);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { /* everything is painted in OnPaint */ }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var all = new Rectangle(0, 0, _screen.Width, _screen.Height);
        g.DrawImage(_dimmed, all, all, GraphicsUnit.Pixel);

        if (_dragging)
        {
            var sel = SelectionRect;
            if (sel.Width > 0 && sel.Height > 0)
            {
                g.DrawImage(_screen, sel, sel, GraphicsUnit.Pixel);
                using var pen = new Pen(Color.FromArgb(0, 174, 255), 2) { Alignment = PenAlignment.Outset };
                g.DrawRectangle(pen, sel);
                DrawLabel(g, $"{sel.Width} × {sel.Height}", new Point(sel.Left, sel.Top - 26 < 0 ? sel.Bottom + 4 : sel.Top - 26));
            }
        }
        else
        {
            // Instructions centred at the top of the primary monitor.
            var primary = Screen.PrimaryScreen?.Bounds ?? _virtual;
            const string hint = "Drag to select the code  ·  Esc or right-click to cancel";
            var size = TextRenderer.MeasureText(hint, Font);
            DrawLabel(g, hint, new Point(primary.Left - _virtual.Left + (primary.Width - size.Width) / 2, primary.Top - _virtual.Top + 24));
        }
    }

    private void DrawLabel(Graphics g, string text, Point at)
    {
        var size = TextRenderer.MeasureText(text, Font);
        var box = new Rectangle(at.X, at.Y, size.Width + 12, size.Height + 8);
        using var bg = new SolidBrush(Color.FromArgb(210, 20, 20, 20));
        g.FillRectangle(bg, box);
        TextRenderer.DrawText(g, text, Font, box, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right)
        {
            if (_dragging) { _dragging = false; Invalidate(); }
            else { DialogResult = DialogResult.Cancel; }
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        _start = _current = e.Location;
        _dragging = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        var before = SelectionRect;
        _current = new Point(Math.Clamp(e.X, 0, _screen.Width), Math.Clamp(e.Y, 0, _screen.Height));
        // Repaint only around the old and new rectangles, labels included.
        var dirty = Rectangle.Union(before, SelectionRect);
        dirty.Inflate(8, 40);
        Invalidate(dirty);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_dragging) return;
        _dragging = false;
        var sel = SelectionRect;
        if (sel.Width < 4 || sel.Height < 4)
        {
            // A click without a drag: keep waiting for a real selection.
            Invalidate();
            return;
        }
        var crop = new Bitmap(sel.Width, sel.Height, PixelFormat.Format32bppArgb);
        crop.SetResolution(96, 96);
        using (var g = Graphics.FromImage(crop))
            g.DrawImage(_screen, new Rectangle(0, 0, sel.Width, sel.Height), sel, GraphicsUnit.Pixel);
        Selection = crop;
        DialogResult = DialogResult.OK;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _screen.Dispose();
            _dimmed.Dispose();
        }
        base.Dispose(disposing);
    }
}
