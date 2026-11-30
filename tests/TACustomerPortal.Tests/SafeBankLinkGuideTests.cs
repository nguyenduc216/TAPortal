using TACustomerPortal.Web.Models;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Tests;

// Operator 2026-12-01: the bank-link page explains, per bank and account type, what links on the spot, what needs a
// preparation, and where payments can be received (root account / VA / dynamic QR), from the partner docs v1.2.4.
public sealed class SafeBankLinkGuideTests
{
    private static BankLinkCell Cell(string code, string type) =>
        BankLinkGuide.Rows().Single(r => r.Bank.Code == code).Cells.Single(c => c.AccountType == type);

    [Fact]
    public void TheGuideFollowsThePartnerDocs()
    {
        Assert.Equal(TingeeBankCatalog.Banks.Count, BankLinkGuide.Rows().Count);
        Assert.Equal(BankLinkSetup.ByTA, Cell("MBB", TingeeAccountTypes.Business).Setup);       // MB business: configured by T.A first
        Assert.False(Cell("MBB", TingeeAccountTypes.Business).Root);                              // MB: VA only
        Assert.Equal(BankLinkSetup.Direct, Cell("CTG", TingeeAccountTypes.Household).Setup);
        Assert.True(Cell("CTG", TingeeAccountTypes.Household).Root);
        Assert.False(Cell("CTG", TingeeAccountTypes.Business).Root);
        Assert.Equal(BankLinkSetup.NotSupported, Cell("STB", TingeeAccountTypes.Business).Setup);
        Assert.Equal(BankLinkSetup.AtBank, Cell("VIB", TingeeAccountTypes.Personal).Setup);
        // VPBank: root account for business only; dynamic QR for household and business.
        Assert.False(Cell("VPB", TingeeAccountTypes.Personal).Root);
        Assert.True(Cell("VPB", TingeeAccountTypes.Business).Root);
        Assert.True(Cell("VPB", TingeeAccountTypes.Household).DynamicQr);
        // TPBank: personal and household have no VA (root only).
        Assert.False(Cell("TPB", TingeeAccountTypes.Household).Va);
        Assert.True(Cell("TPB", TingeeAccountTypes.Household).Root);
        Assert.True(Cell("TPB", TingeeAccountTypes.Business).Va);
        Assert.False(Cell("PGB", TingeeAccountTypes.Business).Va);
    }

    [Fact]
    public async Task TheBankLinkPageShowsTheGuideWithoutThePartnersName()
    {
        using var f = SafeCustomerPaymentsTests.Factory("OWNER", out _, out _);
        var page = System.Net.WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/banks/add"));
        Assert.Contains("data-cp-bankguide", page);
        Assert.Contains("Ngân hàng nào phù hợp với doanh nghiệp của bạn?", page);
        Assert.Contains("data-cp-guide-bank=\"MBB\"", page);
        Assert.Contains("Cần cấu hình trước", page);
        Assert.Contains("Tự liên kết ngay", page);
        var start = page.IndexOf("data-cp-bankguide", StringComparison.Ordinal);
        var guide = page[start..page.IndexOf("</details>", start, StringComparison.Ordinal)];
        Assert.DoesNotContain("Tingee", guide, StringComparison.OrdinalIgnoreCase);
    }
}
