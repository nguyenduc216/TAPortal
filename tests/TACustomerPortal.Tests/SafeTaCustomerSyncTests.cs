using Microsoft.Extensions.Configuration;
using TAPortal.Shared;
using Xunit;

namespace TACustomerPortal.Tests;

/// <summary>Operator 2026-12-03: T.A Portal's customers and the buyers of T.A's account on Hóa đơn tự động kept in step both ways.</summary>
public sealed class SafeTaCustomerSyncTests
{
    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "TAPortal.sln"))) root = root.Parent!;
        return root.FullName;
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([Root(), .. parts]));

    [Fact]
    public void TheSellerIsTaUnlessConfigured()
    {
        Assert.Equal("TVGPTA", TaCustomerSync.SellerCode(new ConfigurationBuilder().Build()));
        var custom = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["TaCustomerSync:SellerCode"] = " ABC " }).Build();
        Assert.Equal("ABC", TaCustomerSync.SellerCode(custom));
    }

    [Theory]
    [InlineData("4202 062 905", null, "4202062905")]
    [InlineData(null, " 040089023747 ", "040089023747")]
    [InlineData("4201881771-001", "040089023747", "4201881771-001")]
    [InlineData(" ", null, null)]
    public void TheKeyIsTheTaxCodeElseTheCccd(string? tax, string? identity, string? expected) =>
        Assert.Equal(expected, TaCustomerSync.Key(tax, identity));

    [Theory]
    [InlineData("0366 699 961", "0366699961")]
    [InlineData("+84 971 929 331", "0971929331")]
    [InlineData("84971929331", "0971929331")]
    [InlineData("12345", null)]
    [InlineData(null, null)]
    public void PhonesCompareByTheirDigits(string? phone, string? expected) => Assert.Equal(expected, TaCustomerSync.Phone(phone));

    [Theory]
    [InlineData("HOUSEHOLD", null, "HOUSEHOLD")]
    [InlineData(null, "4202062905", "BUSINESS")]
    [InlineData(null, "4201881771-001", "BUSINESS")]
    [InlineData(null, "040089023757", "INDIVIDUAL")]
    [InlineData(null, null, "INDIVIDUAL")]
    public void BuyerTypesBecomeCustomerTypes(string? buyerType, string? key, string expected) => Assert.Equal(expected, TaCustomerSync.CustomerType(buyerType, key));

    [Fact]
    public void CustomerTypesBecomeBuyerTypesAndCccdGoesToTheIdentityField()
    {
        Assert.Equal("BUSINESS", TaCustomerSync.BuyerType("BUSINESS"));
        Assert.Equal("BUSINESS", TaCustomerSync.BuyerType("PRIVATE"));
        Assert.Equal("INDIVIDUAL", TaCustomerSync.BuyerType("INDIVIDUAL"));
        Assert.True(TaCustomerSync.IsIdentity("040089023747", "INDIVIDUAL"));
        Assert.False(TaCustomerSync.IsIdentity("040089023747", "HOUSEHOLD"));
        Assert.False(TaCustomerSync.IsIdentity("4202062905", "INDIVIDUAL"));
    }

    [Fact]
    public void TheCustomerNameIsTheLegalNameWhenThereIsOne()
    {
        Assert.Equal("Công ty TNHH A", TaCustomerSync.CustomerName("A", " Công ty TNHH A "));
        Assert.Equal("Chị Hoa", TaCustomerSync.CustomerName("Chị Hoa", null));
        Assert.Equal(250, TaCustomerSync.CustomerName(new string('x', 300), null).Length);
    }

    [Fact]
    public void Migration102AddsTheLinkWithVerifyAndRollback()
    {
        var migration = Source("database", "migrations", "102-ta-customer-links.sql");
        Assert.Contains("LinkedCustomerId uniqueidentifier NULL", migration);
        Assert.Contains("REFERENCES dbo.Customers(Id)", migration);
        Assert.Contains("UX_CB_Customer_Linked", migration);
        Assert.Contains("IF DB_NAME() <> N'TAPortalSys'", migration);
        Assert.Contains("VERIFY_STATUS=", Source("database", "scripts", "189-verify-ta-customer-links.sql"));
        Assert.Contains("DROP COLUMN LinkedCustomerId", Source("database", "scripts", "190-rollback-ta-customer-links.sql"));
    }

    [Fact]
    public void EverySaveOnEitherSideIsSynced()
    {
        Assert.Contains("TaCustomerSync.TryBuyerChangedAsync(configuration, customerId, buyerId, actor)", Source("src", "TACustomerPortal.Web", "Services", "PaymentStore.cs"));
        Assert.Contains("TaCustomerSync.TryCustomerChangedAsync(configuration, customerId, userId)", Source("src", "TACustomerPortal.Web", "Services", "SignupStore.cs"));
        Assert.Contains("TaCustomerSync.TryCustomerChangedAsync(configuration, vm.Id, actorId)", Source("src", "TAPortal.Web", "Services", "CustomerAdminStore.cs"));
        Assert.Contains("AddHostedService<TAPortal.Webhooks.TaCustomerSyncWorker>", Source("src", "TAPortal.Webhooks", "Program.cs"));
        var sync = Source("src", "TAPortal.Shared", "TaCustomerSync.cs");
        // Only T.A's own buyers, never the account's active state, and an audit row for every change.
        Assert.Contains("SellerIdAsync(cn, tx, sellerCode, ct) == sellerId", sync);
        Assert.DoesNotContain("IsActive=@", sync);
        Assert.Contains("AuditSql.WriteOrThrowAsync", sync);
    }

    [Fact]
    public void AdminListMarksAndFiltersTheCompaniesUsingHoaDonTuDong()
    {
        var view = Source("src", "TAPortal.Web", "Views", "Customers", "Index.cshtml");
        Assert.Contains("Dùng Hóa đơn tự động", view);
        Assert.Contains("asp-route-filter=\"invoice\"", view);
        Assert.Contains("x.UsesInvoice", view);
        Assert.Contains("CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1", Source("src", "TAPortal.Web", "Services", "PortalDb.cs"));
    }

    [Fact]
    public void SelfRegisteredCompaniesAreNeverWrittenFromTaPortalOrTheBuyerList()
    {
        var sync = Source("src", "TAPortal.Shared", "TaCustomerSync.cs");
        Assert.Contains("if (c.Workspace)", sync);
        var store = Source("src", "TAPortal.Web", "Services", "CustomerAdminStore.cs");
        Assert.Contains("if (before.SelfRegistered)", store);
        var import = Source("src", "TAPortal.Web", "Services", "CustomerImportStore.cs");
        Assert.Contains("if (!selfRegistered)", import);
    }

    [Fact]
    public void PackageActivationReusesTheUnownedCustomerOfTheBuyer()
    {
        var sales = Source("src", "TAPortal.Webhooks", "PackageSales.cs");
        Assert.Contains("b.LinkedCustomerId FROM dbo.CustomerOrders o", sales);
        Assert.Contains("(\"existingCustomer\", reuse is not null)", sales);
    }
}
