using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Billing;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Services;

// SERVICE-PACKAGES phase 6 (operator 2026-12-03): API keys of a workspace (plans with API: Doanh nghiệp). A key is shown once;
// only its SHA-256 hash and its first characters are stored. A key works only while the account's plan includes the API.

public sealed record ApiKeyInfo(Guid Id, string Name, string Prefix, DateTime CreatedAtUtc, DateTime? LastUsedAtUtc, DateTime? RevokedAtUtc);

/// <summary>The workspace a valid key belongs to, and the user who created it (recorded as the actor of API changes).</summary>
public sealed record ApiCaller(Guid CustomerId, Guid KeyId, Guid ActorId);

public enum ApiAuthResult { Ok, Invalid, NoFeature }

public static class ApiKeyRules
{
    public const string Header = "X-Api-Key";
    public static string NewKey() => "hdtd_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
    public static string Prefix(string key) => key.Length <= 12 ? key : key[..12];
}

public interface IApiKeyStore
{
    Task<bool> HasFeatureAsync(Guid customerId);
    Task<IReadOnlyList<ApiKeyInfo>> KeysAsync(Guid customerId);
    Task<(Guid Id, string Key)> CreateAsync(Guid customerId, string name, Guid actor);
    Task<bool> RevokeAsync(Guid customerId, Guid id, Guid actor);
    Task<(ApiAuthResult Result, ApiCaller? Caller)> AuthenticateAsync(string? key);
}

public sealed class SqlApiKeyStore(IConfiguration configuration) : IApiKeyStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    public async Task<bool> HasFeatureAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand($"SELECT CASE WHEN OBJECT_ID(N'dbo.CustomerApiKeys',N'U') IS NULL THEN 0 WHEN {ServiceFeatureSql.Has("HasApi")} THEN 1 ELSE 0 END", cn);
        cmd.Parameters.AddWithValue("@fc", customerId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
    }

    public async Task<IReadOnlyList<ApiKeyInfo>> KeysAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("IF OBJECT_ID(N'dbo.CustomerApiKeys',N'U') IS NOT NULL SELECT Id,Name,Prefix,CreatedAt,LastUsedAt,RevokedAt FROM dbo.CustomerApiKeys WHERE CustomerId=@c ORDER BY CreatedAt DESC", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<ApiKeyInfo>();
        await using var r = await cmd.ExecuteReaderAsync();
        static DateTime U(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
        while (await r.ReadAsync())
            list.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), U(r.GetDateTime(3)), r.IsDBNull(4) ? null : U(r.GetDateTime(4)), r.IsDBNull(5) ? null : U(r.GetDateTime(5))));
        return list;
    }

    public async Task<(Guid Id, string Key)> CreateAsync(Guid customerId, string name, Guid actor)
    {
        var key = ApiKeyRules.NewKey();
        var id = Guid.NewGuid();
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using (var cmd = new SqlCommand("INSERT dbo.CustomerApiKeys(Id,CustomerId,Name,Prefix,KeyHash,CreatedBy) VALUES(@id,@c,@n,@p,@h,@a)", cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@c", customerId);
            cmd.Parameters.AddWithValue("@n", name);
            cmd.Parameters.AddWithValue("@p", ApiKeyRules.Prefix(key));
            cmd.Parameters.Add("@h", System.Data.SqlDbType.VarBinary, 32).Value = ApiKeyRules.Hash(key);
            cmd.Parameters.AddWithValue("@a", actor);
            await cmd.ExecuteNonQueryAsync();
        }
        await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), actor, "CUSTOMER_API_KEY_CREATED", "dbo.CustomerApiKeys", id.ToString(), "{}",
            AuditSql.Json(("customerId", customerId), ("prefix", ApiKeyRules.Prefix(key))), null);
        await tx.CommitAsync();
        return (id, key);
    }

    public async Task<bool> RevokeAsync(Guid customerId, Guid id, Guid actor)
    {
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using (var cmd = new SqlCommand("UPDATE dbo.CustomerApiKeys SET RevokedAt=SYSUTCDATETIME(),RevokedBy=@a WHERE Id=@id AND CustomerId=@c AND RevokedAt IS NULL; SELECT @@ROWCOUNT;", cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@c", customerId);
            cmd.Parameters.AddWithValue("@a", actor);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 0) { await tx.RollbackAsync(); return false; }
        }
        await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), actor, "CUSTOMER_API_KEY_REVOKED", "dbo.CustomerApiKeys", id.ToString(), "{}", "{}", null);
        await tx.CommitAsync();
        return true;
    }

    public async Task<(ApiAuthResult Result, ApiCaller? Caller)> AuthenticateAsync(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !key.StartsWith("hdtd_", StringComparison.Ordinal) || key.Length > 100) return (ApiAuthResult.Invalid, null);
        await using var cn = await Open();
        await using var cmd = new SqlCommand($"""
DECLARE @fc uniqueidentifier, @id uniqueidentifier, @a uniqueidentifier;
SELECT @fc=k.CustomerId,@id=k.Id,@a=k.CreatedBy FROM dbo.CustomerApiKeys k JOIN dbo.Customers c ON c.Id=k.CustomerId
WHERE k.KeyHash=@h AND k.RevokedAt IS NULL AND c.IsActive=1 AND c.IsDeleted=0;
IF @id IS NULL BEGIN SELECT 0,NULL,NULL,NULL; RETURN; END
UPDATE dbo.CustomerApiKeys SET LastUsedAt=SYSUTCDATETIME() WHERE Id=@id AND (LastUsedAt IS NULL OR LastUsedAt<DATEADD(minute,-1,SYSUTCDATETIME()));
SELECT CASE WHEN {ServiceFeatureSql.Has("HasApi")} THEN 2 ELSE 1 END,@fc,@id,@a;
""", cn);
        cmd.Parameters.Add("@h", System.Data.SqlDbType.VarBinary, 32).Value = ApiKeyRules.Hash(key.Trim());
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return (ApiAuthResult.Invalid, null);
        return r.GetInt32(0) switch
        {
            2 => (ApiAuthResult.Ok, new ApiCaller(r.GetGuid(1), r.GetGuid(2), r.GetGuid(3))),
            1 => (ApiAuthResult.NoFeature, null),
            _ => (ApiAuthResult.Invalid, null)
        };
    }
}
