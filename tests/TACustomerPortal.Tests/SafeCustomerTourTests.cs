using System.Text.RegularExpressions;

namespace TACustomerPortal.Tests;

// Operator 2026-11-28: Hóa đơn tự động shows a step-by-step guide (cp-tour.js) on its main pages. These checks keep the
// pages, the tour list and the elements the steps point at in step, so a view change cannot silently empty a guide.
public sealed class SafeCustomerTourTests
{
    private static readonly string Web = Path.Combine(RepoRoot(), "src", "TACustomerPortal.Web");
    private static string Script => File.ReadAllText(Path.Combine(Web, "wwwroot", "js", "cp-tour.js"));
    private static string View(params string[] path) => File.ReadAllText(Path.Combine([Web, "Views", .. path]));

    [Fact]
    public void LayoutLoadsTheTourAndItsHelpButton()
    {
        var layout = View("Shared", "_Layout.cshtml");
        Assert.Contains("<script src=\"~/js/cp-tour.js\" asp-append-version=\"true\"></script>", layout);
        Assert.Contains("data-cp-tour-help hidden", layout);
        Assert.Contains("data-cp-tour=\"@(ViewData[\"Tour\"] as string)\"", layout);
        Assert.Contains(".cp-tour__pop", File.ReadAllText(Path.Combine(Web, "wwwroot", "css", "customer.css")));
    }

    [Theory]
    [InlineData("dashboard", "Dashboard", "Index.cshtml", new[] { "cp-hero", "data-cp-setup" })]
    [InlineData("company", "Profile", "Company.cshtml", new[] { "id=\"companyInfo\"", "data-cp-company-logo", "id=\"yourRole\"" })]
    [InlineData("password", "Account", "ChangePassword.cshtml", new[] { "asp-for=\"CurrentPassword\"", "asp-for=\"NewPassword\"", "type=\"submit\"" })]
    [InlineData("banks", "Banks", "Index.cshtml", new[] { "asp-action=\"Add\"", "asp-action=\"Sync\"", "data-cp-empty", "cp-table-wrap" })]
    [InlineData("orders", "Orders", "Index.cshtml", new[] { "data-cp-order-cards", "cp-search", "id=\"ordersTable\"", "data-cp-empty" })]
    [InlineData("order-create", "Orders", "Create.cshtml", new[] { "id=\"ContactId\"", "id=\"BankAccountId\"", "_QrLifetime", "id=\"orderLines\"", "name=\"AutoIssueInvoice\"", "data-cp-order-total" })]
    [InlineData("payment-settings", "PaymentSettings", "Index.cshtml", new[] { "name=\"AutoIssueInvoiceDefault\"", "data-cp-vat-default", "_QrLifetime", "cp-note" })]
    [InlineData("einvoice", "EInvoice", "Index.cshtml", new[] { "data-cp-einvoice-account", "data-cp-einvoice-settings", "data-cp-readiness", "data-cp-einvoice-guide" })]
    public void EachGuidedPageHasItsTourAndAnchors(string tour, string folder, string file, string[] anchors)
    {
        var view = View(folder, file);
        Assert.Contains($"ViewData[\"Tour\"] = \"{tour}\";", view);
        Assert.Matches(new Regex($@"['""]?{Regex.Escape(tour)}['""]?: \{{\s*version: \d+,"), Script);
        foreach (var anchor in anchors) Assert.Contains(anchor, view);
    }

    // Operator 2026-11-30: the public payment pages offer "Hướng dẫn sử dụng" for the transfer steps (started by hand).
    [Theory]
    [InlineData("Index.cshtml")]
    [InlineData("Collection.cshtml")]
    public void PaymentPagesOfferTheTransferGuide(string file)
    {
        var view = View("Pay", file);
        Assert.Contains("<script src=\"~/js/cp-tour.js\" asp-append-version=\"true\"></script>", view);
        Assert.Contains("data-cp-tour-start=\"pay-transfer\"", view);
        Assert.Contains("Hướng dẫn sử dụng", view);
        foreach (var anchor in new[] { "data-cp-apps-fill", "data-cp-apps-open", "data-cp-save-qr", "id=\"bankApps\"" }) Assert.Contains(anchor, view);
        Assert.Matches(new Regex(@"'pay-transfer': \{\s*version: \d+,"), Script);
        Assert.Contains("document.querySelector('dialog[open]') || document.body", Script);   // drawn above the open bank list
        // Steps inside the bank app show a drawing (operator 2026-11-30); the files ship with the app.
        foreach (var image in new[] { "scan-from-photo.svg", "confirm-transfer.svg" })
        {
            Assert.Contains($"image: '/img/tour/{image}'", Script);
            Assert.True(File.Exists(Path.Combine(Web, "wwwroot", "img", "tour", image)), image);
        }
    }

    [Fact]
    public void TourOffersBackNextAndMarkAsRead()
    {
        var script = Script;
        Assert.Contains("Quay lại", script);
        Assert.Contains("Tiếp (Enter)", script);
        Assert.Contains("Đánh dấu đã đọc, không hiển thị lại", script);
        Assert.Contains("aria-modal=\"true\"", script);
        Assert.Contains("document.addEventListener('ta:load', onPage);", script);       // soft navigation re-arms it
        Assert.Contains("document.addEventListener('ta:before-swap'", script);           // and closes it before the swap
        Assert.DoesNotContain("innerHTML = step", script);                               // step text goes in as text
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("TAPortal.sln not found above the test output folder.");
    }
}
