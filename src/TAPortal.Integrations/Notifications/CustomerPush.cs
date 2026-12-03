using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TAPortal.Integrations.Notifications;

// Web push (operator 2026-11-30, migration 076): the e-invoice portal installed as an app (Chrome / Android / iOS home screen)
// shows a system notification when money reaches an order or a transaction needs staff. Each signed-in user turns it on per
// device; the subscription belongs to (company, user, device). The webhook site sends it with the other notifications.
// T.A Portal (admin) has its own push for staff (TAPortal.Web/Services/WebPush.cs, dbo.WebPushSubscriptions); both use the
// same VAPID key pair in dbo.WebPushKeys.
// Standards: RFC 8030 (push), RFC 8291 (aes128gcm payload encryption), RFC 8292 (VAPID). No external library.

/// <summary>A browser's push subscription (PushSubscription.toJSON()).</summary>
public sealed record CustomerPushSubscription(string Endpoint, string P256dh, string Auth);

/// <summary>What the service worker shows: title, text, the page opened on tap, and a tag (same tag replaces the older one).</summary>
public sealed record CustomerPushMessage(string Title, string Body, string Url, string Tag);

public sealed record CustomerPushTarget(long Id, CustomerPushSubscription Subscription);

/// <summary>The server's VAPID key pair: public key (base64url, uncompressed P-256 point) and the private scalar.</summary>
public sealed record CustomerPushVapid(string PublicKey, byte[] PrivateKey)
{
    public static CustomerPushVapid Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = key.ExportParameters(true);
        return new(CustomerPushCrypto.B64([0x04, .. p.Q.X!, .. p.Q.Y!]), p.D!);
    }
}

public static class CustomerPushCrypto
{
    public static string B64(ReadOnlySpan<byte> data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromB64(string text)
    {
        var s = text.Trim().Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    // Only the browsers' own push services (same list as T.A Portal's WebPushPolicy): a subscription is data sent by the
    // browser, and the server must never be made to call another address.
    private static readonly string[] Hosts = ["fcm.googleapis.com", "web.push.apple.com", "updates.push.services.mozilla.com"];
    private static readonly string[] HostSuffixes = [".push.apple.com", ".push.services.mozilla.com", ".notify.windows.com"];

    /// <summary>A subscription the server accepts: a browser push service endpoint, a 65-byte P-256 key and a 16-byte auth secret.</summary>
    public static bool Valid(CustomerPushSubscription? s)
    {
        if (s is null || s.Endpoint.Length > 800 || !Uri.TryCreate(s.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort || uri.UserInfo.Length > 0) return false;
        var host = uri.IdnHost.ToLowerInvariant();
        if (!Hosts.Contains(host) && !HostSuffixes.Any(x => host.EndsWith(x, StringComparison.Ordinal))) return false;
        try { return FromB64(s.P256dh) is { Length: 65 } k && k[0] == 4 && FromB64(s.Auth).Length == 16; }
        catch (FormatException) { return false; }
    }

    /// <summary>VAPID "Authorization" header value for the push service at <paramref name="endpoint"/> (RFC 8292).</summary>
    public static string Vapid(CustomerPushVapid keys, string endpoint, string subject, DateTimeOffset now)
    {
        var aud = new Uri(endpoint).GetLeftPart(UriPartial.Authority);
        var header = B64(Encoding.UTF8.GetBytes("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new { aud, exp = now.AddHours(12).ToUnixTimeSeconds(), sub = subject }));
        var pub = FromB64(keys.PublicKey);
        using var key = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = keys.PrivateKey, Q = new ECPoint { X = pub[1..33], Y = pub[33..65] } });
        var signature = key.SignData(Encoding.ASCII.GetBytes(header + "." + claims), HashAlgorithmName.SHA256);   // IEEE P1363 (r||s)
        return $"vapid t={header}.{claims}.{B64(signature)}, k={keys.PublicKey}";
    }

    /// <summary>Encrypts <paramref name="plaintext"/> for one subscription: the aes128gcm body of RFC 8291.</summary>
    public static byte[] Encrypt(CustomerPushSubscription s, byte[] plaintext, byte[]? salt = null, ECDiffieHellman? serverKey = null)
    {
        var uaPublic = FromB64(s.P256dh);
        var authSecret = FromB64(s.Auth);
        salt ??= RandomNumberGenerator.GetBytes(16);
        using var server = serverKey ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var sp = server.ExportParameters(false);
        byte[] asPublic = [0x04, .. sp.Q.X!, .. sp.Q.Y!];
        using var ua = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = uaPublic[1..33], Y = uaPublic[33..65] } });
        var shared = server.DeriveRawSecretAgreement(ua.PublicKey);

        // IKM = HKDF(auth_secret, ecdh_secret, "WebPush: info" 0x00 ua_public as_public, 32)
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, authSecret, [.. "WebPush: info\0"u8, .. uaPublic, .. asPublic]);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());

        byte[] padded = [.. plaintext, 0x02];   // last (and only) record
        var cipher = new byte[padded.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(cek, 16)) gcm.Encrypt(nonce, padded, cipher, tag);

        var body = new byte[16 + 4 + 1 + asPublic.Length + cipher.Length + tag.Length];
        salt.CopyTo(body, 0);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(16), 4096);
        body[20] = (byte)asPublic.Length;
        asPublic.CopyTo(body, 21);
        cipher.CopyTo(body, 21 + asPublic.Length);
        tag.CopyTo(body, 21 + asPublic.Length + cipher.Length);
        return body;
    }
}

/// <summary>
/// dbo.WebPushKeys (the one VAPID key pair, migration 059, shared with T.A Portal's push) and dbo.CustomerPushSubscriptions
/// (migration 076). The private key is stored as T.A Portal stores it: DPAPI-protected {"d": base64}.
/// </summary>
public interface ICustomerPushStore
{
    /// <summary>The VAPID keys, created the first time (the private key is kept encrypted with DPAPI).</summary>
    Task<CustomerPushVapid> KeysAsync(CancellationToken ct = default);
    Task SubscribeAsync(Guid customerId, Guid userId, CustomerPushSubscription s, string? userAgent, CancellationToken ct = default);
    Task UnsubscribeAsync(Guid customerId, Guid userId, string endpoint, CancellationToken ct = default);
    /// <summary>Devices of the company's active members (optionally one user) that turned notifications on.</summary>
    Task<IReadOnlyList<CustomerPushTarget>> TargetsAsync(Guid customerId, Guid? userId = null, CancellationToken ct = default);
    /// <summary>Records a send: gone (404/410) removes the subscription.</summary>
    Task ResultAsync(long id, bool ok, bool gone, CancellationToken ct = default);
    /// <summary>The account's push switch (operator 2026-11-30): off = no push on any of the user's devices. On by default.</summary>
    Task<bool> AccountEnabledAsync(Guid userId, CancellationToken ct = default);
    Task SetAccountEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default);
    /// <summary>
    /// True once the account answered the "Bật thông báo" offer (operator 2026-11-30: "lưu vào tài khoản để tự load lần sau"):
    /// it chose "Để sau", changed the switch, or turned push on on any device. The offer is then not shown again.
    /// </summary>
    Task<bool> AskedAsync(Guid userId, CancellationToken ct = default);
    /// <summary>Records "Để sau" (keeps push on for the account, only stops the offer).</summary>
    Task MarkAskedAsync(Guid userId, CancellationToken ct = default);
}

public sealed class SqlCustomerPushStore(IConfiguration configuration, ISecretProtector protector) : ICustomerPushStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static byte[] Hash(string endpoint) => SHA256.HashData(Encoding.UTF8.GetBytes(endpoint));

    public async Task<CustomerPushVapid> KeysAsync(CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        async Task<CustomerPushVapid?> Read()
        {
            await using var cmd = Command(cn, "SELECT PublicKey,PrivateKey FROM dbo.WebPushKeys WHERE Id=1");
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            var secret = protector.Unprotect((byte[])r[1]);
            return new(r.GetString(0), Convert.FromBase64String(secret["d"]));
        }
        if (await Read() is { } keys) return keys;
        var created = CustomerPushVapid.Create();
        // Two sites may start at once: only the first insert wins, both then read the same row.
        await using (var insert = Command(cn, "IF NOT EXISTS (SELECT 1 FROM dbo.WebPushKeys WITH (UPDLOCK, HOLDLOCK) WHERE Id=1) INSERT dbo.WebPushKeys(Id,PublicKey,PrivateKey,Subject) VALUES(1,@p,@k,@s)",
            ("@p", created.PublicKey), ("@k", protector.Protect(new Dictionary<string, string> { ["d"] = Convert.ToBase64String(created.PrivateKey) })), ("@s", CustomerPushSender.Subject)))
            await insert.ExecuteNonQueryAsync(ct);
        return await Read() ?? throw new InvalidOperationException("WebPushKeys not readable");
    }

    public async Task SubscribeAsync(Guid customerId, Guid userId, CustomerPushSubscription s, string? userAgent, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerPushSubscriptions SET P256dh=@k,Auth=@a,UserAgent=@ua,FailCount=0,UpdatedAt=SYSUTCDATETIME()
WHERE CustomerId=@c AND UserId=@u AND EndpointHash=@h;
IF @@ROWCOUNT=0 INSERT dbo.CustomerPushSubscriptions(CustomerId,UserId,Endpoint,EndpointHash,P256dh,Auth,UserAgent) VALUES(@c,@u,@e,@h,@k,@a,@ua);
""", ("@c", customerId), ("@u", userId), ("@e", s.Endpoint), ("@h", Hash(s.Endpoint)), ("@k", s.P256dh), ("@a", s.Auth),
            ("@ua", userAgent is null ? null : userAgent[..Math.Min(300, userAgent.Length)]));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UnsubscribeAsync(Guid customerId, Guid userId, string endpoint, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "DELETE dbo.CustomerPushSubscriptions WHERE CustomerId=@c AND UserId=@u AND EndpointHash=@h",
            ("@c", customerId), ("@u", userId), ("@h", Hash(endpoint)));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<CustomerPushTarget>> TargetsAsync(Guid customerId, Guid? userId = null, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
SELECT s.Id,s.Endpoint,s.P256dh,s.Auth FROM dbo.CustomerPushSubscriptions s
JOIN dbo.CustomerPortalMemberships m ON m.CustomerId=s.CustomerId AND m.UserId=s.UserId AND m.IsActive=1
JOIN dbo.Users u ON u.Id=s.UserId AND u.IsActive=1 AND u.IsDeleted=0 AND u.Status='ACTIVE'
WHERE s.CustomerId=@c AND (@u IS NULL OR s.UserId=@u)
AND NOT EXISTS (SELECT 1 FROM dbo.CustomerPushPreferences p WHERE p.UserId=s.UserId AND p.PushEnabled=0)
""", ("@c", customerId), ("@u", userId));
        var list = new List<CustomerPushTarget>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new(r.GetInt64(0), new(r.GetString(1), r.GetString(2), r.GetString(3))));
        return list;
    }

    public async Task<bool> AccountEnabledAsync(Guid userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT PushEnabled FROM dbo.CustomerPushPreferences WHERE UserId=@u", ("@u", userId));
        return await cmd.ExecuteScalarAsync(ct) is not bool enabled || enabled;
    }

    public async Task SetAccountEnabledAsync(Guid userId, bool enabled, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerPushPreferences SET PushEnabled=@e,UpdatedAt=SYSUTCDATETIME() WHERE UserId=@u;
IF @@ROWCOUNT=0 INSERT dbo.CustomerPushPreferences(UserId,PushEnabled) VALUES(@u,@e);
""", ("@u", userId), ("@e", enabled));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> AskedAsync(Guid userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.CustomerPushPreferences WHERE UserId=@u) OR EXISTS (SELECT 1 FROM dbo.CustomerPushSubscriptions WHERE UserId=@u) THEN 1 ELSE 0 END",
            ("@u", userId));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task MarkAskedAsync(Guid userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "IF NOT EXISTS (SELECT 1 FROM dbo.CustomerPushPreferences WHERE UserId=@u) INSERT dbo.CustomerPushPreferences(UserId,PushEnabled) VALUES(@u,1)",
            ("@u", userId));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ResultAsync(long id, bool ok, bool gone, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, gone ? "DELETE dbo.CustomerPushSubscriptions WHERE Id=@id"
            : ok ? "UPDATE dbo.CustomerPushSubscriptions SET LastSentAt=SYSUTCDATETIME(),FailCount=0 WHERE Id=@id"
            : "UPDATE dbo.CustomerPushSubscriptions SET FailCount=FailCount+1 WHERE Id=@id; DELETE dbo.CustomerPushSubscriptions WHERE Id=@id AND FailCount>=20", ("@id", id));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Sends web push messages to a company's devices; a failure never stops the caller.</summary>
public sealed class CustomerPushSender(ICustomerPushStore store, IHttpClientFactory http, TimeProvider clock, ILogger<CustomerPushSender> logger)
{
    public const string HttpClientName = "webpush";
    /// <summary>VAPID contact (RFC 8292 "sub"): the product site, not a person's address.</summary>
    public const string Subject = "https://hoadontudong.vn";

    /// <summary>Sends to every device of the company (or of one user); returns how many push services accepted it.</summary>
    public async Task<int> SendAsync(Guid customerId, CustomerPushMessage message, Guid? userId = null, CancellationToken ct = default)
    {
        var targets = await store.TargetsAsync(customerId, userId, ct);
        if (targets.Count == 0) return 0;
        var keys = await store.KeysAsync(ct);
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { title = message.Title, body = message.Body, url = message.Url, tag = message.Tag });
        var client = http.CreateClient(HttpClientName);
        var ok = 0;
        foreach (var t in targets)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, t.Subscription.Endpoint) { Content = new ByteArrayContent(CustomerPushCrypto.Encrypt(t.Subscription, payload)) };
                request.Content.Headers.ContentType = new("application/octet-stream");
                request.Content.Headers.ContentEncoding.Add("aes128gcm");
                request.Headers.TryAddWithoutValidation("TTL", "86400");
                request.Headers.TryAddWithoutValidation("Urgency", "high");
                request.Headers.TryAddWithoutValidation("Authorization", CustomerPushCrypto.Vapid(keys, t.Subscription.Endpoint, Subject, clock.GetUtcNow()));
                using var response = await client.SendAsync(request, ct);
                var gone = response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;
                if (!response.IsSuccessStatusCode && !gone)
                    logger.LogWarning("WEBPUSH_FAILED id={Id} host={Host} status={Status}", t.Id, new Uri(t.Subscription.Endpoint).Host, (int)response.StatusCode);
                await store.ResultAsync(t.Id, response.IsSuccessStatusCode, gone, ct);
                if (response.IsSuccessStatusCode) ok++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "WEBPUSH_ERROR id={Id}", t.Id);
                try { await store.ResultAsync(t.Id, false, false, ct); } catch (Exception) { /* keep going */ }
            }
        }
        return ok;
    }

    /// <summary>
    /// Operator 2026-12-04: a buyer placed a new order on the sale page (not paid yet). Tag per order, so a later push for
    /// the same order does not stack; tapping opens the order.
    /// </summary>
    public static CustomerPushMessage ForNewOrder(Guid orderId, string orderNo, string? buyer, string? item, decimal amount) =>
        new($"Đơn hàng mới {orderNo}",
            $"{(string.IsNullOrWhiteSpace(buyer) ? "Khách" : buyer.Trim())} đặt {(string.IsNullOrWhiteSpace(item) ? "hàng" : item.Trim())} · {NotificationPlanner.Money(amount)} · Chờ thanh toán",
            $"/Orders/Details/{orderId}", $"order-new-{orderId}");

    /// <summary>The push for a transaction (same events as the other channels): money on an order, or one to handle.</summary>
    public static CustomerPushMessage? For(NotifiableTransaction t)
    {
        var events = NotificationPlanner.Events(t);
        // Operator 2026-11-30: every credit reads as money arriving ("Tiền về"), also one without an order (a standee payment).
        var title = $"Tiền về +{NotificationPlanner.Money(t.Amount)}";
        if (events.Contains(NotificationEvent.Payment) && t.OrderNo is not null)
        {
            var kind = NotificationPlanner.Kind(t.OrderNo);
            var url = kind == "Đơn" && t.OrderId is Guid o ? $"/Orders/Details/{o}" : "/Transactions";
            return new(title,
                $"{kind} {t.OrderNo}{(t.BuyerName is null ? "" : " · " + t.BuyerName)} — {NotificationPlanner.OrderStatusLabel(t.OrderStatus)} ({NotificationPlanner.Money(t.PaidAfter)}/{NotificationPlanner.Money(t.OrderAmount)})",
                url, $"tx-{t.Id}");
        }
        if (events.Contains(NotificationEvent.Attention))
            return new(title, $"Vào TK {t.AccountNumber} · Nội dung: {t.Content ?? "(không có)"} · Chưa gán đơn hàng, xem tại Đối soát giao dịch.", "/Transactions", $"tx-{t.Id}");
        return null;
    }
}
