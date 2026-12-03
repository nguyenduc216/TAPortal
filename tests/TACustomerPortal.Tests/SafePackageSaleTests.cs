extern alias webhooks;
using Microsoft.Extensions.Logging.Abstractions;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Shared;
using Xunit;
using Activator = webhooks::TAPortal.Webhooks.PackageSaleActivator;
using Account = webhooks::TAPortal.Webhooks.PackageSaleAccount;
using Line = webhooks::TAPortal.Webhooks.PackageSaleLine;
using Order = webhooks::TAPortal.Webhooks.PackageSaleOrder;
using Signup = webhooks::TAPortal.Webhooks.PackageSaleSignup;
using Text = webhooks::TAPortal.Webhooks.PackageSaleText;

namespace TACustomerPortal.Tests;

// Operator 2026-12-03: T.A's package product paid through the Zalo OA sale page activates the package on the buyer's account
// (found by tax code or phone, else created), and the buyer gets the sign-in details and the invoice link on Zalo with buttons.
public sealed class SafePackageSaleTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private static readonly Guid Seller = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private sealed class Store(MemoryServicePackageStore packages) : webhooks::TAPortal.Webhooks.IPackageSaleStore
    {
        public List<Order> Paid { get; } = [];
        public Dictionary<Guid, (string Status, Account? Account, bool Created, string? Purchases, string? Note)> Rows { get; } = [];
        public List<(Account Account, string? Tax, string? Phone)> Accounts { get; } = [];
        public List<Signup> Signups { get; } = [];
        public List<OrderEvent> Events { get; } = [];

        public Task<IReadOnlyList<Order>> PaidOrdersAsync(IReadOnlySet<string> sellerTaxCodes, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Order>>(Paid.Where(o => !Rows.ContainsKey(o.OrderId)).ToList());
        public Task<bool> ClaimAsync(Guid orderId, Guid sellerCustomerId, CancellationToken ct = default) =>
            Task.FromResult(Rows.TryAdd(orderId, ("CLAIMED", null, false, null, null)));
        public Task<Account?> FindAccountAsync(string? taxCode, string? phone, CancellationToken ct = default) =>
            Task.FromResult(taxCode is not null ? Accounts.FirstOrDefault(a => a.Tax == taxCode).Account : Accounts.FirstOrDefault(a => phone is not null && a.Phone == phone).Account);
        public Task<(Account? Account, string? Error)> CreateAccountAsync(Signup signup, CancellationToken ct = default)
        {
            Signups.Add(signup);
            var account = new Account(Guid.NewGuid(), Guid.NewGuid(), signup.Phone ?? signup.TaxCode!, signup.CompanyName);
            packages.Customers[account.CustomerId] = ("KH-NEW", signup.CompanyName);
            Accounts.Add((account, signup.TaxCode, signup.Phone));
            return Task.FromResult<(Account?, string?)>((account, null));
        }
        public Task FinishAsync(Guid orderId, string status, Account? account, bool created, string? purchases, string? note, CancellationToken ct = default)
        {
            Rows[orderId] = (status, account, created, purchases, note);
            return Task.CompletedTask;
        }
        public Task LogAsync(OrderEvent e, CancellationToken ct = default) { Events.Add(e); return Task.CompletedTask; }
    }

    private sealed class Messenger : webhooks::TAPortal.Webhooks.IPackageSaleMessenger
    {
        public List<(string Phone, string Text, IReadOnlyList<ZaloOaButton> Buttons)> Sent { get; } = [];
        public List<(string Phone, string Password)> Zns { get; } = [];
        public bool ChatClosed { get; set; }
        public Task<IReadOnlySet<string>> SellerTaxCodesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "4020032682" });
        public Task<string?> SendAsync(string phone, string text, IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct = default)
        {
            if (ChatClosed) return Task.FromResult<string?>("Số này chưa tương tác với Zalo OA trong 7 ngày");
            Sent.Add((phone, text, buttons));
            return Task.FromResult<string?>(null);
        }
        public Task<string?> SendPasswordAsync(string phone, string name, string password, CancellationToken ct = default) { Zns.Add((phone, password)); return Task.FromResult<string?>(null); }
        public string LoginUrl => "https://app.hoadontudong.vn/account/login";
        public string PayUrl(string token) => "https://app.hoadontudong.vn/pay/" + token;
    }

    private static (Activator Activator, Store Store, Messenger Messenger, MemoryServicePackageStore Packages, ServicePackage Basic) Make()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 3, 3, 0, 0, TimeSpan.Zero));
        var packages = new MemoryServicePackageStore(clock);
        var basic = packages.Add("CO-BAN", "TRANSACTION", 0, 1000, 499_000m, 365);
        var store = new Store(packages);
        var messenger = new Messenger();
        return (new Activator(store, packages, messenger, clock, NullLogger<Activator>.Instance), store, messenger, packages, basic);
    }

    private static Order Paid(Guid package, string? tax = null, string? phone = "0912345678", decimal quantity = 1) =>
        new(Guid.NewGuid(), Seller, "DH261203-0001", "tok_1", "Nguyễn Văn A", tax is null ? null : "CÔNG TY TNHH THỬ NGHIỆM", tax, phone, phone, null, "Hà Nội",
            tax is null ? "INDIVIDUAL" : "BUSINESS", [new Line(package, quantity, 499_000m * quantity)]);

    [Fact]
    public async Task ANewBuyerGetsAnAccountThePackageAndTheSignInDetailsWithButtons()
    {
        var (activator, store, messenger, packages, basic) = Make();
        var order = Paid(basic.Id, tax: "0101234567");
        store.Paid.Add(order);

        Assert.Equal(1, await activator.RunOnceAsync());
        var signup = Assert.Single(store.Signups);
        Assert.Equal(("0101234567", "CÔNG TY TNHH THỬ NGHIỆM", "BUSINESS", "0912345678"), (signup.TaxCode, signup.CompanyName, signup.CustomerType, signup.Phone));
        Assert.StartsWith("PBKDF2$", signup.PasswordHash);
        var account = store.Accounts[0].Account;
        var purchase = Assert.Single(packages.Purchases);
        Assert.Equal((account.CustomerId, ServicePurchaseStatus.Paid, 1000, "DH261203-0001"), (purchase.CustomerId, purchase.Status, purchase.TransactionsRemaining, purchase.PaymentReference));

        var (phone, text, buttons) = Assert.Single(messenger.Sent);
        Assert.Equal("0912345678", phone);
        Assert.Contains("Đã kích hoạt Gói CO-BAN cho tài khoản Hóa đơn tự động của CÔNG TY TNHH THỬ NGHIỆM", text);
        Assert.Contains("Tên đăng nhập: 0912345678", text);
        var password = System.Text.RegularExpressions.Regex.Match(text, "Mật khẩu tạm: (\\S+)").Groups[1].Value;
        Assert.True(new PasswordService().Verify(password, signup.PasswordHash));
        Assert.Equal([new("Đăng nhập Hóa đơn tự động", "https://app.hoadontudong.vn/account/login"), new ZaloOaButton("Xem hóa đơn", "https://app.hoadontudong.vn/pay/tok_1#invoice")], buttons);

        var row = store.Rows[order.OrderId];
        Assert.Equal(("DONE", true, purchase.PurchaseNo), (row.Status, row.Created, row.Purchases));
        // The order history keeps the message without the password.
        var e = Assert.Single(store.Events);
        Assert.Equal((OrderEventKinds.PackageActivated, true), (e.Kind, e.Ok));
        Assert.DoesNotContain(password, e.Content);
        Assert.Contains("Xem hóa đơn: https://app.hoadontudong.vn/pay/tok_1#invoice", e.Content);

        Assert.Equal(0, await activator.RunOnceAsync());                     // once per order
        Assert.Single(packages.Purchases);
    }

    [Fact]
    public async Task TheSignInNameChosenOnTheSalePageIsPassedOn()
    {
        var (activator, store, messenger, _, basic) = Make();
        store.Paid.Add(Paid(basic.Id) with { Username = "anhtuan.ta" });
        await activator.RunOnceAsync();
        Assert.Equal("anhtuan.ta", Assert.Single(store.Signups).Username);
    }

    [Fact]
    public async Task AnExistingAccountGetsThePackageWithoutANewPassword()
    {
        var (activator, store, messenger, packages, basic) = Make();
        var existing = new Account(Guid.Parse("b0000000-0000-0000-0000-00000000000b"), Guid.NewGuid(), "congtyb", "Công ty B");
        store.Accounts.Add((existing, null, "0912345678"));
        store.Paid.Add(Paid(basic.Id, quantity: 2));                           // no tax code: found by the phone

        Assert.Equal(1, await activator.RunOnceAsync());
        Assert.Empty(store.Signups);
        Assert.Equal(2, packages.Purchases.Count(p => p.CustomerId == existing.CustomerId && p.Status == ServicePurchaseStatus.Paid));
        var text = Assert.Single(messenger.Sent).Text;
        Assert.Contains("Gói đã được cộng vào tài khoản hiện có của bạn: congtyb", text);
        Assert.DoesNotContain("Mật khẩu tạm", text);
    }

    [Fact]
    public async Task WhenTheChatIsClosedTheTemporaryPasswordGoesByZns()
    {
        var (activator, store, messenger, _, basic) = Make();
        messenger.ChatClosed = true;
        var order = Paid(basic.Id);
        store.Paid.Add(order);

        await activator.RunOnceAsync();
        var (phone, password) = Assert.Single(messenger.Zns);
        Assert.Equal("0912345678", phone);
        Assert.True(new PasswordService().Verify(password, store.Signups[0].PasswordHash));
        Assert.Contains("đã gửi mật khẩu tạm qua ZNS", store.Rows[order.OrderId].Note);
        Assert.Equal("INDIVIDUAL", store.Signups[0].CustomerType);
    }

    [Fact]
    public async Task AnOrderWithoutPhoneOrTaxCodeIsLeftToStaff()
    {
        var (activator, store, _, packages, basic) = Make();
        var order = Paid(basic.Id, phone: null);
        store.Paid.Add(order);
        Assert.Equal(0, await activator.RunOnceAsync());
        Assert.Equal("FAILED", store.Rows[order.OrderId].Status);
        Assert.Empty(packages.Purchases);
        Assert.False(Assert.Single(store.Events).Ok);
    }

    [Theory]
    [InlineData("Xin chào", true)]
    [InlineData("xin chao shop", true)]
    [InlineData("Cần HỖ TRỢ gấp", true)]
    [InlineData("tư vấn giúp mình gói thuế", true)]
    [InlineData("tu van", true)]
    [InlineData("chào bạn", false)]
    [InlineData("HD-0912345678", false)]
    public void HelpWordsOpenTheConsultationAgain(string text, bool help)
    {
        Assert.Equal(help, ZaloOaChatText.IsHelpRequest(text));
        Assert.Equal(help ? 0 : null, ZaloOaChatText.MenuChoice(text));
    }

    [Fact]
    public void WithoutACompanyNameTheSignInNameIsGAndThePhone() => Assert.Equal("g0912345678", UsernameRules.FromPhone("0912345678"));

    [Theory]
    [InlineData("CÔNG TY TNHH TƯ VẤN GIẢI PHÁP T.A", "tuvangiaiphapta")]
    [InlineData("Hộ kinh doanh Quán Bà Tư", "quanbatu")]
    [InlineData("Nguyễn Văn A", "nguyenvana")]
    [InlineData("Công ty", "")]
    [InlineData(null, "")]
    public void TheSignInNameFollowsTheCompanyName(string? name, string expected) => Assert.Equal(expected, UsernameRules.FromCompany(name));

    [Theory]
    [InlineData("84912345678", "0912345678")]
    [InlineData("0912 345 678", "0912345678")]
    [InlineData("12345", null)]
    public void PhonesAreLocalMobileNumbers(string raw, string? expected) => Assert.Equal(expected, Text.Phone(raw));
}
