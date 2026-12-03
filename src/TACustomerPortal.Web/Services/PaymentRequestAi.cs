using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;

namespace TACustomerPortal.Web.Services;

// SERVICE-PACKAGES phase 7: the analysis of an uploaded payment request form ("phân tích mẫu riêng") with the Claude API.
// Settings (the operator places the key on the server; it is never committed):
//   PaymentRequests:Anthropic:ApiKey   Claude API key (falls back to ContractReview:Anthropic:ApiKey)
//   PaymentRequests:Model              default claude-opus-5-5
//   PaymentRequests:Effort             low | medium | high (default low: a form is short and the task is mechanical)
//   PaymentRequests:PriceInputPerMTok / PriceOutputPerMTok   USD per million tokens, for the cost column (default 4 / 20)
// Without a key, a file that already contains the {{placeholders}} still becomes a template (no AI needed).
public sealed class PaymentRequestAiOptions
{
    public string? ApiKey { get; init; }
    public string Model { get; init; } = "claude-opus-5-5";
    public string Effort { get; init; } = "low";
    public int MaxOutputTokens { get; init; } = 32000;
    public decimal PriceInputPerMTok { get; init; } = 4m;
    public decimal PriceOutputPerMTok { get; init; } = 20m;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
    public decimal Cost(long input, long output) => Math.Round((input * PriceInputPerMTok + output * PriceOutputPerMTok) / 1_000_000m, 4);

    public static PaymentRequestAiOptions From(IConfiguration c) => new()
    {
        ApiKey = string.IsNullOrWhiteSpace(c["PaymentRequests:Anthropic:ApiKey"]) ? c["ContractReview:Anthropic:ApiKey"] : c["PaymentRequests:Anthropic:ApiKey"],
        Model = string.IsNullOrWhiteSpace(c["PaymentRequests:Model"]) ? "claude-opus-5-5" : c["PaymentRequests:Model"]!.Trim(),
        Effort = (c["PaymentRequests:Effort"] ?? "low").Trim().ToLowerInvariant(),
        PriceInputPerMTok = decimal.TryParse(c["PaymentRequests:PriceInputPerMTok"], NumberStyles.Number, CultureInfo.InvariantCulture, out var pi) ? pi : 4m,
        PriceOutputPerMTok = decimal.TryParse(c["PaymentRequests:PriceOutputPerMTok"], NumberStyles.Number, CultureInfo.InvariantCulture, out var po) ? po : 20m
    };
}

public sealed record PaymentRequestFound(string Field, string Original);

public sealed record PaymentRequestAnalysis(string Html, IReadOnlyList<PaymentRequestFound> Found, string Note, string? Model, long InputTokens, long OutputTokens, decimal CostUsd);

public sealed class PaymentRequestAiException(string message, Exception? inner = null) : Exception(message, inner);

public interface IPaymentRequestAnalyzer
{
    bool IsConfigured { get; }
    /// <summary><paramref name="html"/>: the file read as HTML (Word/Excel); <paramref name="pdf"/>: a PDF file (the other is null).</summary>
    Task<PaymentRequestAnalysis> AnalyzeAsync(string? html, byte[]? pdf, CancellationToken cancellationToken);
}

public static partial class PaymentRequestPrompt
{
    public static string System => """
Bạn chuyển một mẫu "phiếu đề nghị thanh toán" (hoặc giấy báo nợ, đề nghị chuyển khoản) của một doanh nghiệp Việt Nam thành một mẫu HTML có chỗ điền dữ liệu.

Danh sách trường (viết đúng như sau, gồm cả hai dấu ngoặc nhọn):
""" + "\n" + string.Join("\n", PaymentRequestFields.All.Select(f => $"- {{{{{f.Key}}}}}: {f.Label}")) + "\n\n" + """
Quy tắc:
1. Trả về một đoạn HTML (không có <html>, <head>, <body>, <script>, <style>, <form>). Chỉ dùng thuộc tính style viết trong thẻ; dùng bảng để dàn trang; rộng tối đa khoảng 720px để in khổ A4.
2. Giữ nguyên bố cục, tiêu đề, câu chữ cố định, thứ tự các mục, ô ký tên của mẫu gốc. Không thêm nội dung mẫu gốc không có, trừ mã QR.
3. Ở mỗi chỗ mẫu gốc ghi một giá trị cụ thể hoặc để trống bằng dấu chấm/gạch (tên khách hàng, mã số thuế, địa chỉ, số tiền, số tiền bằng chữ, nội dung, hạn thanh toán, số phiếu, ngày, ngân hàng, số tài khoản...), thay bằng trường tương ứng. Giữ nguyên nhãn đứng trước (ví dụ "Kính gửi: {{TenKhachHang}}").
4. Tên, mã số thuế, địa chỉ của chính doanh nghiệp lập phiếu (phần tiêu đề thư, con dấu, người ký) thì giữ nguyên chữ như mẫu gốc.
5. Nếu mẫu có bảng kê hàng hóa/dịch vụ hoặc các đơn: thay toàn bộ bảng đó (cả dòng tiêu đề) bằng một dòng {{ChiTiet}}.
6. Đặt {{QR}} đúng chỗ mẫu gốc có mã QR hoặc ô thanh toán. Nếu mẫu không có, đặt {{QR}} trong một ô rộng khoảng 180px cạnh thông tin chuyển khoản, hoặc ngay dưới số tiền.
7. Dòng nào có thể không có dữ liệu (mã số thuế, địa chỉ, hạn thanh toán, đã thanh toán...) thì bọc cả dòng trong {{#TenTruong}}...{{/TenTruong}} để dòng đó ẩn khi trống.
8. Ảnh có src dạng "prq-img:N": giữ nguyên thẻ img và src như vậy (đó là logo/con dấu của mẫu gốc).
9. found: mỗi trường đã đặt, kèm chữ/giá trị trong mẫu gốc ở chỗ đó (rỗng nếu chỗ đó để trống).
10. note: 1-3 câu tiếng Việt ngắn cho doanh nghiệp: đã nhận ra những gì, đặt QR ở đâu, chỗ nào chưa chắc cần xem lại. Không nhắc tới HTML hay trường kỹ thuật.
""";

    public static Dictionary<string, JsonElement> Schema()
    {
        var found = new
        {
            type = "object",
            additionalProperties = false,
            properties = new { field = new { type = "string" }, original = new { type = "string" } },
            required = new[] { "field", "original" }
        };
        return new()
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            ["properties"] = JsonSerializer.SerializeToElement(new { html = new { type = "string" }, found = new { type = "array", items = found }, note = new { type = "string" } }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "html", "found", "note" })
        };
    }

    [GeneratedRegex("src=\"(data:image/[a-z+]+;base64,[A-Za-z0-9+/=]+)\"")]
    private static partial Regex DataImage();

    [GeneratedRegex("src=\"prq-img:(\\d+)\"")]
    private static partial Regex ImageToken();

    /// <summary>Pictures stay out of the prompt (tokens): src="prq-img:N", put back in the answer.</summary>
    public static (string Html, List<string> Images) StripImages(string html)
    {
        var images = new List<string>();
        var stripped = DataImage().Replace(html, m => { images.Add(m.Groups[1].Value); return $"src=\"prq-img:{images.Count - 1}\""; });
        return (stripped, images);
    }

    public static string RestoreImages(string html, IReadOnlyList<string> images) =>
        ImageToken().Replace(html, m => int.TryParse(m.Groups[1].Value, out var i) && i < images.Count ? $"src=\"{images[i]}\"" : "src=\"\"");

    public static PaymentRequestAnalysis Parse(string json, IReadOnlyList<string> images, string model, long input, long output, decimal cost)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var html = RestoreImages(root.GetProperty("html").GetString() ?? "", images);
        var found = root.TryGetProperty("found", out var f) && f.ValueKind == JsonValueKind.Array
            ? f.EnumerateArray().Select(x => new PaymentRequestFound(x.GetProperty("field").GetString()?.Trim('{', '}', ' ') ?? "", x.GetProperty("original").GetString() ?? ""))
                .Where(x => PaymentRequestFields.Keys.Contains(x.Field)).ToList()
            : [];
        return new(html, found, root.TryGetProperty("note", out var n) ? n.GetString() ?? "" : "", model, input, output, cost);
    }

    /// <summary>
    /// A file that already contains the placeholders (the company typed {{TenKhachHang}}… into its own form) needs no AI.
    /// Null when the file has none of them.
    /// </summary>
    public static PaymentRequestAnalysis? Direct(string? html)
    {
        if (html is null) return null;
        var used = PaymentRequestRenderer.Placeholders(html).Where(PaymentRequestFields.Keys.Contains).ToList();
        if (used.Count == 0) return null;
        var withQr = used.Contains("QR") ? html : html + "<div style=\"margin-top:12px;text-align:center\">{{QR}}</div>";
        return new(withQr, used.Select(u => new PaymentRequestFound(u, "{{" + u + "}}")).ToList(),
            used.Contains("QR") ? "Đã dùng các mã trường có sẵn trong file." : "Đã dùng các mã trường có sẵn trong file; file chưa có {{QR}} nên mã QR được đặt ở cuối phiếu.",
            null, 0, 0, 0);
    }
}

public sealed class AnthropicPaymentRequestAnalyzer(PaymentRequestAiOptions options, ILogger<AnthropicPaymentRequestAnalyzer> logger) : IPaymentRequestAnalyzer
{
    public bool IsConfigured => options.IsConfigured;

    public async Task<PaymentRequestAnalysis> AnalyzeAsync(string? html, byte[]? pdf, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured) throw new PaymentRequestAiException("Chức năng tự phân tích mẫu chưa được bật.");
        var (stripped, images) = PaymentRequestPrompt.StripImages(html ?? "");
        var content = new List<ContentBlockParam>();
        if (pdf is not null) content.Add(new DocumentBlockParam { Source = new Base64PdfSource { Data = Convert.ToBase64String(pdf) } });
        content.Add(new TextBlockParam
        {
            Text = pdf is not null
                ? "Mẫu gốc là file PDF đính kèm. Dựng lại mẫu bằng HTML theo các quy tắc."
                : "Mẫu gốc (đọc từ file Word/Excel, đã chuyển sang HTML):\n\n" + stripped
        });
        var client = new AnthropicClient { ApiKey = options.ApiKey };
        var parameters = new MessageCreateParams
        {
            Model = options.Model,
            MaxTokens = options.MaxOutputTokens,
            System = new List<TextBlockParam> { new() { Text = PaymentRequestPrompt.System, CacheControl = new CacheControlEphemeral() } },
            OutputConfig = new OutputConfig
            {
                Effort = options.Effort switch { "high" => Effort.High, "medium" => Effort.Medium, _ => Effort.Low },
                Format = new JsonOutputFormat { Schema = PaymentRequestPrompt.Schema() }
            },
            Messages = [new UserMessageParam { Content = content }]
        };
        var text = new StringBuilder();
        long input = 0, output = 0;
        string? stop = null;
        try
        {
            await foreach (var e in client.Messages.CreateStreaming(parameters, cancellationToken))
            {
                if (e.TryPickStart(out var start))
                    input = start.Message.Usage.InputTokens + (start.Message.Usage.CacheReadInputTokens ?? 0) + (start.Message.Usage.CacheCreationInputTokens ?? 0);
                else if (e.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var t)) text.Append(t.Text);
                else if (e.TryPickDelta(out var md))
                {
                    output = md.Usage.OutputTokens;
                    stop = md.Delta.StopReason?.ToString();
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "PAYMENT_REQUEST_AI_FAILED model {Model}", options.Model);
            throw new PaymentRequestAiException("Chưa phân tích được mẫu lúc này. Vui lòng thử lại sau ít phút.", ex);
        }
        logger.LogInformation("PAYMENT_REQUEST_AI model {Model} input {Input} output {Output}", options.Model, input, output);
        if (stop is not null && stop.Contains("refusal", StringComparison.OrdinalIgnoreCase))
            throw new PaymentRequestAiException("Không phân tích được nội dung file này.");
        if (stop is not null && stop.Contains("max_tokens", StringComparison.OrdinalIgnoreCase))
            throw new PaymentRequestAiException("Mẫu quá dài để phân tích. Hãy rút gọn mẫu còn 1–2 trang rồi tải lại.");
        try { return PaymentRequestPrompt.Parse(text.ToString(), images, options.Model, input, output, options.Cost(input, output)); }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new PaymentRequestAiException("Kết quả phân tích không đúng định dạng. Vui lòng thử lại.", ex);
        }
    }
}
