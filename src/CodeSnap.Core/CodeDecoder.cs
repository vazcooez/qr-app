using ZXing;
using ZXing.Common;

namespace CodeSnap.Core;

/// <summary>A point in image pixel coordinates.</summary>
public readonly record struct CodePoint(float X, float Y);

/// <summary>One code found in an image.</summary>
/// <param name="Format">Human-readable symbology name, e.g. "QR Code", "PDF417", "Code 128".</param>
/// <param name="Text">The decoded content.</param>
/// <param name="Points">Corner/finder points in the source image's pixel coordinates (may be empty).</param>
public sealed record DecodedCode(string Format, string Text, IReadOnlyList<CodePoint> Points)
{
    /// <summary>Set when the code is the PDF417 of a US/Canadian driver's license or ID card.</summary>
    public IdDocument? Id { get; init; }

    /// <summary>"PDF417", or "PDF417 · Virginia Driver's License" for an ID document.</summary>
    public string Description => Id == null ? Format : $"{Format} · {Id.Title}";

    public bool IsLink =>
        Uri.TryCreate(Text.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

/// <summary>
/// Finds and decodes QR codes, PDF417 and 1D barcodes (plus Data Matrix and Aztec) in a 32-bit BGRA image.
/// </summary>
public static class CodeDecoder
{
    private static readonly IList<BarcodeFormat> Formats = new List<BarcodeFormat>
    {
        BarcodeFormat.QR_CODE,
        BarcodeFormat.PDF_417,
        BarcodeFormat.DATA_MATRIX,
        BarcodeFormat.AZTEC,
        BarcodeFormat.CODE_128,
        BarcodeFormat.CODE_39,
        BarcodeFormat.CODE_93,
        BarcodeFormat.CODABAR,
        BarcodeFormat.EAN_13,
        BarcodeFormat.EAN_8,
        BarcodeFormat.UPC_A,
        BarcodeFormat.UPC_E,
        BarcodeFormat.ITF,
        BarcodeFormat.RSS_14,
        BarcodeFormat.RSS_EXPANDED,
    };

    /// <summary>
    /// Decodes every code it can find. <paramref name="bgra"/> holds <paramref name="height"/> rows of
    /// <paramref name="stride"/> bytes, 4 bytes per pixel in B, G, R, A order.
    /// </summary>
    public static IReadOnlyList<DecodedCode> Decode(byte[] bgra, int width, int height, int stride = 0)
    {
        if (width <= 0 || height <= 0) return Array.Empty<DecodedCode>();
        if (stride == 0) stride = width * 4;
        if (bgra.Length < stride * (height - 1) + width * 4)
            throw new ArgumentException("Pixel buffer is smaller than width x height.", nameof(bgra));

        var gray = ToGray(bgra, width, height, stride);

        // 1. Normal pass.
        var found = Run(gray, width, height, scale: 1, global: false);
        if (found.Count > 0) return found;

        // 2. A different binarizer copes better with low contrast or uneven backgrounds.
        found = Run(gray, width, height, scale: 1, global: true);
        if (found.Count > 0) return found;

        // 3. Small screen captures: codes with 1-2 px modules decode far better when enlarged.
        int maxSide = Math.Max(width, height);
        int factor = maxSide < 400 ? 4 : maxSide < 1000 ? 2 : 1;
        if (factor > 1)
        {
            var big = Upscale(gray, width, height, factor);
            found = Run(big, width * factor, height * factor, scale: factor, global: false);
        }
        return found;
    }

    private static List<DecodedCode> Run(byte[] gray, int width, int height, int scale, bool global)
    {
        var source = new PlanarYUVLuminanceSource(gray, width, height, 0, 0, width, height, false);
        var reader = global
            ? new BarcodeReaderGeneric(null, ls => new GlobalHistogramBinarizer(ls), null)
            : new BarcodeReaderGeneric();
        reader.AutoRotate = true;
        reader.Options = new DecodingOptions
        {
            TryHarder = true,
            TryInverted = true,
            PossibleFormats = Formats,
        };

        var results = new List<Result>();
        var multiple = reader.DecodeMultiple(source);
        if (multiple != null) results.AddRange(multiple);
        if (results.Count == 0)
        {
            var single = reader.Decode(source);
            if (single != null) results.Add(single);
        }

        var list = new List<DecodedCode>();
        var seen = new HashSet<(BarcodeFormat, string)>();
        foreach (var r in results)
        {
            if (r.Text is null || !seen.Add((r.BarcodeFormat, r.Text))) continue;
            var points = (r.ResultPoints ?? Array.Empty<ResultPoint>())
                .Where(p => p != null)
                .Select(p => new CodePoint(p.X / scale, p.Y / scale))
                .ToList();
            list.Add(new DecodedCode(FormatName(r.BarcodeFormat), r.Text, points)
            {
                Id = r.BarcodeFormat == BarcodeFormat.PDF_417 ? AamvaParser.TryParse(r.Text) : null,
            });
        }

        // Reading order: top to bottom, then left to right.
        return list
            .OrderBy(c => c.Points.Count > 0 ? c.Points.Min(p => p.Y) : 0)
            .ThenBy(c => c.Points.Count > 0 ? c.Points.Min(p => p.X) : 0)
            .ToList();
    }

    private static byte[] ToGray(byte[] bgra, int width, int height, int stride)
    {
        var gray = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            int row = y * stride;
            int o = y * width;
            for (int x = 0; x < width; x++)
            {
                int i = row + x * 4;
                int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2], a = bgra[i + 3];
                int lum = (r * 77 + g * 150 + b * 29) >> 8;
                // Transparent pixels are treated as white (PNG codes on transparent backgrounds).
                gray[o + x] = (byte)((lum * a + 255 * (255 - a)) / 255);
            }
        }
        return gray;
    }

    private static byte[] Upscale(byte[] gray, int width, int height, int f)
    {
        int w2 = width * f;
        var big = new byte[w2 * height * f];
        for (int y = 0; y < height * f; y++)
        {
            int src = (y / f) * width;
            int dst = y * w2;
            for (int x = 0; x < w2; x++) big[dst + x] = gray[src + x / f];
        }
        return big;
    }

    public static string FormatName(BarcodeFormat format) => format switch
    {
        BarcodeFormat.QR_CODE => "QR Code",
        BarcodeFormat.PDF_417 => "PDF417",
        BarcodeFormat.DATA_MATRIX => "Data Matrix",
        BarcodeFormat.AZTEC => "Aztec",
        BarcodeFormat.CODE_128 => "Code 128",
        BarcodeFormat.CODE_39 => "Code 39",
        BarcodeFormat.CODE_93 => "Code 93",
        BarcodeFormat.CODABAR => "Codabar",
        BarcodeFormat.EAN_13 => "EAN-13",
        BarcodeFormat.EAN_8 => "EAN-8",
        BarcodeFormat.UPC_A => "UPC-A",
        BarcodeFormat.UPC_E => "UPC-E",
        BarcodeFormat.ITF => "ITF",
        BarcodeFormat.RSS_14 => "GS1 DataBar",
        BarcodeFormat.RSS_EXPANDED => "GS1 DataBar Expanded",
        _ => format.ToString(),
    };
}
