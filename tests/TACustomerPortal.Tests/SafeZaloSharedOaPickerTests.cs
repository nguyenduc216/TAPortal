namespace TACustomerPortal.Tests;

// Operator 2026-11-30: Admin picks the companies that share T.A's Zalo OA from typed suggestions (name or tax code) and sees
// them as a list; the channel still saves the tax codes (comma separated) that NotificationCatalog validates. No SQL, no browser.
public sealed class SafeZaloSharedOaPickerTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root(), .. parts]));

    [Fact]
    public void TheFieldIsAPickerThatPostsTheTaxCodes()
    {
        var view = Read("src", "TAPortal.Web", "Views", "NotificationSettings", "Index.cshtml");
        var picker = view[view.IndexOf("f.Key == \"sharedTaxCodes\"", StringComparison.Ordinal)..view.IndexOf("else if (f.Key == \"templateData\")", StringComparison.Ordinal)];
        Assert.Contains("data-ns-companies", picker);
        Assert.Contains("type=\"hidden\" name=\"f_@f.Key\"", picker);                 // the value the server validates and saves
        Assert.Contains("data-ns-companies-picked", picker);                         // the chosen companies, one chip each
        Assert.Contains("data-ns-companies-remove", picker);
        Assert.Contains("role=\"combobox\"", picker);
        Assert.Contains("data-tax=\"@co.TaxCode\" data-name=\"@co.Name\"", picker);   // suggestions by name and tax code
        Assert.Contains("~/js/ta-notify.js", view);
        // The old "comma separated" help is replaced by the picker's own hint.
        Assert.Contains("f.Key != \"sharedTaxCodes\"", view);
    }

    [Fact]
    public void TheScriptKeepsTheHiddenTaxCodesInStepWithTheList()
    {
        var js = Read("src", "TAPortal.Web", "wwwroot", "js", "ta-notify.js");
        Assert.Contains("[data-ns-companies-value]').value = codes.join(', ')", js);
        Assert.Contains("/^[0-9]{10}(-[0-9]{3})?$/", js);                            // same rule as NotificationCatalog.TaxCodes
        Assert.Contains("taken.has(o.dataset.tax)", js);                             // a chosen company is not suggested again
        Assert.Contains("event.preventDefault();\n            const active", js.Replace("\r\n", "\n")); // Enter never submits the form
        Assert.DoesNotContain("innerHTML", js);                                      // company names are text, never markup
    }

    [Fact]
    public void TheSuggestionsAreTheCompaniesWithAnInvoiceAccountReadOnly()
    {
        var source = Read("src", "TAPortal.Web", "Services", "SharedOaCompanies.cs");
        var sql = source[source.IndexOf("List = \"\"\"", StringComparison.Ordinal)..source.IndexOf("ORDER BY", StringComparison.Ordinal)];
        Assert.Contains("dbo.CustomerPortalMemberships", sql);
        Assert.Contains("c.IsDeleted=0", sql);
        Assert.Contains("m.IsActive=1", sql);
        Assert.Contains("TaxCode IS NOT NULL", sql);
        foreach (var verb in new[] { "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC" })
            Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex($@"{verb}", System.Text.RegularExpressions.RegexOptions.IgnoreCase), sql);
        Assert.Contains("AddScoped<ISharedOaCompanyStore, SqlSharedOaCompanyStore>", Read("src", "TAPortal.Web", "Program.cs"));
        // A database error leaves the suggestions empty; the saved companies still show by tax code.
        Assert.Contains("SHARED_OA_COMPANIES_UNAVAILABLE", Read("src", "TAPortal.Web", "Controllers", "NotificationSettingsController.cs"));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
