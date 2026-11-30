using Microsoft.Data.SqlClient;

namespace TAPortal.Web.Services;

/// <summary>A company on Hóa đơn tự động that Admin can let share T.A's Zalo OA (picked by name, saved by tax code).</summary>
public sealed record SharedOaCompany(string TaxCode, string Name);

public interface ISharedOaCompanyStore
{
    Task<IReadOnlyList<SharedOaCompany>> ListAsync(CancellationToken ct = default);
}

// Operator 2026-11-30: "Doanh nghiệp dùng chung OA" is chosen from a typed suggestion list, not typed as tax codes.
// The companies offered are the ones with an active Hóa đơn tự động account and a tax code.
public static class SharedOaCompanySql
{
    public const string List = """
SELECT LTRIM(RTRIM(c.TaxCode)) AS TaxCode, c.Name
FROM dbo.Customers c
WHERE c.IsDeleted=0 AND c.TaxCode IS NOT NULL AND LTRIM(RTRIM(c.TaxCode))<>''
  AND EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1)
ORDER BY c.Name;
""";
}

public sealed class SqlSharedOaCompanyStore(IConfiguration configuration) : ISharedOaCompanyStore
{
    public async Task<IReadOnlyList<SharedOaCompany>> ListAsync(CancellationToken ct = default)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"]);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(SharedOaCompanySql.List, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<SharedOaCompany>();
        while (await r.ReadAsync(ct)) list.Add(new(r.GetString(0), r.IsDBNull(1) ? r.GetString(0) : r.GetString(1)));
        return list;
    }
}
