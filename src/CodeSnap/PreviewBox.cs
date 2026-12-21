using System.Drawing.Drawing2D;
using CodeSnap.Core;

namespace CodeSnap;

/// <summary>Shows the image fitted to the panel, with a numbered box over every code found.</summary>
internal sealed class PreviewBox : Control
{
    private Image? _image;
    private IReadOnlyList<DecodedCode> _codes = Array.Empty<DecodedCode>();
    private int _selected = -1;

    public event EventHandler<int>? CodeClicked;

    public string Placeholder { get; set; } = "";

    public PreviewBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Color.FromArgb(243, 244, 246);
    }

    public Image? Image
    {
        get => _image;
        set { _image = value; _codes = Array.Empty<DecodedCode>(); _selected = -1; Invalidate(); }
    }

    public void SetCodes(IReadOnlyList<DecodedCode> codes)
    {
        _codes = codes;
        Invalidate();
    }

    public int Selected
    {
        get => _selected;
        set { _selected = value; Invalidate(); }
    }

    private (RectangleF Dest, float Scale) ComputeLayout()
    {
        if (_image == null) return (RectangleF.Empty, 0);
        const int pad = 12;
        float availW = Math.Max(1, ClientSize.Width - pad * 2);
        float availH = Math.Max(1, ClientSize.Height - pad * 2);
        // Fit to the panel; enlarge small captures, but not beyond 4x.
        float scale = Math.Min(4f, Math.Min(availW / _image.Width, availH / _image.Height));
        float w = _image.Width * scale, h = _image.Height * scale;
        return (new RectangleF((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h), scale);
    }

    private RectangleF CodeBox(DecodedCode code, RectangleF dest, float scale)
    {
        if (code.Points.Count == 0) return RectangleF.Empty;
        float minX = code.Points.Min(p => p.X), maxX = code.Points.Max(p => p.X);
        float minY = code.Points.Min(p => p.Y), maxY = code.Points.Max(p => p.Y);
        var r = RectangleF.FromLTRB(dest.X + minX * scale, dest.Y + minY * scale, dest.X + maxX * scale, dest.Y + maxY * scale);
        // 1D barcodes report two points on one scan line: give the box some height.
        if (r.Height < 16) r.Inflate(0, (16 - r.Height) / 2);
        // QR finder points sit at module centres: grow the box to cover the whole symbol.
        r.Inflate(Math.Max(6, r.Width * 0.12f), Math.Max(6, r.Height * 0.12f));
        r.Intersect(dest);
        return r;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);

        if (_image == null)
        {
            TextRenderer.DrawText(g, Placeholder, Font, ClientRectangle, Color.FromArgb(107, 114, 128),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        var (dest, scale) = ComputeLayout();
        g.InterpolationMode = scale > 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_image, dest, new RectangleF(0, 0, _image.Width, _image.Height), GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using (var border = new Pen(Color.FromArgb(209, 213, 219)))
            g.DrawRectangle(border, dest.X - 1, dest.Y - 1, dest.Width + 1, dest.Height + 1);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < _codes.Count; i++)
        {
            var box = CodeBox(_codes[i], dest, scale);
            if (box.IsEmpty) continue;
            bool sel = i == _selected;
            var color = sel ? Color.FromArgb(234, 88, 12) : Color.FromArgb(22, 163, 74);
            using var fill = new SolidBrush(Color.FromArgb(sel ? 50 : 30, color));
            using var pen = new Pen(color, sel ? 3 : 2);
            g.FillRectangle(fill, box);
            g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);

            var label = (i + 1).ToString();
            var size = TextRenderer.MeasureText(label, Font);
            var badge = new Rectangle((int)box.X, (int)box.Y, Math.Max(size.Width + 6, 20), size.Height + 4);
            using var bb = new SolidBrush(color);
            g.FillRectangle(bb, badge);
            TextRenderer.DrawText(g, label, Font, badge, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_image == null) return;
        var (dest, scale) = ComputeLayout();
        for (int i = 0; i < _codes.Count; i++)
        {
            if (CodeBox(_codes[i], dest, scale).Contains(e.Location))
            {
                CodeClicked?.Invoke(this, i);
                return;
            }
        }
    }
}
