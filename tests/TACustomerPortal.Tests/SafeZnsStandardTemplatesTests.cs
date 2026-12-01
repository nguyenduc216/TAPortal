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

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
