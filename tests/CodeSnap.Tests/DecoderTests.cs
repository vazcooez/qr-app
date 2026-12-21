using CodeSnap.Core;
using ZXing;
using ZXing.Common;
using ZXing.Rendering;

namespace CodeSnap.Tests;

public class DecoderTests
{
    private sealed record Img(byte[] Px, int W, int H);

    private static Img Render(BarcodeFormat format, string text, int width, int height, int margin = 10)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = format,
            Options = new EncodingOptions { Width = width, Height = height, Margin = margin, PureBarcode = true },
        };
        var data = writer.Write(text);
        return new Img(data.Pixels, data.Width, data.Height);
    }

    /// <summary>Places images side by side on a white canvas.</summary>
    private static Img Compose(int gap, params Img[] parts)
    {
        int w = parts.Sum(p => p.W) + gap * (parts.Length + 1);
        int h = parts.Max(p => p.H) + gap * 2;
        var px = Enumerable.Repeat((byte)255, w * h * 4).ToArray();
        int x0 = gap;
        foreach (var p in parts)
        {
            for (int y = 0; y < p.H; y++)
                Buffer.BlockCopy(p.Px, y * p.W * 4, px, ((y + gap) * w + x0) * 4, p.W * 4);
            x0 += p.W + gap;
        }
        return new Img(px, w, h);
    }

    private static IReadOnlyList<DecodedCode> Decode(Img i) => CodeDecoder.Decode(i.Px, i.W, i.H);

    [Theory]
    [InlineData(BarcodeFormat.QR_CODE, "https://example.com/hello?x=1", 300, 300, "QR Code")]
    [InlineData(BarcodeFormat.PDF_417, "DL ID 12345678 DOE JOHN 1990-01-01", 600, 200, "PDF417")]
    [InlineData(BarcodeFormat.CODE_128, "ABC-12345-xyz", 400, 120, "Code 128")]
    [InlineData(BarcodeFormat.CODE_39, "CODE39TEST", 500, 120, "Code 39")]
    [InlineData(BarcodeFormat.EAN_13, "5901234123457", 400, 150, "EAN-13")]
    [InlineData(BarcodeFormat.UPC_A, "036000291452", 400, 150, "UPC-A")]
    [InlineData(BarcodeFormat.DATA_MATRIX, "Data matrix payload", 200, 200, "Data Matrix")]
    [InlineData(BarcodeFormat.AZTEC, "Aztec payload", 200, 200, "Aztec")]
    public void Decodes_each_symbology(BarcodeFormat format, string text, int w, int h, string name)
    {
        var codes = Decode(Render(format, text, w, h));
        var code = Assert.Single(codes);
        Assert.Equal(name, code.Format);
        Assert.Equal(text, code.Text);
        Assert.NotEmpty(code.Points);
    }

    [Fact]
    public void Decodes_unicode_qr()
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new ZXing.QrCode.QrCodeEncodingOptions { Width = 300, Height = 300, CharacterSet = "UTF-8" },
        };
        var d = writer.Write("你好, мир, こんにちは");
        var codes = Decode(new Img(d.Pixels, d.Width, d.Height));
        Assert.Equal("你好, мир, こんにちは", Assert.Single(codes).Text);
    }

    [Fact]
    public void Finds_several_codes_in_one_image()
    {
        var img = Compose(40,
            Render(BarcodeFormat.QR_CODE, "first", 200, 200),
            Render(BarcodeFormat.CODE_128, "SECOND-128", 360, 120),
            Render(BarcodeFormat.QR_CODE, "third", 200, 200));
        var texts = Decode(img).Select(c => c.Text).ToHashSet();
        Assert.Contains("first", texts);
        Assert.Contains("SECOND-128", texts);
        Assert.Contains("third", texts);
    }

    [Fact]
    public void Decodes_tiny_screen_capture_by_upscaling()
    {
        // ~1 px per module, as when a small QR code on screen is captured.
        var img = Compose(4, Render(BarcodeFormat.QR_CODE, "tiny", 25, 25, margin: 0));
        Assert.Equal("tiny", Assert.Single(Decode(img)).Text);
    }

    [Fact]
    public void Decodes_inverted_qr()
    {
        var img = Render(BarcodeFormat.QR_CODE, "inverted", 300, 300);
        for (int i = 0; i < img.Px.Length; i += 4)
        {
            img.Px[i] = (byte)(255 - img.Px[i]);
            img.Px[i + 1] = (byte)(255 - img.Px[i + 1]);
            img.Px[i + 2] = (byte)(255 - img.Px[i + 2]);
        }
        Assert.Equal("inverted", Assert.Single(Decode(img)).Text);
    }

    [Fact]
    public void Treats_transparent_background_as_white()
    {
        var img = Render(BarcodeFormat.QR_CODE, "transparent", 300, 300);
        for (int i = 0; i < img.Px.Length; i += 4)
            if (img.Px[i] == 255) img.Px[i + 3] = 0; // white -> fully transparent (black RGB is irrelevant)
        for (int i = 0; i < img.Px.Length; i += 4)
            if (img.Px[i + 3] == 0) { img.Px[i] = img.Px[i + 1] = img.Px[i + 2] = 0; }
        Assert.Equal("transparent", Assert.Single(Decode(img)).Text);
    }

    [Fact]
    public void Honours_row_stride()
    {
        var img = Render(BarcodeFormat.QR_CODE, "stride", 200, 200);
        int stride = img.W * 4 + 16;
        var padded = new byte[stride * img.H];
        for (int y = 0; y < img.H; y++) Buffer.BlockCopy(img.Px, y * img.W * 4, padded, y * stride, img.W * 4);
        Assert.Equal("stride", Assert.Single(CodeDecoder.Decode(padded, img.W, img.H, stride)).Text);
    }

    [Fact]
    public void Returns_nothing_for_blank_image()
    {
        var px = Enumerable.Repeat((byte)255, 300 * 300 * 4).ToArray();
        Assert.Empty(CodeDecoder.Decode(px, 300, 300));
    }

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("  http://a.b/c  ", true)]
    [InlineData("example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Detects_links(string text, bool isLink) =>
        Assert.Equal(isLink, new DecodedCode("QR Code", text, Array.Empty<CodePoint>()).IsLink);
}
