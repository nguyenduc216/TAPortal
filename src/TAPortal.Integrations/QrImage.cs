using QRCoder;

namespace TAPortal.Integrations;

/// <summary>Renders a VietQR/EMV payload to an inline SVG (no external service, no image file).</summary>
public static class QrImage
{
    public static string Svg(string payload, int pixelsPerModule = 6)
    {
        ArgumentException.ThrowIfNullOrEmpty(payload);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(pixelsPerModule, "#0F172A", "#FFFFFF", drawQuietZones: true, sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    /// <summary>The same QR as a PNG file (a link to an image, e.g. for chat apps that read a QR from a picture).</summary>
    public static byte[] Png(string payload, int pixelsPerModule = 12)
    {
        ArgumentException.ThrowIfNullOrEmpty(payload);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule, [0x0F, 0x17, 0x2A], [0xFF, 0xFF, 0xFF]);
    }
}
