using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CodeSnap.Core;

namespace CodeSnap;

/// <summary>Loads images from files and the clipboard, and runs the decoder on them.</summary>
internal static class ImageInput
{
    public static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico", ".jfif"];

    public const string OpenFilter =
        "Images|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.tif;*.tiff;*.ico|All files|*.*";

    public static bool IsImageFile(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads every page of an image file (multi-page TIFFs have several). The file is read into memory,
    /// so it is not locked afterwards.
    /// </summary>
    public static List<Bitmap> LoadPages(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var ms = new MemoryStream(bytes);
        using var img = Image.FromStream(ms);
        var pages = new List<Bitmap>();
        int count = 1;
        try { count = img.GetFrameCount(FrameDimension.Page); } catch { /* not a paged format */ }
        for (int i = 0; i < count; i++)
        {
            if (count > 1) img.SelectActiveFrame(FrameDimension.Page, i);
            pages.Add(ToArgb(img));
        }
        return pages;
    }

    /// <summary>
    /// Gets a picture from the clipboard: an image (screenshot, "Copy image" in a browser), or an image
    /// file copied in Explorer. Returns null with a reason when there is nothing usable.
    /// </summary>
    public static Bitmap? FromClipboard(out string? sourceName, out string? problem)
    {
        sourceName = null;
        problem = null;
        try
        {
            if (Clipboard.ContainsImage())
            {
                using var img = Clipboard.GetImage();
                if (img != null) return ToArgb(img);
            }
            // Browsers often put PNG bytes on the clipboard under a "PNG" format.
            if (Clipboard.GetData("PNG") is MemoryStream png)
            {
                using var img = Image.FromStream(png);
                return ToArgb(img);
            }
            if (Clipboard.ContainsFileDropList())
            {
                foreach (var f in Clipboard.GetFileDropList())
                {
                    if (f != null && IsImageFile(f) && File.Exists(f))
                    {
                        sourceName = f;
                        return LoadPages(f)[0];
                    }
                }
                problem = "The copied file is not an image.";
                return null;
            }
            problem = Clipboard.ContainsText()
                ? "The clipboard holds text, not an image. Copy a picture or a screenshot first."
                : "The clipboard has no image. Copy a picture or a screenshot first.";
            return null;
        }
        catch (Exception ex) when (ex is ExternalException or ArgumentException or OutOfMemoryException)
        {
            problem = "Could not read the clipboard image: " + ex.Message;
            return null;
        }
    }

    /// <summary>Copies any image into a new 32-bit ARGB bitmap (also drops the DPI metadata).</summary>
    public static Bitmap ToArgb(Image img)
    {
        var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
        bmp.SetResolution(96, 96);
        using var g = Graphics.FromImage(bmp);
        g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
        return bmp;
    }

    /// <summary>Reads the pixels of a bitmap. Must run on the thread that owns the bitmap.</summary>
    public static (byte[] Pixels, int Width, int Height, int Stride) GetPixels(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            var buffer = new byte[stride * bmp.Height];
            if (data.Stride > 0)
            {
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
            }
            else
            {
                // Bottom-up bitmap: copy row by row.
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, buffer, y * stride, stride);
            }
            return (buffer, bmp.Width, bmp.Height, stride);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    public static Task<IReadOnlyList<DecodedCode>> DecodeAsync(Bitmap bmp)
    {
        var (px, w, h, stride) = GetPixels(bmp);
        return Task.Run(() => CodeDecoder.Decode(px, w, h, stride));
    }
}
