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

    /// <summary>At most this many order lines on the picture; the rest is counted ("… và 3 dòng khác") so it stays readable.</summary>
    public const int MaxItems = 20;

    /// <summary>
    /// Operator 2026-12-29: what the order is for, under "Mã đơn hàng": each line's item name on its own line, with the
    /// quantity when it is not 1 ("Cà phê × 2 ly"). Used by the payment page, /pay/{token}/qr.png and the order page.
    /// </summary>
    public static string[] ItemsRow(Order o)
    {
        var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        var lines = o.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemName)).OrderBy(l => l.LineNumber)
            .Select(l => l.ItemName.Trim() + (l.Quantity == 1 ? "" : $" × {l.Quantity.ToString("#,##0.##", vi)} {l.UnitName}".TrimEnd())).ToList();
        if (lines.Count > MaxItems) lines = [.. lines.Take(MaxItems - 1), $"… và {lines.Count - MaxItems + 1} dòng khác"];
        return ["Nội dung đơn hàng", string.Join('\n', lines)];
    }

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
                ItemsRow(o),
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

    /// <summary>
    /// The link-preview card (operator 2026-12-01): 1200 × 630, the QR on the left and the request on the right, so a chat
    /// app shows a readable, scannable QR (Zalo offers "Chuyển khoản" on a picture with a VietQR). Without an open QR
    /// (<paramref name="payload"/> null) the QR's place says why: expired, paid, cancelled or not created yet.
    /// </summary>
    public static byte[] Card(string? payload, QrPictureInfo info, string? state)
    {
        const float cw = 1200, ch = 630, q = 520, qx = 48, qy = 55;
        using var surface = SKSurface.Create(new SKImageInfo((int)cw, (int)ch));
        var g = surface.Canvas;
        g.Clear(SKColors.White);
        using var paint = new SKPaint { IsAntialias = true };
        if (payload is not null)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var modules = data.ModuleMatrix;
            var cell = q / modules.Count;
            paint.Color = Ink;
            for (var r = 0; r < modules.Count; r++)
                for (var c = 0; c < modules[r].Count; c++)
                    if (modules[r][c]) g.DrawRect(qx + c * cell, qy + r * cell, cell + .3f, cell + .3f, paint);
        }
        else
        {
            paint.Color = SKColor.Parse("#f1f5f9");
            g.DrawRoundRect(qx + 20, qy + 20, q - 40, q - 40, 28, 28, paint);
            using var face = Face(SKFontStyleWeight.ExtraBold);
            using var font = new SKFont(face, 40);
            paint.Color = SKColor.Parse("#b91c1c");
            var lines = Wrap(state ?? "MÃ QR KHÔNG CÒN HIỆU LỰC", font, q - 100);
            var top = qy + q / 2 - lines.Count * 52 / 2f + 36;
            foreach (var line in lines) { g.DrawText(line, qx + q / 2, top, SKTextAlign.Center, font, paint); top += 52; }
        }
        // Right column.
        float x = 620, width = cw - x - 48, y = 70;
        void Text(string t, SKFontStyleWeight weight, float size, SKColor color, int maxLines = 2)
        {
            using var face = Face(weight);
            using var font = new SKFont(face, size);
            foreach (var line in Wrap(t, font, width).Take(maxLines)) { paint.Color = color; g.DrawText(line, x, y + size, SKTextAlign.Left, font, paint); y += size * 1.28f; }
        }
        string? Row(string label) => info.Rows.FirstOrDefault(r => r[0] == label)?[1];
        Text(info.Seller, SKFontStyleWeight.Bold, 34, Ink);
        if (!string.IsNullOrWhiteSpace(info.Buyer)) { y += 4; Text("Kính gửi: " + info.Buyer, SKFontStyleWeight.SemiBold, 24, Ink); }
        y += 14;
        Text("YÊU CẦU THANH TOÁN", SKFontStyleWeight.ExtraBold, 22, Gold, 1);
        Text(info.Title, SKFontStyleWeight.Normal, 24, Soft);
        y += 14;
        if (payload is not null)
        {
            Text(info.Amount, SKFontStyleWeight.ExtraBold, 54, Ink, 1);
            y += 6;
            if (Row("Nội dung chuyển khoản") is string content) Text("Nội dung: " + content, SKFontStyleWeight.SemiBold, 24, Ink, 1);
            if (Row("Hết hạn lúc") is string until) Text("Hết hạn lúc " + until, SKFontStyleWeight.Normal, 22, Muted, 1);
        }
        else Text(state ?? "Mã QR không còn hiệu lực", SKFontStyleWeight.Bold, 30, SKColor.Parse("#b91c1c"));
        using (var face = Face(SKFontStyleWeight.Normal))
        using (var font = new SKFont(face, 18))
        {
            paint.Color = Faint;
            g.DrawText(payload is null ? "Mở link để xem trạng thái mới nhất · Hóa đơn tự động" : "Quét mã bằng ứng dụng ngân hàng · Hóa đơn tự động", x, ch - 40, SKTextAlign.Left, font, paint);
        }
        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>
    /// A short code of the current QR and state: added to the shared link (?v=) and the preview image, so a chat app that
    /// caches previews per URL fetches the new picture after a new QR (operator 2026-12-01).
    /// </summary>
    public static string Version(string? payload, string status) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((payload ?? "") + "|" + status)))[..10].ToLowerInvariant();

    /// <summary>What a picture says instead of a QR for an order that cannot be paid by QR now.</summary>
    public static string StateText(string status) => status switch
    {
        OrderStatus.Paid => "ĐƠN ĐÃ THANH TOÁN",
        OrderStatus.Expired or OrderStatus.ExpiredPaid => "MÃ QR ĐÃ HẾT HẠN",
        OrderStatus.Cancelled or OrderStatus.CancelledPaid => "ĐƠN ĐÃ HỦY",
        _ => "CHƯA CÓ MÃ QR",
    };

    /// <summary>Breaks at spaces to fit the width; a line break in the text always starts a new line.</summary>
    private static List<string> Wrap(string text, SKFont font, float width) =>
        text.Split('\n').SelectMany(part => WrapLine(part, font, width)).ToList();

    private static List<string> WrapLine(string text, SKFont font, float width)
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
