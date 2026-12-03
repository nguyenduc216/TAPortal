using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TAPortal.Integrations.Notifications;

namespace TAPortal.Integrations.Billing;

// SERVICE-PACKAGES phase 6 (operator 2026-12-03): webhooks for companies whose plan includes them (Tiêu chuẩn, Doanh nghiệp).
// Every incoming payment applied to an order after the webhook was turned on becomes one delivery (event "order.payment",
// or "order.paid" when the order is paid in full; a payment to a payment collection: "collection.payment" / "collection.paid"), POSTed as JSON to the company's HTTPS endpoint with an HMAC-SHA256
// signature, retried with backoff (1, 2, 4 ... minutes, 8 attempts). Only public HTTPS hosts are called.

public static class ServiceFeatureSql
{
    /// <summary>
    /// T-SQL predicate: the service account of workspace @fc has a paid unexpired plan with the feature column set
    /// (HasWebhook / HasApi), or is unlimited.
    /// </summary>
    public static string Has(string column) => column is "HasWebhook" or "HasApi" ? $"""
(EXISTS(SELECT 1 FROM dbo.Customers fc JOIN dbo.ServicePackagePurchases fp ON fp.CustomerId=COALESCE(fc.ServiceAccountId,fc.Id)
  WHERE fc.Id=@fc AND fp.Status='PAID' AND fp.IsPlan=1 AND fp.{column}=1 AND (fp.ExpiresAt IS NULL OR fp.ExpiresAt>SYSUTCDATETIME()))
 OR EXISTS(SELECT 1 FROM dbo.Customers fc JOIN dbo.Customers fa ON fa.Id=COALESCE(fc.ServiceAccountId,fc.Id) WHERE fc.Id=@fc AND fa.UnlimitedTransactions=1))
""" : throw new ArgumentException("Unknown feature", nameof(column));
}

public sealed record CustomerWebhookSettings(string Url, bool IsEnabled, DateTime EnabledAtUtc);

public sealed record CustomerWebhookDelivery(long Id, string EventKey, string EventType, string Status, int Attempts, int? LastStatusCode, string? LastError,
    DateTime CreatedAtUtc, DateTime? SentAtUtc);

/// <summary>The part of a collection payment that went to one order.</summary>
public sealed record WebhookAllocation(Guid OrderId, string OrderNo, decimal Amount, decimal PaidAfter, string OrderStatusAfter);

public sealed record PendingWebhookDelivery(long Id, Guid CustomerId, string Url, byte[] Secret, string EventKey, string EventType, string Payload, int Attempts);

public static class CustomerWebhookRules
{
    public const int MaxAttempts = 8;
    public const string SignatureHeader = "X-HDTD-Signature", TimestampHeader = "X-HDTD-Timestamp", EventHeader = "X-HDTD-Event", IdHeader = "X-HDTD-Delivery";

    /// <summary>"whsec_" + 32 random bytes (base64url).</summary>
    public static string NewSecret() => "whsec_" + Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>sha256=hex(HMAC-SHA256(secret, timestamp + "." + body)); the receiver recomputes it to check the call.</summary>
    public static string Signature(string secret, string timestamp, string body) =>
        "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + body))).ToLowerInvariant();

    /// <summary>An absolute https URL without user info, at most 500 characters.</summary>
    public static bool IsValidUrl(string? url) =>
        url is { Length: <= 500 } && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(u.UserInfo) && !string.IsNullOrEmpty(u.Host);

    public static DateTime NextAttemptUtc(DateTime nowUtc, int attempts) => nowUtc.AddMinutes(Math.Pow(2, Math.Min(attempts - 1, 10)));

    public static string Payload(string eventKey, string eventType, DateTime createdUtc, Guid orderId, string orderNo, decimal orderAmount, decimal? paidAmount,
        string? orderStatus, long transactionId, string? transactionCode, decimal amount, string? content, string? accountNumber, DateTime? transactionAtUtc) =>
        JsonSerializer.Serialize(new
        {
            id = eventKey,
            type = eventType,
            createdAt = createdUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            data = new
            {
                order = new { id = orderId, orderNo, amount = orderAmount, paidAmount, status = orderStatus },
                transaction = new { id = transactionId, code = transactionCode, amount, content, accountNumber, transactionAt = transactionAtUtc?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) }
            }
        });

    /// <summary>One payment to a payment collection (events collection.payment / collection.paid) and how it was split over the orders.</summary>
    public static string CollectionPayload(string eventKey, string eventType, DateTime createdUtc, Guid collectionId, string collectionNo, decimal collectionAmount,
        decimal paidAmount, IReadOnlyList<WebhookAllocation> allocations, long transactionId, string? transactionCode, decimal amount, string? content,
        string? accountNumber, DateTime? transactionAtUtc) =>
        JsonSerializer.Serialize(new
        {
            id = eventKey,
            type = eventType,
            createdAt = createdUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            data = new
            {
                collection = new { id = collectionId, collectionNo, amount = collectionAmount, paidAmount, status = paidAmount >= collectionAmount ? "PAID" : "PARTIALLY_PAID" },
                orders = allocations.Select(a => new { id = a.OrderId, orderNo = a.OrderNo, amount = a.Amount, paidAmount = a.PaidAfter, status = a.OrderStatusAfter }),
                transaction = new { id = transactionId, code = transactionCode, amount, content, accountNumber, transactionAt = transactionAtUtc?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) }
            }
        });

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public interface ICustomerWebhookStore
{
    Task<bool> HasFeatureAsync(Guid customerId, CancellationToken ct = default);
    Task<CustomerWebhookSettings?> GetAsync(Guid customerId, CancellationToken ct = default);
    /// <summary>Saves the endpoint; returns the new signing secret when one was created (first save or <paramref name="newSecret"/>), else null.</summary>
    Task<string?> SaveAsync(Guid customerId, string url, bool enabled, bool newSecret, Guid actor, CancellationToken ct = default);
    Task<IReadOnlyList<CustomerWebhookDelivery>> DeliveriesAsync(Guid customerId, int take = 30, CancellationToken ct = default);
    /// <summary>Creates the deliveries of new payments for enabled endpoints of companies with the feature; returns how many.</summary>
    Task<int> PlanAsync(int max, CancellationToken ct = default);
    Task<IReadOnlyList<PendingWebhookDelivery>> DueAsync(int max, CancellationToken ct = default);
    Task MarkAsync(long id, bool sent, int? statusCode, string? error, DateTime? nextAttemptUtc, CancellationToken ct = default);
}

public sealed class SqlCustomerWebhookStore(IConfiguration configuration, ISecretProtector protector) : ICustomerWebhookStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    private static async Task<bool> ReadyAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.CustomerWebhooks',N'U') IS NULL THEN 0 ELSE 1 END", cn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<bool> HasFeatureAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return false;
        await using var cmd = new SqlCommand($"SELECT CASE WHEN {ServiceFeatureSql.Has("HasWebhook")} THEN 1 ELSE 0 END", cn);
        cmd.Parameters.AddWithValue("@fc", customerId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task<CustomerWebhookSettings?> GetAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return null;
        await using var cmd = new SqlCommand("SELECT Url,IsEnabled,EnabledAt FROM dbo.CustomerWebhooks WHERE CustomerId=@c", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetString(0), r.GetBoolean(1), DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc)) : null;
    }

    public async Task<string?> SaveAsync(Guid customerId, string url, bool enabled, bool newSecret, Guid actor, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        var exists = await GetAsync(customerId, ct) is not null;
        string? secret = !exists || newSecret ? CustomerWebhookRules.NewSecret() : null;
        await using var cmd = new SqlCommand("""
IF EXISTS(SELECT 1 FROM dbo.CustomerWebhooks WHERE CustomerId=@c)
 UPDATE dbo.CustomerWebhooks SET Url=@url,Secret=ISNULL(@secret,Secret),
  EnabledAt=CASE WHEN @enabled=1 AND IsEnabled=0 THEN SYSUTCDATETIME() ELSE EnabledAt END,IsEnabled=@enabled,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
 WHERE CustomerId=@c;
ELSE INSERT dbo.CustomerWebhooks(CustomerId,Url,Secret,IsEnabled,UpdatedBy) VALUES(@c,@url,@secret,@enabled,@a);
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        cmd.Parameters.AddWithValue("@url", url.Trim());
        cmd.Parameters.Add("@secret", System.Data.SqlDbType.VarBinary, -1).Value = secret is null ? DBNull.Value : protector.Protect(new Dictionary<string, string> { ["secret"] = secret });
        cmd.Parameters.AddWithValue("@enabled", enabled);
        cmd.Parameters.AddWithValue("@a", actor);
        await cmd.ExecuteNonQueryAsync(ct);
        return secret;
    }

    public async Task<IReadOnlyList<CustomerWebhookDelivery>> DeliveriesAsync(Guid customerId, int take = 30, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand("SELECT TOP (@take) Id,EventKey,EventType,Status,Attempts,LastStatusCode,LastError,CreatedAt,SentAt FROM dbo.CustomerWebhookDeliveries WHERE CustomerId=@c ORDER BY Id DESC", cn);
        cmd.Parameters.AddWithValue("@take", take);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<CustomerWebhookDelivery>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.IsDBNull(5) ? null : r.GetInt32(5), r.IsDBNull(6) ? null : r.GetString(6),
                DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc), r.IsDBNull(8) ? null : DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc)));
        return list;
    }

    public async Task<int> PlanAsync(int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return 0;
        var rows = new List<(long Tx, Guid Customer, Guid Order, string OrderNo, decimal OrderAmount, decimal? Paid, string? Status, string? Code, decimal Amount, string? Content, string? Account, DateTime? At, DateTime Created)>();
        await using (var cmd = new SqlCommand("""
SELECT TOP (@max) t.Id,t.CustomerId,o.Id,o.OrderNo,o.Amount,t.SystemPaidAfter,t.OrderStatusAfter,t.TransactionCode,t.Amount,t.Content,COALESCE(t.VaAccountNumber,t.AccountNumber),t.TransactionAt,t.CreatedAt
FROM dbo.PaymentTransactions t
JOIN dbo.CustomerWebhooks w ON w.CustomerId=t.CustomerId AND w.IsEnabled=1
JOIN dbo.CustomerOrders o ON o.Id=t.OrderId
WHERE t.Direction='CREDIT' AND t.CreatedAt>=w.EnabledAt
 AND NOT EXISTS(SELECT 1 FROM dbo.CustomerWebhookDeliveries d WHERE d.EventKey='tx:'+CAST(t.Id AS varchar(20)))
ORDER BY t.Id
""", cn))
        {
            cmd.Parameters.AddWithValue("@max", max);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                rows.Add((r.GetInt64(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetString(6),
                    r.IsDBNull(7) ? null : r.GetString(7), r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10),
                    r.IsDBNull(11) ? null : DateTime.SpecifyKind(r.GetDateTime(11), DateTimeKind.Utc), DateTime.SpecifyKind(r.GetDateTime(12), DateTimeKind.Utc)));
        }
        var planned = 0;
        var allowed = new Dictionary<Guid, bool>();
        foreach (var x in rows)
        {
            if (!allowed.TryGetValue(x.Customer, out var ok)) allowed[x.Customer] = ok = await HasFeatureAsync(x.Customer, ct);
            if (!ok) continue;   // plan without webhooks: nothing is queued (the page tells the company to upgrade)
            var key = "tx:" + x.Tx.ToString(CultureInfo.InvariantCulture);
            var type = x.Status == "PAID" ? "order.paid" : "order.payment";
            var payload = CustomerWebhookRules.Payload(key, type, x.Created, x.Order, x.OrderNo, x.OrderAmount, x.Paid, x.Status, x.Tx, x.Code, x.Amount, x.Content, x.Account, x.At);
            await using var ins = new SqlCommand("IF NOT EXISTS(SELECT 1 FROM dbo.CustomerWebhookDeliveries WHERE EventKey=@k) INSERT dbo.CustomerWebhookDeliveries(CustomerId,EventKey,EventType,Payload) VALUES(@c,@k,@t,@p)", cn);
            ins.Parameters.AddWithValue("@c", x.Customer);
            ins.Parameters.AddWithValue("@k", key);
            ins.Parameters.AddWithValue("@t", type);
            ins.Parameters.AddWithValue("@p", payload);
            try { planned += await ins.ExecuteNonQueryAsync(ct) > 0 ? 1 : 0; }
            catch (SqlException e) when (e.Number is 2601 or 2627) { }
        }
        return planned + await PlanCollectionsAsync(cn, max, allowed, ct);
    }

    // Payments to a payment collection (OrderId NULL, CollectionId set): one delivery each, with the split over the orders
    // and the collection's paid amount right after this payment (sum of its allocations up to this transaction).
    private async Task<int> PlanCollectionsAsync(SqlConnection cn, int max, Dictionary<Guid, bool> allowed, CancellationToken ct)
    {
        var rows = new List<(long Tx, Guid Customer, Guid Collection, string No, decimal Amount, decimal Paid, string? Code, decimal TxAmount, string? Content, string? Account, DateTime? At, DateTime Created)>();
        await using (var cmd = new SqlCommand("""
SELECT TOP (@max) t.Id,t.CustomerId,pc.Id,pc.CollectionNo,pc.Amount,
 ISNULL((SELECT SUM(a.Amount) FROM dbo.PaymentAllocations a WHERE a.CollectionId=pc.Id AND a.TransactionId<=t.Id),0),
 t.TransactionCode,t.Amount,t.Content,COALESCE(t.VaAccountNumber,t.AccountNumber),t.TransactionAt,t.CreatedAt
FROM dbo.PaymentTransactions t
JOIN dbo.CustomerWebhooks w ON w.CustomerId=t.CustomerId AND w.IsEnabled=1
JOIN dbo.PaymentCollections pc ON pc.Id=t.CollectionId AND pc.CustomerId=t.CustomerId
WHERE t.Direction='CREDIT' AND t.OrderId IS NULL AND t.CreatedAt>=w.EnabledAt
 AND EXISTS(SELECT 1 FROM dbo.PaymentAllocations a WHERE a.TransactionId=t.Id)
 AND NOT EXISTS(SELECT 1 FROM dbo.CustomerWebhookDeliveries d WHERE d.EventKey='tx:'+CAST(t.Id AS varchar(20)))
ORDER BY t.Id
""", cn))
        {
            cmd.Parameters.AddWithValue("@max", max);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                rows.Add((r.GetInt64(0), r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetDecimal(4), r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetDecimal(7),
                    r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : DateTime.SpecifyKind(r.GetDateTime(10), DateTimeKind.Utc),
                    DateTime.SpecifyKind(r.GetDateTime(11), DateTimeKind.Utc)));
        }
        var planned = 0;
        foreach (var x in rows)
        {
            if (!allowed.TryGetValue(x.Customer, out var ok)) allowed[x.Customer] = ok = await HasFeatureAsync(x.Customer, ct);
            if (!ok) continue;
            var split = new List<WebhookAllocation>();
            await using (var q = new SqlCommand("SELECT a.OrderId,o.OrderNo,a.Amount,a.PaidAfter,a.OrderStatusAfter FROM dbo.PaymentAllocations a JOIN dbo.CustomerOrders o ON o.Id=a.OrderId WHERE a.TransactionId=@t ORDER BY a.Id", cn))
            {
                q.Parameters.AddWithValue("@t", x.Tx);
                await using var r = await q.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) split.Add(new(r.GetGuid(0), r.GetString(1), r.GetDecimal(2), r.GetDecimal(3), r.GetString(4)));
            }
            var key = "tx:" + x.Tx.ToString(CultureInfo.InvariantCulture);
            var type = x.Paid >= x.Amount ? "collection.paid" : "collection.payment";
            var payload = CustomerWebhookRules.CollectionPayload(key, type, x.Created, x.Collection, x.No, x.Amount, x.Paid, split, x.Tx, x.Code, x.TxAmount, x.Content, x.Account, x.At);
            await using var ins = new SqlCommand("IF NOT EXISTS(SELECT 1 FROM dbo.CustomerWebhookDeliveries WHERE EventKey=@k) INSERT dbo.CustomerWebhookDeliveries(CustomerId,EventKey,EventType,Payload) VALUES(@c,@k,@t,@p)", cn);
            ins.Parameters.AddWithValue("@c", x.Customer);
            ins.Parameters.AddWithValue("@k", key);
            ins.Parameters.AddWithValue("@t", type);
            ins.Parameters.AddWithValue("@p", payload);
            try { planned += await ins.ExecuteNonQueryAsync(ct) > 0 ? 1 : 0; }
            catch (SqlException e) when (e.Number is 2601 or 2627) { }
        }
        return planned;
    }

    public async Task<IReadOnlyList<PendingWebhookDelivery>> DueAsync(int max, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        if (!await ReadyAsync(cn, ct)) return [];
        await using var cmd = new SqlCommand("""
SELECT TOP (@max) d.Id,d.CustomerId,w.Url,w.Secret,d.EventKey,d.EventType,d.Payload,d.Attempts
FROM dbo.CustomerWebhookDeliveries d JOIN dbo.CustomerWebhooks w ON w.CustomerId=d.CustomerId
WHERE d.Status='PENDING' AND d.NextAttemptAt<=SYSUTCDATETIME() AND w.IsEnabled=1 ORDER BY d.NextAttemptAt
""", cn);
        cmd.Parameters.AddWithValue("@max", max);
        var list = new List<PendingWebhookDelivery>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new(r.GetInt64(0), r.GetGuid(1), r.GetString(2), (byte[])r.GetValue(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetInt32(7)));
        return list;
    }

    public async Task MarkAsync(long id, bool sent, int? statusCode, string? error, DateTime? nextAttemptUtc, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand("""
UPDATE dbo.CustomerWebhookDeliveries SET Attempts=Attempts+1,LastStatusCode=@code,LastError=@err,
 Status=CASE WHEN @sent=1 THEN 'SENT' WHEN @next IS NULL THEN 'FAILED' ELSE 'PENDING' END,
 SentAt=CASE WHEN @sent=1 THEN SYSUTCDATETIME() ELSE SentAt END, NextAttemptAt=ISNULL(@next,NextAttemptAt)
WHERE Id=@id AND Status='PENDING'
""", cn);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@sent", sent);
        cmd.Parameters.AddWithValue("@code", (object?)statusCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@err", error is null ? DBNull.Value : error.Length <= 300 ? error : error[..300]);
        cmd.Parameters.AddWithValue("@next", (object?)nextAttemptUtc ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Plans and sends the companies' webhook deliveries (run by the webhook site's worker).</summary>
public sealed class CustomerWebhookDispatcher(ICustomerWebhookStore store, ISecretProtector protector, TimeProvider clock, ILogger<CustomerWebhookDispatcher> logger)
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(5) }) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Sends one request (replaceable in tests, which never use the network).</summary>
    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Send { get; init; } = (request, ct) => Http.SendAsync(request, ct);

    /// <summary>DNS check that the endpoint is a public host (no loopback/private address: the server never calls inside T.A's network).</summary>
    public Func<string, CancellationToken, Task<bool>> PublicHost { get; init; } = PublicHostGuard.IsPublicAsync;

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        await store.PlanAsync(100, ct);
        var sent = 0;
        foreach (var d in await store.DueAsync(20, ct))
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var attempts = d.Attempts + 1;
            DateTime? Next() => attempts >= CustomerWebhookRules.MaxAttempts ? null : CustomerWebhookRules.NextAttemptUtc(now, attempts);
            if (!CustomerWebhookRules.IsValidUrl(d.Url) || !await PublicHost(new Uri(d.Url).Host, ct))
            {
                await store.MarkAsync(d.Id, false, null, "Địa chỉ webhook không hợp lệ hoặc không phải máy chủ công khai.", Next(), ct);
                continue;
            }
            var secret = protector.Unprotect(d.Secret).GetValueOrDefault("secret") ?? "";
            var timestamp = new DateTimeOffset(now).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            using var request = new HttpRequestMessage(HttpMethod.Post, d.Url) { Content = new StringContent(d.Payload, Encoding.UTF8, "application/json") };
            request.Headers.Add(CustomerWebhookRules.EventHeader, d.EventType);
            request.Headers.Add(CustomerWebhookRules.IdHeader, d.EventKey);
            request.Headers.Add(CustomerWebhookRules.TimestampHeader, timestamp);
            request.Headers.Add(CustomerWebhookRules.SignatureHeader, CustomerWebhookRules.Signature(secret, timestamp, d.Payload));
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("HoaDonTuDong-Webhook", "1.0"));
            try
            {
                using var response = await Send(request, ct);
                var code = (int)response.StatusCode;
                if (response.IsSuccessStatusCode) { await store.MarkAsync(d.Id, true, code, null, null, ct); sent++; }
                else await store.MarkAsync(d.Id, false, code, $"HTTP {code}", Next(), ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogInformation("CUSTOMER_WEBHOOK_FAILED delivery={Id}: {Error}", d.Id, ex.GetType().Name);
                await store.MarkAsync(d.Id, false, null, ex is TaskCanceledException ? "Hết thời gian chờ (10 giây)" : "Không kết nối được tới địa chỉ webhook", Next(), ct);
            }
        }
        return sent;
    }
}
