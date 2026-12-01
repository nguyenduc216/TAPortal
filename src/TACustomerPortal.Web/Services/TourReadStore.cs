using Microsoft.Data.SqlClient;

namespace TACustomerPortal.Web.Services;

// Page guides marked as read (migration 085, operator 2026-12-01): "Đánh dấu đã đọc, không hiển thị lại" is kept for the
// account, so the guide never opens by itself again on any browser or device. Rows are per account, not per company.
public interface ITourReadStore
{
    Task<IReadOnlyList<string>> ReadAsync(Guid userId, CancellationToken ct = default);
    Task MarkAsync(Guid userId, string tourId, CancellationToken ct = default);
}

public sealed class SqlTourReadStore(IConfiguration configuration) : ITourReadStore
{
    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync(ct);
        return cn;
    }

    public async Task<IReadOnlyList<string>> ReadAsync(Guid userId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand("SELECT TourId FROM dbo.CustomerTourReads WHERE UserId=@u", cn);
        cmd.Parameters.AddWithValue("@u", userId);
        var ids = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetString(0));
        return ids;
    }

    public async Task MarkAsync(Guid userId, string tourId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = new SqlCommand(
            "IF NOT EXISTS (SELECT 1 FROM dbo.CustomerTourReads WHERE UserId=@u AND TourId=@t) INSERT dbo.CustomerTourReads(UserId,TourId) VALUES(@u,@t)", cn);
        cmd.Parameters.AddWithValue("@u", userId);
        cmd.Parameters.Add("@t", System.Data.SqlDbType.VarChar, 40).Value = tourId;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
