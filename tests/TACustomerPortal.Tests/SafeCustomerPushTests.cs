using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Tests;

// Operator 2026-11-30: the e-invoice portal installs as an app (manifest + service worker, "Tải ứng dụng" on the login page and
// in the settings) and shows system notifications when money reaches an order or a transaction needs staff (web push).
public sealed class SafeCustomerPushTests
{
    private static readonly string Web = Path.Combine(RepoRoot(), "src", "TACustomerPortal.Web");
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([Web, .. path]));

    /// <summary>The browser side of RFC 8291: decrypting what the server sent proves the server encrypted it right.</summary>
    private static byte[] Decrypt(byte[] body, ECDiffieHellman ua, byte[] auth)
    {
        var salt = body[..16];
        Assert.Equal(4096u, BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16)));
        int idLen = body[20];
        var asPublic = body[21..(21 + idLen)];
        var cipher = body[(21 + idLen)..];
        var up = ua.ExportParameters(false);
        byte[] uaPublic = [0x04, .. up.Q.X!, .. up.Q.Y!];
        using var server = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = asPublic[1..33], Y = asPublic[33..65] } });
        var shared = ua.DeriveRawSecretAgreement(server.PublicKey);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. uaPublic, .. asPublic]);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());
        var plain = new byte[cipher.Length - 16];
        using (var gcm = new AesGcm(cek, 16)) gcm.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
        Assert.Equal(0x02, plain[^1]);   // last-record delimiter
        return plain[..^1];
    }

    [Fact]
    public void ThePayloadDecryptsOnTheDevice()
    {
        using var ua = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = ua.ExportParameters(false);
        var auth = RandomNumberGenerator.GetBytes(16);
        var sub = new CustomerPushSubscription("https://fcm.googleapis.com/fcm/send/abc", CustomerPushCrypto.B64([0x04, .. p.Q.X!, .. p.Q.Y!]), CustomerPushCrypto.B64(auth));
        Assert.True(CustomerPushCrypto.Valid(sub));
        var text = "{\"title\":\"Đã nhận 2.160.000 ₫\"}"u8.ToArray();
        Assert.Equal(text, Decrypt(CustomerPushCrypto.Encrypt(sub, text), ua, auth));
    }

    [Fact]
    public void TheVapidHeaderIsSignedForThePushService()
    {
        var keys = CustomerPushVapid.Create();
        var header = CustomerPushCrypto.Vapid(keys, "https://fcm.googleapis.com/fcm/send/abc", CustomerPushSender.Subject, DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
        Assert.EndsWith(", k=" + keys.PublicKey, header);
        var jwt = header["vapid t=".Length..header.IndexOf(',')];
        var parts = jwt.Split('.');
        var claims = JsonDocument.Parse(CustomerPushCrypto.FromB64(parts[1])).RootElement;
        Assert.Equal("https://fcm.googleapis.com", claims.GetProperty("aud").GetString());
        Assert.Equal(1_800_000_000 + 12 * 3600, claims.GetProperty("exp").GetInt64());
        Assert.Equal("https://hoadontudong.vn", claims.GetProperty("sub").GetString());
        var pub = CustomerPushCrypto.FromB64(keys.PublicKey);
        using var verify = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = pub[1..33], Y = pub[33..65] } });
        Assert.True(verify.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), CustomerPushCrypto.FromB64(parts[2]), HashAlgorithmName.SHA256));
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/fcm/send/x", true)]      // not https
    [InlineData("https://fcm.googleapis.com/fcm/send/x", false)]    // key too short
    [InlineData("https://10.0.0.5/x", true)]                         // not a browser push service
    [InlineData("https://evil.example/fcm.googleapis.com", true)]
    public void BadSubscriptionsAreRefused(string endpoint, bool goodKey)
    {
        var key = goodKey ? CustomerPushCrypto.B64([0x04, .. new byte[64]]) : CustomerPushCrypto.B64(new byte[10]);
        Assert.False(CustomerPushCrypto.Valid(new(endpoint, key, CustomerPushCrypto.B64(new byte[16]))));
    }

    private static NotifiableTransaction Tx(string status, Guid? order, string? orderNo) => new(7, status, null, null, 2_160_000, "DH2611300001", "VQR1", DateTime.UtcNow,
        Guid.NewGuid(), "Tư vấn giải pháp T.A", order, orderNo, 2_160_000, 2_160_000, TingeeOrderStatus.Paid, "Công ty Sen", null, null);

    [Fact]
    public void MoneyOnAnOrderOpensTheOrderAndOthersOpenTheTransactions()
    {
        var order = Guid.NewGuid();
        var paid = CustomerPushSender.For(Tx(PaymentTxStatus.Matched, order, "DH261130-0001"))!;
        Assert.StartsWith("Tiền về +2.160.000", paid.Title);
        Assert.Contains("Đơn DH261130-0001 · Công ty Sen", paid.Body);
        Assert.Equal($"/Orders/Details/{order}", paid.Url);
        Assert.Equal("tx-7", paid.Tag);
        var unmatched = CustomerPushSender.For(Tx(PaymentTxStatus.Unmatched, null, null))!;
        Assert.StartsWith("Tiền về +2.160.000", unmatched.Title);   // a standee payment without an order is money arriving too
        Assert.Contains("Nội dung: DH2611300001", unmatched.Body);
        Assert.Equal("/Transactions", unmatched.Url);
    }

    [Fact]
    public void ThePortalIsAnInstallableAppWithAnInstallButton()
    {
        var manifest = JsonDocument.Parse(Read("wwwroot", "manifest.webmanifest")).RootElement;
        Assert.Equal("standalone", manifest.GetProperty("display").GetString());
        Assert.Equal("/", manifest.GetProperty("start_url").GetString());
        foreach (var icon in manifest.GetProperty("icons").EnumerateArray())
            Assert.True(File.Exists(Path.Combine(Web, "wwwroot", icon.GetProperty("src").GetString()!.TrimStart('/'))));
        var sw = Read("wwwroot", "sw.js");
        Assert.Contains("addEventListener('push'", sw);
        Assert.Contains("addEventListener('notificationclick'", sw);
        Assert.DoesNotContain("caches.", sw);   // never serves a stale signed-in page
        // Operator 2026-11-30: an open page also shows the push inside the page (sw.js -> postMessage -> customer.js toast).
        Assert.Contains("postMessage({ type: 'cp-push'", sw);
        Assert.Contains("<link rel=\"manifest\" href=\"~/manifest.webmanifest\" />", Read("Views", "Shared", "_Layout.cshtml"));
        // "Tải ứng dụng" outside the login form, and in the settings (personal page, notification settings).
        var login = Read("Views", "Account", "Login.cshtml");
        Assert.True(login.IndexOf("<partial name=\"_AppInstall\" model=\"@(\"login\")\" />", StringComparison.Ordinal) > login.IndexOf("</form>", StringComparison.Ordinal));
        Assert.Contains("_AppInstall\" model=\"@(\"settings\")", Read("Views", "Profile", "Personal.cshtml"));
        Assert.Contains("_AppInstall\" model=\"@(\"settings\")", Read("Views", "Notifications", "Index.cshtml"));
        var partial = Read("Views", "Shared", "_AppInstall.cshtml");
        foreach (var hook in new[] { "data-cp-app-install", "data-cp-app-ios", "data-cp-push-on", "data-cp-push-off", "data-cp-push-test", "Html.AntiForgeryToken()" })
            Assert.Contains(hook, partial);
        // Operator 2026-11-30: a banner offers push on Chrome once signed in; the account switch turns push off everywhere.
        var layout = Read("Views", "Shared", "_Layout.cshtml");
        Assert.Contains("data-cp-push-banner hidden", layout);
        Assert.Contains("data-cp-push-later", layout);
        Assert.Contains("data-cp-push-account", partial);
        Assert.Contains("Url.Action(\"AccountPush\", \"App\")", partial);
        var store = File.ReadAllText(Path.Combine(RepoRoot(), "src", "TAPortal.Integrations", "Notifications", "CustomerPush.cs"));
        Assert.Contains("NOT EXISTS (SELECT 1 FROM dbo.CustomerPushPreferences p WHERE p.UserId=s.UserId AND p.PushEnabled=0)", store);
        Assert.Contains("CREATE TABLE dbo.CustomerPushPreferences", File.ReadAllText(Path.Combine(RepoRoot(), "database", "migrations", "076-web-push.sql")));
        var js = Read("wwwroot", "js", "customer.js");
        Assert.Contains("Notification.permission !== \"default\" || later()", js);
        // Operator 2026-11-30: the answer is kept for the account ("Để sau" or turned on anywhere): no device asks again.
        Assert.Contains("if (!state.enabled || state.asked) { remember(); return; }", js);
        Assert.Contains("data-asked-url=\"@Url.Action(\"PushAsked\", \"App\")\"", layout);
        Assert.Contains("OR EXISTS (SELECT 1 FROM dbo.CustomerPushSubscriptions WHERE UserId=@u)", store);
        Assert.Contains("e.data?.type === \"cp-push\"", js);
        Assert.Contains(".cp-push-toast {", Read("wwwroot", "css", "customer.css"));
        Assert.Contains("navigator.serviceWorker.register(\"/sw.js\")", js);
        Assert.Contains("beforeinstallprompt", js);
        Assert.Contains("pushManager.subscribe({ userVisibleOnly: true", js);
    }

    [Fact]
    public async Task TheRunningSiteServesTheAppFilesAndTheInstallBox()
    {
        using var f = SafeCustomerPaymentsTests.Factory("MEMBER", out _, out _);
        var c = SafeCustomerPaymentsTests.Client(f);
        var manifest = await c.GetAsync("/manifest.webmanifest");
        Assert.Equal(System.Net.HttpStatusCode.OK, manifest.StatusCode);
        Assert.Equal("application/manifest+json", manifest.Content.Headers.ContentType?.MediaType);
        var sw = await c.GetAsync("/sw.js");
        Assert.Equal(System.Net.HttpStatusCode.OK, sw.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await c.GetAsync("/images/app-512.png")).StatusCode);
        var login = await c.GetStringAsync("/account/login");
        Assert.Contains("<link rel=\"manifest\" href=\"/manifest.webmanifest\" />", login);
        Assert.True(login.IndexOf("data-cp-app-install", StringComparison.Ordinal) > login.IndexOf("</form>", StringComparison.Ordinal));
    }

    [Fact]
    public void ANewSalePageOrderIsPushedOnceAndOpensTheOrder()
    {
        var order = Guid.NewGuid();
        var note = CustomerPushSender.ForNewOrder(order, "DH261204-0003", "Nguyễn Văn A", "Gói Cơ bản × 1", 2_500_000m);
        Assert.Equal("Đơn hàng mới DH261204-0003", note.Title);
        Assert.Equal("Nguyễn Văn A đặt Gói Cơ bản × 1 · 2.500.000 ₫ · Chờ thanh toán", note.Body);
        Assert.Equal($"/Orders/Details/{order}", note.Url);
        Assert.Equal($"order-new-{order}", note.Tag);
        Assert.StartsWith("Khách đặt hàng", CustomerPushSender.ForNewOrder(order, "X", null, null, 0).Body);
        // Only when the sale page makes a new order (a reused one is inside the same branch skipped), never failing the order.
        var sales = File.ReadAllText(Path.Combine(RepoRoot(), "src", "TACustomerPortal.Web", "Services", "ProductSales.cs"));
        var made = sales.IndexOf("store.CreateOrderAsync(customerId", StringComparison.Ordinal);
        var push = sales.IndexOf("CustomerPushSender.ForNewOrder(", StringComparison.Ordinal);
        Assert.True(made > 0 && push > made);
        Assert.Contains("SALE_PAGE_PUSH_FAILED", sales);
        Assert.Contains("limit.CancelAfter(TimeSpan.FromSeconds(8))", sales);
    }

    [Fact]
    public void TheDispatcherPushesWhenItPlansATransaction()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "TAPortal.Integrations", "Notifications", "NotificationService.cs"));
        Assert.Contains("CustomerPushSender? push = null", source);
        Assert.Contains("await push.SendAsync(owner, note, ct: ct)", source);
        Assert.Contains("services.AddScoped<CustomerPushSender>()", source);
    }

    [Fact]
    public void TheMigrationHasItsVerifyAndRollback()
    {
        var root = RepoRoot();
        var migration = File.ReadAllText(Path.Combine(root, "database", "migrations", "076-web-push.sql"));
        Assert.Contains("CREATE TABLE dbo.CustomerPushSubscriptions", migration);
        Assert.DoesNotContain("CREATE TABLE dbo.WebPushKeys", migration);   // the key pair is T.A Portal's (059)
        Assert.Contains("VERIFY_STATUS=", File.ReadAllText(Path.Combine(root, "database", "scripts", "139-verify-web-push.sql")));
        Assert.Contains("DROP TABLE dbo.CustomerPushSubscriptions", File.ReadAllText(Path.Combine(root, "database", "scripts", "140-rollback-web-push.sql")));
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("TAPortal.sln not found above the test output folder.");
    }
}
