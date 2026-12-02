using TAPortal.Shared;
using Xunit;

namespace TACustomerPortal.Tests;

// Operator 2026-12-03: T.A's own company is never limited by transactions; the count sits under the account name.
public sealed class SafeUnlimitedAccountTests
{
    [Fact]
    public void OnlyTAsOwnCompanyIsUnlimited()
    {
        Assert.True(ServicePackageRules.IsUnlimited("4020032682"));
        Assert.True(ServicePackageRules.IsUnlimited(" 4020032682 "));
        Assert.False(ServicePackageRules.IsUnlimited("0101234567"));
        Assert.False(ServicePackageRules.IsUnlimited(null));
    }

    [Fact]
    public void TheCountIsUnderTheAccountNameNotAChip()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        var layout = File.ReadAllText(Path.Combine(dir!.FullName, "src", "TACustomerPortal.Web", "Views", "Shared", "_Layout.cshtml"));
        Assert.DoesNotContain("cp-chip cp-quota", layout);
        Assert.Contains("lượt GD", layout);
        Assert.Contains("Không giới hạn lượt GD", layout);
    }
}
