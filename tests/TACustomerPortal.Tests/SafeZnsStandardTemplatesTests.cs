using System.Text.RegularExpressions;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Tests;

// Operator 2026-12-01: Hóa đơn tự động publishes standard ZNS templates a company copies onto its own Zalo OA; the parameter
// names, ZBS types and lengths must match what the system sends, or Zalo rejects the message. No SQL, no Zalo.
public sealed class SafeZnsStandardTemplatesTests
{
    private static NotifiableTransaction Tx(string? buyer, string? company) => new(1, PaymentTxStatus.Matched, null, null, 1_250_000m, "DH1", "0", new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc),
        Guid.Empty, company, Guid.Empty, "DH2612010015", 2_500_000m, 1_250_000m, TingeeOrderStatus.Partial, buyer, null, "0912345678");

    [Fact]
    public void EveryTemplateUsesOnlyItsDeclaredParameters()
    {
        Assert.Equal([ZnsStandardTemplates.PaymentCode, ZnsStandardTemplates.QrCode, ZnsStandardTemplates.InvoiceCode], ZnsStandardTemplates.All.Select(t => t.Code));
        foreach (var t in ZnsStandardTemplates.All)
        {
            var names = t.Params.Select(p => p.Name).ToHashSet();
            Assert.Equal(t.Params.Count, names.Count);
            var text = string.Join("\n", t.Paragraphs.Append(t.ButtonUrl ?? ""));
            var used = Regex.Matches(text, "<([a-z_]+)>").Select(m => m.Groups[1].Value).Concat(t.Rows.Select(r => r.Param)).ToHashSet();
            Assert.Subset(names, used);
            Assert.Superset(names, used);                                  // no declared parameter is left unused
            foreach (var p in t.Params)
            {
                Assert.Matches("^[a-z_]{1,30}$", p.Name);
                Assert.True(p.Sample.Length <= p.MaxLength, $"{t.Code}.{p.Name} sample too long");
                Assert.Contains(p.DataType, new[] { "string", "number", "date" });
                Assert.Equal(t.SendsNow, p.Value is not null);
            }
            Assert.DoesNotContain("T.A", text + t.Title + t.ReviewNote + string.Join(" ", t.Rows.Select(r => r.Label)));
            Assert.Equal(t.SendsNow, t.TemplateDataJson is not null);
        }
        Assert.True(ZnsStandardTemplates.Payment.SendsNow);
    }

    [Fact]
    public void ThePaymentTemplateIsFilledWithValuesZaloAccepts()
    {
        var map = NotificationCatalog.TemplateData(ZnsStandardTemplates.Payment.TemplateDataJson!);
        Assert.NotNull(map);
        var filled = NotificationPlanner.Fill(map, NotificationPlanner.Values(Tx(new string('A', 40), "Cửa hàng Minh Phát")));
        foreach (var p in ZnsStandardTemplates.Payment.Params)
        {
            Assert.DoesNotContain("{", filled[p.Name]);
            Assert.True(filled[p.Name].Length <= p.MaxLength, $"{p.Name} = {filled[p.Name]}");
        }
        Assert.Equal("1.250.000", filled["amount"]);
        Assert.Equal("2.500.000", filled["order_total"]);
        Assert.Equal("09:30:00 01/12/2026", filled["paid_time"]);
        Assert.Equal(30, filled["customer_name"].Length);
        Assert.Equal("Cửa hàng Minh Phát", filled["shop_name"]);
        Assert.Equal("DH2612010015", filled["order_code"]);

        // No buyer name: Zalo refuses an empty parameter.
        Assert.Equal("Quý khách", NotificationPlanner.Values(Tx(null, null))["customer_name"]);
        // The older placeholders keep their meaning for templates already in use.
        Assert.Equal("1.250.000 ₫", NotificationPlanner.Values(Tx("B", "C"))["amount"]);
    }

    [Fact]
    public void TheStandardTemplatePageAndTheFillButtonAreWired()
    {
        var root = Root();
        var view = File.ReadAllText(Path.Combine(root, "src", "TACustomerPortal.Web", "Views", "Notifications", "ZaloTemplates.cshtml"));
        Assert.Contains("data-cp-copy-value", view);
        Assert.DoesNotContain("Html.Raw", view);
        var settings = File.ReadAllText(Path.Combine(root, "src", "TACustomerPortal.Web", "Views", "Notifications", "Index.cshtml"));
        Assert.Contains("data-cp-zns-fill=\"@ZnsStandardTemplates.Payment.TemplateDataJson\"", settings);
        Assert.Contains("asp-action=\"ZaloTemplates\"", settings);
        var js = File.ReadAllText(Path.Combine(root, "src", "TACustomerPortal.Web", "wwwroot", "js", "customer.js"));
        Assert.Contains("[data-cp-zns-fill]", js);
        Assert.Contains("[data-cp-copy-value]", js);
    }

    // Step 2 (operator 2026-12-01): the company's own template is read from Zalo and its parameters mapped onto payment data.
    private const string ZaloAnswer = """
        {"templateId":"700001","templateName":"Xac nhan thanh toan","status":"ENABLE","reason":null,
         "listParams":[{"name":"customer_name","require":true,"type":"STRING","maxLength":30},{"name":"so_tien","require":true,"type":"NUMBER","maxLength":20},
                       {"name":"ma_don","type":"STRING","maxLength":30},{"name":"ngay","type":"DATE","maxLength":20},{"name":"ghi_chu","require":false,"type":"STRING","maxLength":50}]}
        """;

    [Fact]
    public void AZaloTemplateIsReadAndItsParametersMapped()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(ZaloAnswer);
        var info = ZaloTemplateJson.Parse("700001", doc.RootElement);
        Assert.True(info.Approved);
        Assert.Equal(["customer_name", "so_tien", "ma_don", "ngay", "ghi_chu"], info.Params.Select(p => p.Name));
        Assert.Equal("NUMBER", info.Params[1].Type);
        Assert.False(info.Params[4].Required);

        var match = ZnsTemplateMatcher.Match(info, null);
        Assert.Equal(["{customer_name}", "{amount_number}", "{order_no}", "{paid_time}", null], match.Rows.Select(r => r.Value));
        Assert.Null(match.Json);                                            // ghi_chu has no value yet
        Assert.Contains(match.Problems, p => p.Contains("ghi_chu"));

        // The company's saved mapping wins; a "₫" money value on a NUMBER parameter becomes a plain number.
        var kept = ZnsTemplateMatcher.Match(info, new Dictionary<string, string> { ["so_tien"] = "{amount}", ["ghi_chu"] = "Cảm ơn quý khách" });
        Assert.Equal("{amount_number}", kept.Rows[1].Value);
        Assert.NotNull(kept.Rows[1].Warning);
        Assert.Equal("Cảm ơn quý khách", kept.Rows[4].Value);
        var json = NotificationCatalog.TemplateData(kept.Json!);
        Assert.NotNull(json);
        Assert.Empty(kept.Problems);

        var pending = ZnsTemplateMatcher.Match(info with { Status = "PENDING_REVIEW" }, null);
        Assert.Contains(pending.Problems, p => p.Contains("Đang chờ Zalo duyệt"));
    }

    private sealed class ReadingTransport : INotificationTransport
    {
        public List<(NotificationChannel Channel, IReadOnlyDictionary<string, string> Secrets, string TemplateId)> Reads { get; } = [];
        public Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct) =>
            Task.FromResult(new SendResult(true));
        public Task<ZaloTemplateRead> ReadZaloTemplateAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string templateId, CancellationToken ct)
        {
            Reads.Add((channel, secrets, templateId));
            using var doc = System.Text.Json.JsonDocument.Parse(ZaloAnswer);
            return Task.FromResult(new ZaloTemplateRead(ZaloTemplateJson.Parse(templateId, doc.RootElement), null,
                new() { ["appSecret"] = "ta-secret", ["refreshToken"] = "refresh-2", ["accessToken"] = "access-2" }));
        }
    }

    [Fact]
    public async Task CheckingReadsThroughTheOaThatSendsAndSavesTheRefreshedTokens()
    {
        var ta = Guid.Parse("a0000000-0000-0000-0000-000000000001");
        var actor = Guid.Parse("c0000000-0000-0000-0000-00000000000e");
        var store = new SafeNotificationTests.MemoryNotificationStore();
        store.TaxCodes[ta] = "0101234567";
        var transport = new ReadingTransport();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);

        Assert.Equal("Nhập mã mẫu ZNS trước khi kiểm tra.", (await settings.CheckZaloTemplateAsync(ta, null)).Error);
        Assert.StartsWith("Lưu App ID", (await settings.CheckZaloTemplateAsync(ta, "700001")).Error);
        Assert.Equal("Mã mẫu ZNS chỉ gồm chữ và số.", (await settings.CheckZaloTemplateAsync(ta, "70 0001")).Error);

        // A company sharing T.A's OA: read with T.A's keys, the new token pair saved on the SYSTEM row.
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = "1234567890", ["appSecret"] = "ta-secret", ["refreshToken"] = "ta-refresh", ["otpTemplateId"] = "674675", ["sharedTaxCodes"] = "0101234567"
        }, [], actor));
        var check = await settings.CheckZaloTemplateAsync(ta, " 700001 ");
        Assert.Null(check.Error);
        Assert.Equal("700001", check.TemplateId);
        var (channel, secrets, id) = Assert.Single(transport.Reads);
        Assert.Equal((NotificationScope.System, "700001", "ta-refresh"), (channel.Scope, id, secrets["refreshToken"]));
        var system = store.Rows[(NotificationScope.System, null, NotificationChannelKind.ZaloOa)];
        Assert.Equal("refresh-2", new SafeNotificationTests.PlainProtector().Unprotect(system.Secret)["refreshToken"]);
        Assert.Equal("{order_no}", check.Match!.Rows.Single(r => r.Param.Name == "ma_don").Value);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
