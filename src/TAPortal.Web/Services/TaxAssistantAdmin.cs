using Microsoft.Data.SqlClient;
using TAPortal.Shared;
using TAWebsite.Core.Tools;

namespace TAPortal.Web.Services;

// Admin → Website TA → Trợ lý AI thuế: settings, API key and usage history of the tax tool's AI assistant
// (TAWebsite.Core.Tools.TaxAssistant). Settings live in dbo.WebsiteToolSettings, usage in dbo.WebsiteToolAiUsage (migration 109).
// Every settings / key change is written to dbo.AuditLogs; the key itself is never written anywhere in clear text.

public sealed record TaxAssistantFilter(DateTime FromVn, DateTime ToVn, string? Outcome, string? Ip, string? Device, string? Search);

public sealed record TaxAssistantRow(long Id, DateTime CreatedAt, string DeviceId, string? LocalId, string? Fingerprint, string? IpHash, string? IpPrefix, string Channel,
    string InputText, string Outcome, string? Summary, decimal? Revenue, string? BestKey, string Model, int InputTokens, int OutputTokens, decimal CostUsd, int DurationMs,
    string? Error, string? UserAgent, string? FormJson = null, string? Reply = null)
{
    /// <summary>Opens the public tax tool with the figures the assistant filled (null when nothing was filled).</summary>
    public string? ToolLink(string siteUrl) => string.IsNullOrEmpty(FormJson) ? null : siteUrl + TaxAssistantLink.Query(FormJson);
}

public sealed record TaxAssistantGroup(string Key, string Label, int Uses, int Counted, long InputTokens, long OutputTokens, decimal CostUsd, DateTime Last);

public sealed record TaxAssistantDay(DateTime Day, int Uses, int Counted, long Tokens, decimal CostUsd);

public sealed record TaxAssistantStats(int Uses, int Filled, int OffTopic, int Limited, int Errors, int Devices, int Ips, long InputTokens, long OutputTokens, decimal CostUsd,
    IReadOnlyList<TaxAssistantDay> Days, IReadOnlyList<TaxAssistantGroup> ByIp, IReadOnlyList<TaxAssistantGroup> ByDevice, IReadOnlyList<TaxAssistantRow> Rows);

public interface ITaxAssistantAdmin
{
    Task<(TaxAssistantSettings Settings, bool TablesReady)> SettingsAsync();
    Task SaveSettingsAsync(Guid actor, string? ip, TaxAssistantSettings settings);
    Task SaveKeyAsync(Guid actor, string? ip, string apiKey, string source);
    Task RemoveKeyAsync(Guid actor, string? ip);
    Task<TaxAssistantStats> StatsAsync(TaxAssistantFilter filter);
}

public sealed class SqlTaxAssistantAdmin(IConfiguration configuration, AdminAuditOptions audit) : ITaxAssistantAdmin
{
    private const string Ready = "SELECT CASE WHEN OBJECT_ID(N'dbo.WebsiteToolSettings',N'U') IS NOT NULL AND OBJECT_ID(N'dbo.WebsiteToolAiUsage',N'U') IS NOT NULL THEN 1 ELSE 0 END;";
    private const string Upsert = """
MERGE dbo.WebsiteToolSettings AS t USING (SELECT @key AS SettingKey) AS s ON t.SettingKey=s.SettingKey
WHEN MATCHED THEN UPDATE SET Value=@value, UpdatedAt=SYSUTCDATETIME(), UpdatedBy=@by
WHEN NOT MATCHED THEN INSERT(SettingKey, Value, UpdatedAt, UpdatedBy) VALUES(@key, @value, SYSUTCDATETIME(), @by);
""";
    private const string UpsertSecret = """
MERGE dbo.WebsiteToolSettings AS t USING (SELECT @key AS SettingKey) AS s ON t.SettingKey=s.SettingKey
WHEN MATCHED THEN UPDATE SET Value=@value, Secret=@secret, UpdatedAt=SYSUTCDATETIME(), UpdatedBy=@by
WHEN NOT MATCHED THEN INSERT(SettingKey, Value, Secret, UpdatedAt, UpdatedBy) VALUES(@key, @value, @secret, SYSUTCDATETIME(), @by);
""";
    private const string Where = """
 WHERE u.CreatedAt>=@from AND u.CreatedAt<@to
   AND (@outcome IS NULL OR u.Outcome=@outcome)
   AND (@ip IS NULL OR u.IpHash=@ip OR u.IpPrefix=@ip)
   AND (@device IS NULL OR u.DeviceId=@device OR u.LocalId=@device OR u.FingerprintHash=@device)
   AND (@q IS NULL OR u.InputText LIKE @q OR u.Summary LIKE @q)
""";
    private const string Counted = "u.Outcome IN ('filled','off-topic')";

    private string? ConnectionString => configuration["Database:ConnectionString"];

    public async Task<(TaxAssistantSettings Settings, bool TablesReady)> SettingsAsync()
    {
        await using var cn = await Open();
        if (Convert.ToInt32(await new SqlCommand(Ready, cn).ExecuteScalarAsync()) != 1) return (new TaxAssistantSettings(), false);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var hasKey = false;
        DateTime? updated = null;
        await using var cmd = new SqlCommand(TaxAssistantSql.Settings, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            values[r.GetString(0)] = r.IsDBNull(1) ? null : r.GetString(1);
            if (r.GetString(0) == TaxAssistantSettings.KeyApiKey && !r.IsDBNull(2)) hasKey = true;
            var at = r.GetDateTime(3);
            if (updated is null || at > updated) updated = at;
        }
        return (TaxAssistantSettings.From(values, hasKey, updated), true);
    }

    public async Task SaveSettingsAsync(Guid actor, string? ip, TaxAssistantSettings s)
    {
        var values = new (string Key, string Value)[]
        {
            (TaxAssistantSettings.KeyEnabled, s.Enabled ? "1" : "0"), (TaxAssistantSettings.KeyModel, s.Model),
            (TaxAssistantSettings.KeyPerDevice, s.PerDevicePerDay.ToString()), (TaxAssistantSettings.KeyPerIp, s.PerIpPerDay.ToString()),
            (TaxAssistantSettings.KeyTotal, s.TotalPerDay.ToString()), (TaxAssistantSettings.KeyMaxChars, s.MaxChars.ToString())
        };
        await Write(actor, ip, "WEBSITE_TAXAI_SETTINGS", AuditSql.Json(values.Select(v => (v.Key, (object?)v.Value)).ToArray()), async (cn, tx) =>
        {
            foreach (var (key, value) in values) await Exec(cn, tx, Upsert, ("@key", key), ("@value", value), ("@by", actor.ToString()));
        });
    }

    public Task SaveKeyAsync(Guid actor, string? ip, string apiKey, string source) =>
        Write(actor, ip, "WEBSITE_TAXAI_KEY_SET", AuditSql.Json(("source", source), ("suffix", apiKey.Length > 4 ? apiKey[^4..] : "")), (cn, tx) =>
            Exec(cn, tx, UpsertSecret, ("@key", TaxAssistantSettings.KeyApiKey), ("@value", source), ("@secret", TaxAssistantSecret.Protect(apiKey)), ("@by", actor.ToString())));

    public Task RemoveKeyAsync(Guid actor, string? ip) =>
        Write(actor, ip, "WEBSITE_TAXAI_KEY_REMOVE", "{}", (cn, tx) =>
            Exec(cn, tx, "DELETE dbo.WebsiteToolSettings WHERE SettingKey=@key;", ("@key", TaxAssistantSettings.KeyApiKey)));

    public async Task<TaxAssistantStats> StatsAsync(TaxAssistantFilter f)
    {
        await using var cn = await Open();
        var from = f.FromVn.Date.AddHours(-7);
        var to = f.ToVn.Date.AddDays(1).AddHours(-7);
        string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var parameters = new (string, object)[]
        {
            ("@from", from), ("@to", to), ("@outcome", (object?)Clean(f.Outcome) ?? DBNull.Value), ("@ip", (object?)Clean(f.Ip) ?? DBNull.Value),
            ("@device", (object?)Clean(f.Device) ?? DBNull.Value), ("@q", Clean(f.Search) is string q ? $"%{q.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]")}%" : DBNull.Value)
        };
        var sql = $"""
SELECT COUNT(1), SUM(CASE WHEN u.Outcome='filled' THEN 1 ELSE 0 END), SUM(CASE WHEN u.Outcome='off-topic' THEN 1 ELSE 0 END),
 SUM(CASE WHEN u.Outcome='limited' THEN 1 ELSE 0 END), SUM(CASE WHEN u.Outcome='error' THEN 1 ELSE 0 END),
 COUNT(DISTINCT u.DeviceId), COUNT(DISTINCT u.IpHash), ISNULL(SUM(CAST(u.InputTokens AS bigint)),0), ISNULL(SUM(CAST(u.OutputTokens AS bigint)),0), ISNULL(SUM(u.CostUsd),0)
FROM dbo.WebsiteToolAiUsage u {Where};
SELECT CAST(DATEADD(hour,7,u.CreatedAt) AS date), COUNT(1), SUM(CASE WHEN {Counted} THEN 1 ELSE 0 END), ISNULL(SUM(CAST(u.InputTokens AS bigint)+u.OutputTokens),0), ISNULL(SUM(u.CostUsd),0)
FROM dbo.WebsiteToolAiUsage u {Where} GROUP BY CAST(DATEADD(hour,7,u.CreatedAt) AS date) ORDER BY 1;
SELECT TOP 20 ISNULL(u.IpHash,''), MAX(ISNULL(u.IpPrefix,'')), COUNT(1), SUM(CASE WHEN {Counted} THEN 1 ELSE 0 END), ISNULL(SUM(CAST(u.InputTokens AS bigint)),0), ISNULL(SUM(CAST(u.OutputTokens AS bigint)),0), ISNULL(SUM(u.CostUsd),0), MAX(u.CreatedAt)
FROM dbo.WebsiteToolAiUsage u {Where} GROUP BY ISNULL(u.IpHash,'') ORDER BY 3 DESC, 8 DESC;
SELECT TOP 20 u.DeviceId, MAX(ISNULL(u.IpPrefix,'')), COUNT(1), SUM(CASE WHEN {Counted} THEN 1 ELSE 0 END), ISNULL(SUM(CAST(u.InputTokens AS bigint)),0), ISNULL(SUM(CAST(u.OutputTokens AS bigint)),0), ISNULL(SUM(u.CostUsd),0), MAX(u.CreatedAt)
FROM dbo.WebsiteToolAiUsage u {Where} GROUP BY u.DeviceId ORDER BY 3 DESC, 8 DESC;
SELECT TOP 300 u.Id, u.CreatedAt, u.DeviceId, u.LocalId, u.FingerprintHash, u.IpHash, u.IpPrefix, u.Channel, u.InputText, u.Outcome, u.Summary, u.Revenue, u.BestKey, u.Model,
 u.InputTokens, u.OutputTokens, u.CostUsd, u.DurationMs, u.Error, u.UserAgent, u.FormJson, u.Reply
FROM dbo.WebsiteToolAiUsage u {Where} ORDER BY u.CreatedAt DESC, u.Id DESC;
""";
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (n, v) in parameters) cmd.Parameters.AddWithValue(n, v);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        int I(int i) => r.IsDBNull(i) ? 0 : r.GetInt32(i);
        var totals = (Uses: I(0), Filled: I(1), Off: I(2), Limited: I(3), Errors: I(4), Devices: I(5), Ips: I(6), In: r.GetInt64(7), Out: r.GetInt64(8), Cost: r.GetDecimal(9));
        var days = new List<TaxAssistantDay>();
        await r.NextResultAsync();
        while (await r.ReadAsync()) days.Add(new(r.GetDateTime(0), r.GetInt32(1), r.GetInt32(2), r.GetInt64(3), r.GetDecimal(4)));
        async Task<List<TaxAssistantGroup>> Groups()
        {
            var list = new List<TaxAssistantGroup>();
            await r.NextResultAsync();
            while (await r.ReadAsync()) list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt64(4), r.GetInt64(5), r.GetDecimal(6), r.GetDateTime(7)));
            return list;
        }
        var byIp = await Groups();
        var byDevice = await Groups();
        var rows = new List<TaxAssistantRow>();
        await r.NextResultAsync();
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        while (await r.ReadAsync())
            rows.Add(new(r.GetInt64(0), r.GetDateTime(1), r.GetString(2), S(3), S(4), S(5), S(6), r.GetString(7), r.GetString(8), r.GetString(9), S(10),
                r.IsDBNull(11) ? null : r.GetDecimal(11), S(12), r.GetString(13), r.GetInt32(14), r.GetInt32(15), r.GetDecimal(16), r.GetInt32(17), S(18), S(19), S(20), S(21)));
        return new(totals.Uses, totals.Filled, totals.Off, totals.Limited, totals.Errors, totals.Devices, totals.Ips, totals.In, totals.Out, totals.Cost, days, byIp, byDevice, rows);
    }

    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(ConnectionString);
        await cn.OpenAsync();
        return cn;
    }

    private async Task Write(Guid actor, string? ip, string action, string newValues, Func<SqlConnection, SqlTransaction, Task> work)
    {
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await work(cn, tx);
        await AuditSql.WriteOrThrowAsync(cn, tx, audit.RequireDurableAudit, actor, action, "WebsiteToolSettings", "taxAi", "", newValues, ip);
        await tx.CommitAsync();
    }

    private static async Task Exec(SqlConnection cn, SqlTransaction tx, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}
