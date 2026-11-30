using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Branding;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Standee per receiving account (operator 2026-11-30): banner, logo avatar, name / address / hotline, colours, the account's
// static QR (never expires, unlike the order QRs MB removed after about an hour) and "Thiết kế bởi hệ thống hoadontudong.vn".
public sealed class SafeBankStandeeTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public void TheStaticVietQrNamesTheBankAndAccountWithoutAmountAndEndsWithItsChecksum()
    {
        Assert.Equal("29B1", VietQr.Crc("123456789"));   // CRC-16/CCITT-FALSE check value
        var qr = VietQr.Static("970422", "VQRBASE01");
        Assert.StartsWith("000201010211", qr);           // version 01, static (11)
        Assert.Contains("0010A00000072701" + "23" + "0006970422" + "0109VQRBASE01" + "0208QRIBFTTA", qr);
        Assert.Contains("53037045802VN6304", qr);                      // currency, country, then the checksum: no amount (54), no content (62)
        Assert.Equal(VietQr.Crc(qr[..^4]), qr[^4..]);
        Assert.EndsWith("6304" + qr[^4..], qr);
        Assert.Contains("62110807DH00001", VietQr.Static("970422", "VQRBASE01", "DH00001"));
    }

    [Fact]
    public void ColoursAreCheckedAndTheTextColourFollowsTheBackground()
    {
        Assert.Equal("#15803d", BankStandee.Color(" #15803D ", "#000000"));
        Assert.Equal("#1d4ed8", BankStandee.Color("red; background:url(x)", BankStandee.DefaultAccent));
        Assert.Equal("#ffffff", BankStandee.TextOn("#1d4ed8"));
        Assert.Equal("#0f172a", BankStandee.TextOn("#fde047"));
    }

    [Fact]
    public async Task EachActiveAccountOpensAPrintableStandeeWithItsStaticQr()
    {
        using var f = Factory("OWNER", out var store, out _);
        var bank = Bank("970422", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "VQRBASE01", AccountName = "CONG TY A" };
        var pending = Bank("970422", BankStatus.PendingOtp);
        store.Banks.Add((A, bank));
        store.Banks.Add((A, pending));
        var c = Client(f);

        var banks = WebUtility.HtmlDecode(await c.GetStringAsync("/banks"));
        Assert.Contains($"/Banks/Standee/{bank.Id}", banks, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/Banks/Standee/{pending.Id}", banks, StringComparison.OrdinalIgnoreCase);   // not receiving yet

        var page = WebUtility.HtmlDecode(await c.GetStringAsync($"/banks/standee/{bank.Id}"));
        Assert.Contains("data-cp-standee-qr", page);
        Assert.Contains("<svg", page);
        Assert.Contains("VQRBASE01", page);
        Assert.Contains("CONG TY A", page);                              // receiver name
        Assert.Contains("Công ty A", page);                              // company name from the profile
        Assert.Contains("cp-standee__banner is-empty", page);            // no banner: the name on the accent colour
        Assert.Contains("Thiết kế bởi hệ thống hoadontudong.vn", page);
        Assert.Contains("1200 × 400", page);                             // banner size advice
        Assert.Contains("data-cp-standee-print=\"A5\"", page);
        // Operator 2026-11-30: an upload tile (no visible file control), swatch colour pickers, VA and bank account written out.
        Assert.Contains("class=\"cp-upload\"", page);
        Assert.Contains("data-cp-sd-hex=\"accent\"", page);
        Assert.Contains("<div class=\"is-main\" data-cp-standee-va><dt>Số tài khoản VA</dt>", page);
        Assert.DoesNotContain("Tingee", page, StringComparison.OrdinalIgnoreCase);

        // An account that is not active has no QR; another company's account is not found.
        Assert.Contains("data-cp-standee-noqr", await c.GetStringAsync($"/banks/standee/{pending.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/banks/standee/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task OwnersSaveTextsColoursAndABanner()
    {
        using var f = Factory("OWNER", out var store, out _);
        var bank = Bank("970422", BankStatus.Active) with { VaAccountNumber = "VQRBASE01" };
        store.Banks.Add((A, bank));
        var standees = (MemoryStandeeStore)f.Services.GetRequiredService<IStandeeStore>();
        var c = Client(f);
        var path = $"/banks/standee/{bank.Id}";

        var r = await Upload(c, path, await Token(c, path), Png, new()
        {
            ["DisplayName"] = "Quán Sen", ["Tagline"] = "Cơm nhà", ["Address"] = "12 Lê Lợi", ["Hotline"] = "0909 000 111",
            ["AccentColor"] = "#15803D", ["BackgroundColor"] = "javascript:alert(1)"
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var saved = standees.Rows[(A, bank.Id)];
        Assert.Equal(("Quán Sen", "12 Lê Lợi", "0909 000 111", "#15803d", "#ffffff"), (saved.DisplayName, saved.Address, saved.Hotline, saved.AccentColor, saved.BackgroundColor));
        Assert.NotNull(standees.Banners[(A, bank.Id)]);

        var page = WebUtility.HtmlDecode(await c.GetStringAsync(path));
        Assert.Contains("Quán Sen", page);
        Assert.Contains("0909 000 111", page);
        Assert.Contains("--sd-accent:#15803d", page);
        Assert.Contains($"/Banks/StandeeBanner/{bank.Id}?v=", page, StringComparison.OrdinalIgnoreCase);
        var banner = await c.GetAsync($"/banks/standeebanner/{bank.Id}");
        Assert.Equal("image/png", banner.Content.Headers.ContentType?.MediaType);

        // Not a picture: refused, nothing changed.
        r = await Upload(c, path, await Token(c, path), "<svg onload=alert(1)>"u8.ToArray(), new() { ["DisplayName"] = "Khác" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("PNG, JPG hoặc WEBP", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Equal("Quán Sen", standees.Rows[(A, bank.Id)].DisplayName);

        // Empty texts fall back to the profile; the banner can be removed.
        r = await Upload(c, path, await Token(c, path), null, new() { ["DisplayName"] = " ", ["removeBanner"] = "true", ["AccentColor"] = "#1d4ed8", ["BackgroundColor"] = "#ffffff" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Null(standees.Rows[(A, bank.Id)].DisplayName);
        Assert.False(standees.Banners.ContainsKey((A, bank.Id)));
    }

    [Fact]
    public async Task MembersViewAndPrintButCannotChangeIt()
    {
        using var f = Factory("MEMBER", out var store, out _);
        var bank = Bank("970422", BankStatus.Active) with { VaAccountNumber = "VQRBASE01" };
        store.Banks.Add((A, bank));
        var c = Client(f);
        var path = $"/banks/standee/{bank.Id}";
        var page = WebUtility.HtmlDecode(await c.GetStringAsync(path));
        Assert.Contains("data-cp-standee-qr", page);
        Assert.DoesNotContain("data-cp-standee-form", page);
        var token = await Token(c, "/banks");
        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(c, path, token, null, new() { ["DisplayName"] = "X" })).StatusCode);
    }

    private static Task<HttpResponseMessage> Upload(HttpClient c, string path, string token, byte[]? banner, Dictionary<string, string> data)
    {
        var body = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (k, v) in data) body.Add(new StringContent(v), k);
        if (banner is not null)
        {
            var file = new ByteArrayContent(banner);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            body.Add(file, "banner", "banner.png");
        }
        return c.PostAsync(path, body);
    }

    public sealed class MemoryStandeeStore : IStandeeStore
    {
        public Dictionary<(Guid, Guid), BankStandee> Rows { get; } = [];
        public Dictionary<(Guid, Guid), LogoImage> Banners { get; } = [];

        public Task<BankStandee?> GetAsync(Guid customerId, Guid bankAccountId) =>
            Task.FromResult(Rows.TryGetValue((customerId, bankAccountId), out var s)
                ? s with { BannerUpdatedAt = Banners.TryGetValue((customerId, bankAccountId), out var b) ? b.UpdatedAt : null }
                : Banners.TryGetValue((customerId, bankAccountId), out var only) ? BankStandee.Default(bankAccountId) with { BannerUpdatedAt = only.UpdatedAt } : null);
        public Task SaveAsync(Guid customerId, BankStandee standee, Guid actor) { Rows[(customerId, standee.BankAccountId)] = standee; return Task.CompletedTask; }
        public Task<LogoImage?> BannerAsync(Guid customerId, Guid bankAccountId) => Task.FromResult(Banners.GetValueOrDefault((customerId, bankAccountId)));
        public Task SaveBannerAsync(Guid customerId, Guid bankAccountId, LogoImage banner, Guid actor) { Banners[(customerId, bankAccountId)] = banner; return Task.CompletedTask; }
        public Task RemoveBannerAsync(Guid customerId, Guid bankAccountId, Guid actor) { Banners.Remove((customerId, bankAccountId)); return Task.CompletedTask; }
    }
}
