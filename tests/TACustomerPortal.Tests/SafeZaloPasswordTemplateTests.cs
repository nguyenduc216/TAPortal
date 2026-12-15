using TAPortal.Integrations.Notifications;
using static TACustomerPortal.Tests.SafeNotificationTests;

namespace TACustomerPortal.Tests;

// Operator 2026-11-30: T.A's approved ZNS template "Thông tin đăng nhập tài khoản" (customer_name, password, issued_time) is set
// in Admin on the SYSTEM Zalo OA channel; the temporary password goes by Zalo at Hóa đơn tự động sign-up and when T.A resets a
// customer account's password, and Admin can test it. No SQL, no Zalo.
public sealed class SafeZaloPasswordTemplateTests
{
    private static readonly Guid Actor = Guid.Parse("c0000000-0000-0000-0000-00000000000d");

    private static Dictionary<string, string?> Zalo(string? otp = null, string? pwd = null) => new()
    {
        ["appId"] = "1234567890", ["appSecret"] = "secret", ["refreshToken"] = "refresh",
        ["otpTemplateId"] = otp, ["passwordTemplateId"] = pwd
    };

    [Fact]
    public void OnlyTheSystemZaloChannelHasThePasswordTemplate()
    {
        var field = Assert.Single(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.System), f => f.Key == "passwordTemplateId");
        Assert.False(field.Secret);
        Assert.False(field.Required);
        Assert.Contains("customer_name, phone, password, issued_time", field.Help);
        Assert.DoesNotContain(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer), f => f.Key == "passwordTemplateId");

        var secrets = new Dictionary<string, string> { ["appSecret"] = "secret", ["refreshToken"] = "refresh" };
        List<string> Errors(string? pwd) => NotificationCatalog.Validate(NotificationChannelKind.ZaloOa,
            new Dictionary<string, string> { ["appId"] = "1234567890", ["passwordTemplateId"] = pwd ?? "" }.Where(p => p.Value != "").ToDictionary(), secrets, true, NotificationScope.System);
        Assert.Empty(Errors("674673"));                                  // the password template alone is enough to switch the channel on
        Assert.Contains("Mã mẫu ZNS mật khẩu tạm chỉ gồm chữ và số.", Errors("67 4673"));
    }

    [Fact]
    public void ParametersFollowTheApprovedTemplate()
    {
        var data = TemporaryPasswordZns.Data("  Công ty TNHH Thương mại Dịch vụ Minh Phát  ", "84912345678", "Ta@58291", new DateTime(2026, 11, 29, 2, 30, 0, DateTimeKind.Utc));
        Assert.Equal(["customer_name", "phone", "password", "issued_time"], data.Keys);
        Assert.Equal("0912345678", data["phone"]);                          // Zalo [CT_13]: name and phone identify the customer
        Assert.Equal("CTY TNHH TM Dịch vụ Minh Phát", data["customer_name"]);   // operator 2026-12-15: abbreviated to fit 30
        Assert.Equal("Ta@58291", data["password"]);
        Assert.Equal("09:30:00 29/11/2026", data["issued_time"]);
        Assert.Equal("Quý khách", TemporaryPasswordZns.Data(" ", "84912345678", "x", DateTime.UtcNow)["customer_name"]);
    }

    [Fact]
    public async Task TemporaryPasswordIsSentWithTheAdminTemplateOnly()
    {
        var store = new MemoryNotificationStore();
        var transport = new FakeTransport();
        var settings = new NotificationSettings(store, new PlainProtector(), transport, TimeProvider.System);

        Assert.Equal("Chưa cấu hình mẫu ZNS mật khẩu tạm.", await settings.SendTemporaryPasswordAsync("0912345678", "An", "Ta@58291"));
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], Zalo(otp: "674675"), [], Actor));
        Assert.Equal("Chưa cấu hình mẫu ZNS mật khẩu tạm.", await settings.SendTemporaryPasswordAsync("0912345678", "An", "Ta@58291"));
        Assert.Empty(transport.Sent);

        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], Zalo(otp: "674675", pwd: " 674673 "), [], Actor));
        Assert.Equal("674673", await settings.SystemPasswordTemplateIdAsync());
        Assert.Equal("Không có số điện thoại di động hợp lệ.", await settings.SendTemporaryPasswordAsync(null, "An", "Ta@58291"));
        Assert.Null(await settings.SendTemporaryPasswordAsync("0912 345 678", "Nguyễn Văn An", "Ta@58291"));
        var sent = Assert.Single(transport.Sent);
        Assert.Equal(("84912345678", NotificationScope.System, NotificationChannelKind.ZaloOa), (sent.Recipient, sent.Scope, sent.Channel));
        Assert.Equal("Ta@58291", sent.TemplateData!["password"]);
        Assert.Equal("Nguyễn Văn An", sent.TemplateData["customer_name"]);
        Assert.Equal("0912345678", sent.TemplateData["phone"]);

        // A channel switched off sends nothing.
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, false, [], Zalo(pwd: "674673"), [], Actor));
        Assert.NotNull(await settings.SendTemporaryPasswordAsync("0912345678", "An", "Ta@58291"));
        Assert.Single(transport.Sent);
    }

    [Fact]
    public async Task AdminTestSendsASamplePassword()
    {
        var store = new MemoryNotificationStore();
        var transport = new FakeTransport();
        var settings = new NotificationSettings(store, new PlainProtector(), transport, TimeProvider.System);
        Assert.StartsWith("Chưa có mã mẫu ZNS mật khẩu tạm", await settings.TestPasswordAsync("0912345678"));

        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], Zalo(pwd: "674673"), [], Actor));
        Assert.StartsWith("Vui lòng nhập số điện thoại", await settings.TestPasswordAsync("123"));
        var result = await settings.TestPasswordAsync("0912345678");
        Assert.StartsWith("Gửi thử mật khẩu tạm thành công tới 0912345678", result);
        var sent = Assert.Single(transport.Sent);
        Assert.Matches("^Thu[0-9]{5}@$", sent.TemplateData!["password"]);
        Assert.Contains(sent.TemplateData["password"], result);
    }

    [Fact]
    public void SignUpAdminResetAndAdminTestUseTheTemplate()
    {
        var root = RepoRoot();
        string Read(params string[] path) => File.ReadAllText(Path.Combine([root, "src", .. path]));
        Assert.Contains("SendTemporaryPasswordAsync(vm.Phone", Read("TACustomerPortal.Web", "Controllers", "AccountController.cs"));
        Assert.Contains("data-cp-signup-zalo", Read("TACustomerPortal.Web", "Views", "Account", "RegisterDone.cshtml"));
        Assert.Contains("SendTemporaryPasswordAsync(account.Phone", Read("TAPortal.Web", "Controllers", "PortalControllers.cs"));
        Assert.Contains("data-ta-temp-password-zalo", Read("TAPortal.Web", "Views", "Customers", "PortalAccounts.cshtml"));
        var view = Read("TAPortal.Web", "Views", "NotificationSettings", "Index.cshtml");
        Assert.Contains("data-ns-test-password", view);
        Assert.Contains("value=\"password\"", view);
        Assert.Contains("\"password\" => await settings.TestPasswordAsync", Read("TAPortal.Web", "Controllers", "NotificationSettingsController.cs"));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TAPortal.sln not found");
    }
}
