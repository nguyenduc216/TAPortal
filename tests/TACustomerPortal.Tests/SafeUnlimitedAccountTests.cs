using TAPortal.Shared;
using Xunit;

namespace TACustomerPortal.Tests;

// Operator 2026-12-03: T.A Admin sets a customer as unlimited (T.A itself, or on request); the count of transactions left
// sits under the account name, and an unlimited customer reads "Không giới hạn".
public sealed class SafeUnlimitedAccountTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }

    private sealed class NoStore : IServicePackageStore
    {
        public Task<IReadOnlyList<ServicePackage>> PackagesAsync(bool activeOnly) => throw new NotSupportedException();
        public Task<ServicePackage?> PackageAsync(Guid id) => throw new NotSupportedException();
        public Task<(ServicePackageSaveOutcome Outcome, Guid? Id)> SavePackageAsync(Guid? id, ServicePackageInput input, Guid actor) => throw new NotSupportedException();
        public Task<ServicePackageSaveOutcome> SetPackageActiveAsync(Guid id, bool active, Guid actor) => throw new NotSupportedException();
        public Task<IReadOnlyList<ServicePurchase>> PurchasesAsync(Guid? customerId, string? status, int take = 500) => throw new NotSupportedException();
        public Task<ServicePurchase?> PurchaseAsync(Guid id, Guid? customerId = null) => throw new NotSupportedException();
        public Task<ServiceBalance> BalanceAsync(Guid customerId) => throw new NotSupportedException();
        public Task<(ServicePurchaseOutcome Outcome, ServicePurchase? Purchase)> RequestAsync(Guid customerId, Guid packageId, string via, Guid actor) => throw new NotSupportedException();
        public Task<ServicePurchaseOutcome> ConfirmPaidAsync(Guid id, decimal paidAmount, string method, string? reference, Guid actor) => throw new NotSupportedException();
        public Task<ServicePurchaseOutcome> CancelAsync(Guid id, Guid? customerId, string? reason, Guid actor) => throw new NotSupportedException();
    }

    [Fact]
    public async Task NobodyIsUnlimitedUnlessAdminSetsIt()
    {
        IServicePackageStore store = new NoStore();
        Assert.False(await store.IsUnlimitedAsync(Guid.NewGuid()));
        var shared = File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Shared", "ServicePackages.cs"));
        Assert.DoesNotContain("4020032682", shared);                       // no hard-coded company: a setting per customer
        Assert.Contains("UnlimitedTransactions", shared);
        // EXEC('...') takes no parameters: the read goes through sp_executesql (it broke the admin "Gói dịch vụ" tab once).
        Assert.Contains("EXEC sp_executesql N'SELECT CAST(ISNULL((SELECT UnlimitedTransactions", shared);
        Assert.DoesNotContain("EXEC(N'SELECT ISNULL((SELECT UnlimitedTransactions", shared);
    }

    [Fact]
    public void AdminTogglesItAndTheCountIsUnderTheAccountName()
    {
        var root = Root();
        var admin = File.ReadAllText(Path.Combine(root, "src", "TAPortal.Web", "Views", "Customers", "ServicePackages.cshtml"));
        Assert.Contains("asp-action=\"SetUnlimited\"", admin);
        Assert.Contains("Không giới hạn lượt giao dịch", admin);
        var layout = File.ReadAllText(Path.Combine(root, "src", "TACustomerPortal.Web", "Views", "Shared", "_Layout.cshtml"));
        Assert.DoesNotContain("cp-chip cp-quota", layout);
        Assert.Contains("IsUnlimitedAsync", layout);
        Assert.Contains("Không giới hạn lượt GD", layout);
    }
}
