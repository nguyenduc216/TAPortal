using System.Text.Json;
using QRCoder;
using SkiaSharp;
using TACustomerPortal.Web.Models;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// What the QR picture says (operator 2026-11-30): the seller, "Kính gửi: &lt;customer&gt;", "YÊU CẦU THANH TOÁN", what it is
/// for, the QR, the amount and the transfer details. The payment page draws it in the browser (cpQrCanvas, customer.js) from
/// this JSON; /pay/{token}/qr.png draws the same picture on the server (QrPicture.Png) for a link to an image.
/// </summary>
public sealed record QrPictureInfo(string File, string Seller, string? Buyer, string Title, string Amount, IReadOnlyList<string[]> Rows)
{
    private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string Json() => JsonSerializer.Serialize(this, Camel);

    public static QrPictureInfo From(PayPageVm m)
    {
        var o = m.Order;
        return new("QR-" + o.OrderNo + ".png", m.SellerName, m.BuyerName, m.Title, PaymentText.Money(o.Remaining),
        [
            .. new[]
            {
                new[] { "Ngân hàng nhận", m.BankName ?? "" },
                new[] { "Tài khoản thụ hưởng", m.AccountName ?? "" },
                new[] { "Số tài khoản", m.Account ?? m.Transfer?.Account ?? "" },
                new[] { "Số tài khoản VA", m.QrOnly ? m.Transfer?.Account ?? "" : "" },
                new[] { "Nội dung chuyển khoản", m.Transfer?.Content ?? OrderMath.TransferContent(o.OrderNo) },
                new[] { "Mã đơn hàng", o.OrderNo },
                new[] { "Hết hạn lúc", o.ExpiresAt is null ? "" : PaymentText.VietnamTime(o.ExpiresAt) },
            }.Where(r => r[1].Length > 0)
        ]);
    }
}

/// <summary>Draws the QR picture as a PNG, laid out like cpQrCanvas in customer.js (720 wide, drawn at twice the size).</summary>
public static class QrPicture
{
    private const float W = 720, P = 48, Scale = 2;
    private static readonly SKColor Ink = SKColor.Parse("#0f172a"), Soft = SKColor.Parse("#475569"), Muted = SKColor.Parse("#64748b"),
        Faint = SKColor.Parse("#94a3b8"), Line = SKColor.Parse("#e2e8f0"), Gold = SKColor.Parse("#a16207");

    private static SKTypeface Face(SKFontStyleWeight weight) =>
        SKTypeface.FromFamilyName("Segoe UI", weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
        ?? SKTypeface.FromFamilyName("Arial", weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
        ?? SKTypeface.Default;

    public static byte[] Png(string payload, QrPictureInfo info)
    {
        ArgumentException.ThrowIfNullOrEmpty(payload);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var height = Draw(null, data, info);
        using var surface = SKSurface.Create(new SKImageInfo((int)(W * Scale), (int)Math.Ceiling(height * Scale)));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(Scale);
        Draw(canvas, data, info);
        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>Lays the picture out (canvas null: only measures) and returns its height.</summary>
    private static float Draw(SKCanvas? g, QRCodeData data, QrPictureInfo info)
    {
        var y = P;
        using var paint = new SKPaint { IsAntialias = true };
        void Text(string t, SKFontStyleWeight weight, float size, SKColor color, float x = W / 2, SKTextAlign align = SKTextAlign.Center, float width = W - 2 * P)
        {
            using var face = Face(weight);
            using var font = new SKFont(face, size);
            foreach (var line in Wrap(t, font, width))
            {
                if (g is not null) { paint.Color = color; g.DrawText(line, x, y + size, align, font, paint); }
                y += size * 1.3f;
            }
        }
        Text(info.Seller, SKFontStyleWeight.Bold, 30, Ink);
        if (!string.IsNullOrWhiteSpace(info.Buyer)) { y += 10; Text("Kính gửi: " + info.Buyer, SKFontStyleWeight.SemiBold, 24, Ink); }
        y += 14;
        Text("YÊU CẦU THANH TOÁN", SKFontStyleWeight.ExtraBold, 22, Gold);
        Text(info.Title, SKFontStyleWeight.Normal, 24, Soft);
        y += 20;
        const float q = 440;
        if (g is not null)
        {
            var modules = data.ModuleMatrix;
            var cell = q / modules.Count;
            var left = (W - q) / 2;
            paint.Color = Ink;
            for (var r = 0; r < modules.Count; r++)
                for (var c = 0; c < modules[r].Count; c++)
                    if (modules[r][c]) g.DrawRect(left + c * cell, y + r * cell, cell + .3f, cell + .3f, paint);
        }
        y += q + 24;
        Text("Số tiền cần thanh toán", SKFontStyleWeight.Normal, 22, Muted);
        Text(info.Amount, SKFontStyleWeight.ExtraBold, 46, Ink);
        y += 16;
        foreach (var row in info.Rows)
        {
            if (g is not null) { paint.Color = Line; g.DrawLine(P, y, W - P, y, paint); }
            y += 14;
            var top = y;
            Text(row[0], SKFontStyleWeight.Normal, 22, Muted, P, SKTextAlign.Left, 240);
            var after = y; y = top;
            Text(row[1], SKFontStyleWeight.Bold, 22, Ink, W - P, SKTextAlign.Right, W - 2 * P - 260);
            y = Math.Max(y, after) + 6;
        }
        y += 18;
        Text("Quét mã bằng ứng dụng ngân hàng · Hóa đơn tự động", SKFontStyleWeight.Normal, 18, Faint);
        return y + P - 20;
    }

    private static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = line.Length > 0 ? line + " " + word : word;
            if (line.Length > 0 && font.MeasureText(next) > width) { lines.Add(line); line = word; } else line = next;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }
}
