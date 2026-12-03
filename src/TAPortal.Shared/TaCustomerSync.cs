using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace TAPortal.Shared;

/// <summary>
/// Operator 2026-12-03: T.A's customers live in two lists, T.A Portal (dbo.Customers) and the "Khách hàng" of T.A's own
/// account on Hóa đơn tự động (dbo.CustomerBuyers of the seller TVGPTA). They are kept in step both ways:
/// <list type="bullet">
/// <item>each buyer of that seller is linked to one T.A Portal customer (CustomerBuyers.LinkedCustomerId), found by tax code /
/// CCCD, else (neither side has one) by phone, else by the same customer code, else created;</item>
/// <item>a change saved on one side is written to the other (<see cref="BuyerChangedAsync"/>, <see cref="CustomerChangedAsync"/>);
/// a customer that is itself a Hóa đơn tự động account (a company that signed up) is never written from T.A's buyer: its
/// details are its own (it flows the other way, into T.A's buyer list);</item>
/// <item><see cref="ReconcileAsync"/> (webhook worker) links or creates whatever is still missing, without overwriting.</item>
/// </list>
/// Active/inactive is not carried over (a stopped buyer must not lock a company out of its own account). Other sellers'
/// buyers are never touched.
/// </summary>
public static class TaCustomerSync
{
    public const string DefaultSellerCode = "TVGPTA";
    public const string AuditAction = "TA_CUSTOMER_SYNC";

    public static string SellerCode(IConfiguration configuration) =>
        configuration["TaCustomerSync:SellerCode"] is { Length: > 0 } s ? s.Trim() : DefaultSellerCode;

    /// <summary>The tax code, else the CCCD, without spaces.</summary>
    public static string? Key(string? taxCode, string? identityNumber) => TaxCodeRules.Normalize(taxCode) ?? TaxCodeRules.Normalize(identityNumber);

    /// <summary>The digits of a phone number (84… as 0…); null under 9 digits.</summary>
    public static string? Phone(string? phone)
    {
        var d = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        if (d.StartsWith("84", StringComparison.Ordinal) && d.Length >= 11) d = "0" + d[2..];
        return d.Length >= 9 ? d : null;
    }

    public static string CustomerType(string? buyerType, string? key) => buyerType switch
    {
        "BUSINESS" or "HOUSEHOLD" or "INDIVIDUAL" => buyerType,
        _ => key is not null && (key.Length == 10 || key.Contains('-')) ? "BUSINESS" : "INDIVIDUAL"
    };

    public static string BuyerType(string? customerType) => customerType is "HOUSEHOLD" or "INDIVIDUAL" ? customerType : "BUSINESS";

    /// <summary>A person's 12-digit number goes into the buyer's CCCD field, every other key into its tax code.</summary>
    public static bool IsIdentity(string key, string buyerType) => buyerType == "INDIVIDUAL" && key.Length == 12 && key.All(char.IsAsciiDigit);

    /// <summary>The T.A Portal name of a buyer: its legal name when it has one.</summary>
    public static string CustomerName(string name, string? legalName) => Cut((string.IsNullOrWhiteSpace(legalName) ? name : legalName).Trim(), 250)!;

    public static string? Cut(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
    private static string? Fit(string? v, int max) => v is null || v.Length <= max ? v : null;
    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private const string TaxSql = "REPLACE(REPLACE(REPLACE({0},' ',''),CHAR(9),''),CHAR(160),'')";
    private const string PhoneSql = "REPLACE(REPLACE(REPLACE(REPLACE(ISNULL({0},''),' ',''),'.',''),'-',''),'+','')";

    // ---- entry points ----------------------------------------------------------------------------------------

    /// <summary>After a buyer was saved: never fails the save (the webhook worker's reconcile catches up what is missed).</summary>
    public static async Task TryBuyerChangedAsync(IConfiguration configuration, Guid sellerId, Guid buyerId, Guid? actor)
    {
        try
        {
            if (configuration["Database:ConnectionString"] is { Length: > 0 } cs)
                await BuyerChangedAsync(cs, sellerId, buyerId, actor, SellerCode(configuration), AuditPolicy.RequireDurable(configuration));
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException) { System.Diagnostics.Trace.TraceWarning("TA_CUSTOMER_SYNC_FAILED buyer {0}: {1}", buyerId, ex.Message); }
    }

    /// <summary>After a customer was saved or created: never fails the save.</summary>
    public static async Task TryCustomerChangedAsync(IConfiguration configuration, Guid customerId, Guid? actor)
    {
        try
        {
            if (configuration["Database:ConnectionString"] is { Length: > 0 } cs)
                await CustomerChangedAsync(cs, customerId, actor, SellerCode(configuration), AuditPolicy.RequireDurable(configuration));
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException) { System.Diagnostics.Trace.TraceWarning("TA_CUSTOMER_SYNC_FAILED customer {0}: {1}", customerId, ex.Message); }
    }

    /// <summary>A buyer of <paramref name="sellerId"/> was saved: when the seller is T.A, write it to its T.A Portal customer.</summary>
    public static Task BuyerChangedAsync(string connectionString, Guid sellerId, Guid buyerId, Guid? actor, string sellerCode, bool requireDurable, CancellationToken ct = default) =>
        InTransactionAsync(connectionString, async (cn, tx) =>
        {
            if (await SellerIdAsync(cn, tx, sellerCode, ct) == sellerId) await BuyerToCustomerAsync(cn, tx, sellerId, buyerId, actor, overwrite: true, requireDurable, ct);
        }, ct);

    /// <summary>A T.A Portal customer (or a new Hóa đơn tự động account) was saved: write it to T.A's buyer list.</summary>
    public static Task CustomerChangedAsync(string connectionString, Guid customerId, Guid? actor, string sellerCode, bool requireDurable, CancellationToken ct = default) =>
        InTransactionAsync(connectionString, async (cn, tx) =>
        {
            if (await SellerIdAsync(cn, tx, sellerCode, ct) is Guid seller && seller != customerId)
                await CustomerToBuyerAsync(cn, tx, seller, customerId, actor, overwrite: true, requireDurable, ct);
        }, ct);

    /// <summary>Links or creates what is missing on either side (no overwrite). Returns (buyers linked, customers linked).</summary>
    public static async Task<(int Buyers, int Customers)> ReconcileAsync(string connectionString, string sellerCode, bool requireDurable, CancellationToken ct = default)
    {
        Guid? seller;
        List<Guid> buyers = [], customers = [];
        await using (var cn = new SqlConnection(connectionString))
        {
            await cn.OpenAsync(ct);
            if (!await LinkColumnAsync(cn, null, ct)) return (0, 0);
            seller = await SellerIdAsync(cn, null, sellerCode, ct);
            if (seller is null) return (0, 0);
            await using (var cmd = Command(cn, null, "SELECT Id FROM dbo.CustomerBuyers WHERE CustomerId=@s AND IsDeleted=0 AND LinkedCustomerId IS NULL ORDER BY CreatedAt", ("@s", seller)))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct)) buyers.Add(r.GetGuid(0));
        }
        foreach (var b in buyers)
            await InTransactionAsync(connectionString, (cn, tx) => BuyerToCustomerAsync(cn, tx, seller.Value, b, null, overwrite: false, requireDurable, ct), ct);
        await using (var cn = new SqlConnection(connectionString))
        {
            await cn.OpenAsync(ct);
            await using var cmd = Command(cn, null, """
SELECT c.Id FROM dbo.Customers c WHERE c.IsDeleted=0 AND c.Id<>@s
 AND NOT EXISTS(SELECT 1 FROM dbo.CustomerBuyers b WHERE b.CustomerId=@s AND b.IsDeleted=0 AND b.LinkedCustomerId=c.Id)
ORDER BY c.CreatedAt
""", ("@s", seller));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) customers.Add(r.GetGuid(0));
        }
        foreach (var c in customers)
            await InTransactionAsync(connectionString, (cn, tx) => CustomerToBuyerAsync(cn, tx, seller.Value, c, null, overwrite: false, requireDurable, ct), ct);
        return (buyers.Count, customers.Count);
    }

    // ---- buyer -> customer -----------------------------------------------------------------------------------

    private sealed record BuyerRow(string Code, string Name, string? LegalName, string? TaxCode, string? Identity, string? Phone, string? Email, string? Address, string? Type, Guid? Linked);
    private sealed record CustomerRow(string Code, string Name, string? TaxCode, string? Email, string? Phone, string? Address, string Type, bool Workspace);

    private static async Task BuyerToCustomerAsync(SqlConnection cn, SqlTransaction tx, Guid seller, Guid buyerId, Guid? actor, bool overwrite, bool requireDurable, CancellationToken ct)
    {
        BuyerRow? b;
        await using (var cmd = Command(cn, tx, "SELECT Code,Name,LegalName,TaxCode,IdentityNumber,Phone,Email,Address,BuyerType,LinkedCustomerId FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE Id=@b AND CustomerId=@s AND IsDeleted=0", ("@b", buyerId), ("@s", seller)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            b = await r.ReadAsync(ct) ? new(r.GetString(0), r.GetString(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), S(r, 7), S(r, 8), r.IsDBNull(9) ? null : r.GetGuid(9)) : null;
        if (b is null) return;
        var key = Key(b.TaxCode, b.Identity);
        var phone = Phone(b.Phone);
        var name = CustomerName(b.Name, b.LegalName);
        var type = CustomerType(b.Type, key);
        var email = Cut(Clean(b.Email), 256);
        var address = Cut(Clean(b.Address), 1000);

        Guid? target = null;
        if (b.Linked is Guid linked && linked != seller && await Exists(cn, tx, "SELECT 1 FROM dbo.Customers WHERE Id=@v AND IsDeleted=0", linked, ct)) target = linked;
        const string Free = "AND c.Id<>@s AND NOT EXISTS(SELECT 1 FROM dbo.CustomerBuyers x WHERE x.CustomerId=@s AND x.IsDeleted=0 AND x.LinkedCustomerId=c.Id AND x.Id<>@b)";
        if (target is null && key is not null)
            target = await One(cn, tx, $"SELECT TOP (2) c.Id FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE c.IsDeleted=0 AND {string.Format(CultureInfo.InvariantCulture, TaxSql, "c.TaxCode")}=@k {Free}",
                ct, ("@k", key), ("@s", seller), ("@b", buyerId));
        if (target is null && key is null && phone is not null)
            target = await One(cn, tx, $"SELECT TOP (2) c.Id FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE c.IsDeleted=0 AND c.TaxCode IS NULL AND {string.Format(CultureInfo.InvariantCulture, PhoneSql, "c.Phone")} IN (@p,@p84) {Free}",
                ct, ("@p", phone), ("@p84", "84" + phone[1..]), ("@s", seller), ("@b", buyerId));
        if (target is null && key is null)
            target = await One(cn, tx, $"SELECT TOP (2) c.Id FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE c.IsDeleted=0 AND c.TaxCode IS NULL AND c.Code=@code {Free}",
                ct, ("@code", b.Code.Trim()), ("@s", seller), ("@b", buyerId));

        var taxFree = key is not null && Fit(key, 50) is not null
            && !await Exists(cn, tx, $"SELECT 1 FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE c.IsDeleted=0 AND {string.Format(CultureInfo.InvariantCulture, TaxSql, "c.TaxCode")}=@v" + (target is null ? "" : " AND c.Id<>'" + target.Value.ToString() + "'"), key, ct);
        if (target is null)
        {
            var id = Guid.NewGuid();
            var code = await FreeCodeAsync(cn, tx, Cut(b.Code.Trim().ToUpperInvariant(), 46)!, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE Code=@v AND IsDeleted=0", ct);
            await Run(cn, tx, "INSERT dbo.Customers(Id,Code,Name,TaxCode,Email,Phone,Address,CustomerType,Status,IsActive,CreatedBy) VALUES(@id,@code,@name,@tax,@email,@phone,@address,@type,'ACTIVE',1,@by)", ct,
                ("@id", id), ("@code", code), ("@name", name), ("@tax", taxFree ? key : null), ("@email", email), ("@phone", Cut(Clean(b.Phone), 50)), ("@address", address), ("@type", type), ("@by", actor));
            await Audit(cn, tx, requireDurable, actor, "dbo.Customers", id, "{}", AuditSql.Json(("code", code), ("from", "CustomerBuyers"), ("buyerCode", b.Code), ("change", "CREATED")), ct);
            target = id;
        }
        else
        {
            var c = await ReadCustomer(cn, tx, target.Value, ct);
            if (c is null) return;
            // Operator 2026-12-03: a company that signed up on Hóa đơn tự động keeps its own details: linked only, never written.
            if (c.Workspace)
            {
                if (b.Linked != target) await Run(cn, tx, "UPDATE dbo.CustomerBuyers SET LinkedCustomerId=@t WHERE Id=@b AND CustomerId=@s", ct, ("@t", target), ("@b", buyerId), ("@s", seller));
                return;
            }
            // Overwrite only from a saved change; the reconcile only fills what is empty.
            var replace = overwrite;
            var next = c with
            {
                Name = replace ? name : c.Name,
                TaxCode = taxFree && (replace || c.TaxCode is null) ? key : c.TaxCode,
                Email = replace ? email ?? c.Email : c.Email ?? email,
                Phone = replace ? Cut(Clean(b.Phone), 50) ?? c.Phone : c.Phone ?? Cut(Clean(b.Phone), 50),
                Address = replace ? address ?? c.Address : c.Address ?? address,
                Type = replace ? type : c.Type
            };
            if (next != c)
            {
                await Run(cn, tx, "UPDATE dbo.Customers SET Name=@name,TaxCode=@tax,Email=@email,Phone=@phone,Address=@address,CustomerType=@type,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@by WHERE Id=@id AND IsDeleted=0", ct,
                    ("@id", target), ("@name", next.Name), ("@tax", next.TaxCode), ("@email", next.Email), ("@phone", next.Phone), ("@address", next.Address), ("@type", next.Type), ("@by", actor));
                await Audit(cn, tx, requireDurable, actor, "dbo.Customers", target.Value, State(c), AuditSql.Json(("from", "CustomerBuyers"), ("buyerCode", b.Code), ("change", "UPDATED"), ("state", State(next))), ct);
            }
        }
        if (b.Linked != target)
            await Run(cn, tx, "UPDATE dbo.CustomerBuyers SET LinkedCustomerId=@t WHERE Id=@b AND CustomerId=@s", ct, ("@t", target), ("@b", buyerId), ("@s", seller));
    }

    // ---- customer -> buyer -----------------------------------------------------------------------------------

    private static async Task CustomerToBuyerAsync(SqlConnection cn, SqlTransaction tx, Guid seller, Guid customerId, Guid? actor, bool overwrite, bool requireDurable, CancellationToken ct)
    {
        var c = await ReadCustomer(cn, tx, customerId, ct);
        if (c is null) return;
        var key = Key(c.TaxCode, null);
        var phone = Phone(c.Phone);
        var type = BuyerType(c.Type);

        var buyer = await One(cn, tx, "SELECT TOP (1) Id FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId=@s AND IsDeleted=0 AND LinkedCustomerId=@c", ct, ("@s", seller), ("@c", customerId));
        if (buyer is null && key is not null)
            buyer = await First(cn, tx, $"SELECT TOP (1) Id FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId=@s AND IsDeleted=0 AND LinkedCustomerId IS NULL AND ({string.Format(CultureInfo.InvariantCulture, TaxSql, "TaxCode")}=@k OR {string.Format(CultureInfo.InvariantCulture, TaxSql, "IdentityNumber")}=@k) ORDER BY CreatedAt",
                ct, ("@s", seller), ("@k", key));
        if (buyer is null && key is null && phone is not null)
            buyer = await One(cn, tx, $"SELECT TOP (2) Id FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId=@s AND IsDeleted=0 AND LinkedCustomerId IS NULL AND TaxCode IS NULL AND IdentityNumber IS NULL AND {string.Format(CultureInfo.InvariantCulture, PhoneSql, "Phone")} IN (@p,@p84)",
                ct, ("@s", seller), ("@p", phone), ("@p84", "84" + phone[1..]));
        // Neither side has a tax code / CCCD nor a common phone: the same customer code (lists imported from one another).
        if (buyer is null && key is null)
            buyer = await One(cn, tx, "SELECT TOP (2) Id FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId=@s AND IsDeleted=0 AND LinkedCustomerId IS NULL AND TaxCode IS NULL AND IdentityNumber IS NULL AND Code=@code",
                ct, ("@s", seller), ("@code", c.Code.Trim()));

        var name = Cut(c.Name.Trim(), 250)!;
        var tax = key is not null && !IsIdentity(key, type) ? Fit(key, 20) : null;
        var identity = key is not null && IsIdentity(key, type) ? key : null;
        var email = Cut(Clean(c.Email), 256);
        var buyerPhone = Fit(phone ?? Clean(c.Phone), 20);
        var address = Cut(Clean(c.Address), 500);
        if (buyer is null)
        {
            var code = await FreeCodeAsync(cn, tx, Cut(c.Code.Trim().ToUpperInvariant(), 46)!, "SELECT 1 FROM dbo.CustomerBuyers WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId='" + seller.ToString() + "' AND Code=@v AND IsDeleted=0", ct);
            var id = Guid.NewGuid();
            await Run(cn, tx, """
INSERT dbo.CustomerBuyers(Id,CustomerId,Code,Name,LegalName,TaxCode,IdentityNumber,Phone,Email,Address,BuyerType,IsActive,CreatedBy,LinkedCustomerId)
VALUES(@id,@s,@code,@name,@legal,@tax,@identity,@phone,@email,@address,@type,1,@by,@c)
""", ct, ("@id", id), ("@s", seller), ("@code", code), ("@name", name), ("@legal", type == "INDIVIDUAL" ? null : name), ("@tax", tax), ("@identity", identity),
                ("@phone", buyerPhone), ("@email", email), ("@address", address), ("@type", type), ("@by", actor), ("@c", customerId));
            await Audit(cn, tx, requireDurable, actor, "dbo.CustomerBuyers", id, "{}", AuditSql.Json(("code", code), ("from", "Customers"), ("customerCode", c.Code), ("change", "CREATED")), ct);
            return;
        }

        BuyerRow b;
        await using (var cmd = Command(cn, tx, "SELECT Code,Name,LegalName,TaxCode,IdentityNumber,Phone,Email,Address,BuyerType,LinkedCustomerId FROM dbo.CustomerBuyers WHERE Id=@b", ("@b", buyer)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            b = new(r.GetString(0), r.GetString(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), S(r, 7), S(r, 8), r.IsDBNull(9) ? null : r.GetGuid(9));
        }
        var sameKey = key is null || Key(b.TaxCode, null) == key || Key(b.Identity, null) == key;
        var next = b with
        {
            Name = overwrite && b.LegalName is null ? name : b.Name,
            LegalName = overwrite && b.LegalName is not null ? name : b.LegalName,
            TaxCode = !sameKey && (overwrite || Key(b.TaxCode, b.Identity) is null) && !IsIdentity(key!, b.Type ?? type) ? Fit(key, 20) ?? b.TaxCode : b.TaxCode,
            Identity = !sameKey && (overwrite || Key(b.TaxCode, b.Identity) is null) && IsIdentity(key!, b.Type ?? type) ? key : b.Identity,
            Phone = overwrite ? (Phone(b.Phone) == phone ? b.Phone : buyerPhone ?? b.Phone) : b.Phone ?? buyerPhone,
            Email = overwrite ? email ?? b.Email : b.Email ?? email,
            Address = overwrite ? address ?? b.Address : b.Address ?? address,
            Type = b.Type ?? type,
            Linked = customerId
        };
        if (next == b) return;
        await Run(cn, tx, """
UPDATE dbo.CustomerBuyers SET Name=@name,LegalName=@legal,TaxCode=@tax,IdentityNumber=@identity,Phone=@phone,Email=@email,Address=@address,BuyerType=@type,LinkedCustomerId=@c,
 UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@by WHERE Id=@b AND CustomerId=@s
""", ct, ("@b", buyer), ("@s", seller), ("@name", next.Name), ("@legal", next.LegalName), ("@tax", next.TaxCode), ("@identity", next.Identity), ("@phone", next.Phone),
            ("@email", next.Email), ("@address", next.Address), ("@type", next.Type), ("@c", customerId), ("@by", actor));
        if (next with { Linked = b.Linked } != b)
            await Audit(cn, tx, requireDurable, actor, "dbo.CustomerBuyers", buyer.Value, "{}", AuditSql.Json(("code", b.Code), ("from", "Customers"), ("customerCode", c.Code), ("change", "UPDATED")), ct);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------

    private static async Task InTransactionAsync(string connectionString, Func<SqlConnection, SqlTransaction, Task> work, CancellationToken ct)
    {
        await using var cn = new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        if (!await LinkColumnAsync(cn, null, ct)) return; // before migration 102
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await work(cn, tx);
            await tx.CommitAsync(ct);
        }
        catch
        {
            try { await tx.RollbackAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            throw;
        }
    }

    private static async Task<bool> LinkColumnAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = Command(cn, tx, "SELECT CASE WHEN COL_LENGTH(N'dbo.CustomerBuyers', N'LinkedCustomerId') IS NULL THEN 0 ELSE 1 END");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    private static async Task<Guid?> SellerIdAsync(SqlConnection cn, SqlTransaction? tx, string sellerCode, CancellationToken ct)
    {
        await using var cmd = Command(cn, tx, "SELECT TOP (1) Id FROM dbo.Customers WHERE Code=@c AND IsDeleted=0", ("@c", sellerCode));
        return await cmd.ExecuteScalarAsync(ct) is Guid g ? g : null;
    }

    private static async Task<CustomerRow?> ReadCustomer(SqlConnection cn, SqlTransaction tx, Guid id, CancellationToken ct)
    {
        await using var cmd = Command(cn, tx, """
SELECT Code,Name,TaxCode,Email,Phone,Address,CustomerType,
 CASE WHEN EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1) THEN 1 ELSE 0 END
FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE Id=@id AND IsDeleted=0
""", ("@id", id));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetString(0), r.GetString(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), r.GetString(6), r.GetInt32(7) == 1) : null;
    }

    private static string State(CustomerRow c) =>
        AuditSql.Json(("code", c.Code), ("name", c.Name), ("taxCode", c.TaxCode), ("email", c.Email), ("phone", c.Phone), ("address", c.Address), ("customerType", c.Type));

    private static async Task<string> FreeCodeAsync(SqlConnection cn, SqlTransaction tx, string code, string existsSql, CancellationToken ct)
    {
        if (code.Length == 0) code = "KH";
        var candidate = code;
        for (var n = 2; await Exists(cn, tx, existsSql, candidate, ct); n++) candidate = code + "-" + n.ToString(CultureInfo.InvariantCulture);
        return candidate;
    }

    private static async Task Audit(SqlConnection cn, SqlTransaction tx, bool requireDurable, Guid? actor, string entity, Guid id, string oldValues, string newValues, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await AuditSql.WriteOrThrowAsync(cn, tx, requireDurable, actor, AuditAction, entity, id.ToString(), oldValues, newValues, null);
    }

    private static async Task<bool> Exists(SqlConnection cn, SqlTransaction tx, string sql, object value, CancellationToken ct)
    {
        await using var cmd = Command(cn, tx, sql, ("@v", value));
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>The only matching row; null when none or more than one.</summary>
    private static async Task<Guid?> One(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct, params (string, object?)[] args)
    {
        await using var cmd = Command(cn, tx, sql, args);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var id = r.GetGuid(0);
        return await r.ReadAsync(ct) ? null : id;
    }

    private static async Task<Guid?> First(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct, params (string, object?)[] args)
    {
        await using var cmd = Command(cn, tx, sql, args);
        return await cmd.ExecuteScalarAsync(ct) is Guid g ? g : null;
    }

    private static async Task Run(SqlConnection cn, SqlTransaction tx, string sql, CancellationToken ct, params (string, object?)[] args)
    {
        await using var cmd = Command(cn, tx, sql, args);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static SqlCommand Command(SqlConnection cn, SqlTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return cmd;
    }

    private static string? S(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
}
