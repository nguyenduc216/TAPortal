using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace TACustomerPortal.Web.Services;

// "Thu định kỳ" (migration 086; operator 2026-12-02): buyers billed every month, kept in one table the seller reviews each
// month: change a buyer's amount or description ("cập nhật thẻ"), make the month's QRs and send them by Zalo with a send
// status per buyer. Buyers still owing money are shown apart ("Công nợ") until the seller bills them for this month anyway.
// Every method filters by the signed-in customer's id in SQL.

/// <summary>One buyer's monthly plan. <paramref name="Content"/> may hold {thang} and {nam}; the amount includes VAT.</summary>
public sealed record RecurringPlan(Guid Id, Guid ContactId, string Content, decimal Amount, string TaxRateCode, int SendDay, bool IsActive);

/// <summary>One plan in one month (Period = yyyyMM): the order made for it and how it was sent.</summary>
public sealed record RecurringRun(Guid Id, Guid PlanId, int Period, Guid? OrderId, bool BillDespiteDebt, string SendStatus, int SendCount, DateTime? SentAt, string? SendError);

public static class RecurringSendStatus
{
    public const string None = "NONE", Sent = "SENT", Failed = "FAILED";
}

public static partial class RecurringMath
{
    public const int MaxContent = 200;
    public const string Example = "Học phí tháng {thang}/{nam}";
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    public static int Period(int year, int month) => year * 100 + month;

    /// <summary>The month (yyyyMM) of a UTC time in Vietnam.</summary>
    public static int Period(DateTime utc) { var vn = utc + Vietnam; return Period(vn.Year, vn.Month); }

    /// <summary>"2026-12" (the month picker) or "202612"; null when it is not a month.</summary>
    public static int? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var m = MonthPattern().Match(value.Trim());
        if (!m.Success) return null;
        var year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        return year is >= 2000 and <= 9999 && month is >= 1 and <= 12 ? Period(year, month) : null;
    }

    [GeneratedRegex(@"^(\d{4})-?(\d{2})$")]
    private static partial Regex MonthPattern();

    public static int Year(int period) => period / 100;
    public static int Month(int period) => period % 100;
    public static string Label(int period) => $"{Month(period)}/{Year(period)}";
    public static string Input(int period) => $"{Year(period):0000}-{Month(period):00}";
    public static int Add(int period, int months)
    {
        var total = Year(period) * 12 + Month(period) - 1 + months;
        return Period(total / 12, total % 12 + 1);
    }

    /// <summary>The sending date of a month: the plan's day, or the month's last day when the month is shorter (31 → 28/2).</summary>
    public static DateOnly SendDate(int period, int day) =>
        new(Year(period), Month(period), Math.Min(day, DateTime.DaysInMonth(Year(period), Month(period))));

    /// <summary>
    /// The month's description: {thang} and {nam} become the month and year ("Học phí tháng {thang}/{nam}" → "Học phí tháng
    /// 12/2026"), so it changes by itself every month. A description without them stays as it is.
    /// </summary>
    public static string Content(string template, int period) =>
        Placeholder().Replace(template.Trim(), m => m.Groups[1].Value.StartsWith("th", StringComparison.OrdinalIgnoreCase) ? Month(period).ToString(CultureInfo.InvariantCulture)
            : Year(period).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\{\s*(thang|tháng|nam|năm)\s*\}", RegexOptions.IgnoreCase)]
    private static partial Regex Placeholder();

    public static bool HasPlaceholder(string template) => Placeholder().IsMatch(template);
}

public interface IRecurringStore
{
    Task<IReadOnlyList<RecurringPlan>> PlansAsync(Guid customerId);
    Task<RecurringPlan?> PlanAsync(Guid customerId, Guid id);
    /// <summary>Inserts (Id empty) or updates a plan; returns its id.</summary>
    Task<Guid> SavePlanAsync(Guid customerId, RecurringPlan plan, Guid actor);
    Task SetPlanActiveAsync(Guid customerId, Guid id, bool active, Guid actor);
    Task<IReadOnlyList<RecurringRun>> RunsAsync(Guid customerId, int period);
    /// <summary>The plan's run for the month, created when missing.</summary>
    Task<RecurringRun> EnsureRunAsync(Guid customerId, Guid planId, int period);
    /// <summary>Links the month's order; false when another order was linked meanwhile (the run no longer holds <paramref name="expected"/>).</summary>
    Task<bool> AttachOrderAsync(Guid customerId, Guid runId, Guid? expected, Guid orderId, Guid actor);
    /// <summary>A buyer still owing money is billed for this month anyway (true) or goes back to "Công nợ" (false).</summary>
    Task SetBillDespiteDebtAsync(Guid customerId, Guid runId, bool value, Guid actor);
    /// <summary>Records one Zalo send of the month's QR: sent, or failed with why.</summary>
    Task RecordSendAsync(Guid customerId, Guid runId, string? error, DateTime atUtc, Guid actor);
}

public sealed class SqlRecurringStore(IConfiguration configuration) : IRecurringStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private const string PlanColumns = "Id,ContactId,Content,Amount,TaxRateCode,SendDay,IsActive";
    private const string RunColumns = "Id,PlanId,Period,OrderId,BillDespiteDebt,SendStatus,SendCount,SentAt,SendError";

    private static RecurringPlan ReadPlan(SqlDataReader r) =>
        new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetDecimal(3), r.GetString(4), r.GetByte(5), r.GetBoolean(6));

    private static RecurringRun ReadRun(SqlDataReader r) =>
        new(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.GetBoolean(4), r.GetString(5), r.GetInt32(6),
            r.IsDBNull(7) ? null : r.GetDateTime(7), r.IsDBNull(8) ? null : r.GetString(8));

    public async Task<IReadOnlyList<RecurringPlan>> PlansAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {PlanColumns} FROM dbo.CustomerRecurringPlans WHERE CustomerId=@c ORDER BY SendDay, CreatedAt", ("@c", customerId));
        var list = new List<RecurringPlan>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadPlan(r));
        return list;
    }

    public async Task<RecurringPlan?> PlanAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {PlanColumns} FROM dbo.CustomerRecurringPlans WHERE CustomerId=@c AND Id=@id", ("@c", customerId), ("@id", id));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadPlan(r) : null;
    }

    public async Task<Guid> SavePlanAsync(Guid customerId, RecurringPlan plan, Guid actor)
    {
        await using var cn = await Open();
        var args = new (string, object?)[] { ("@c", customerId), ("@id", plan.Id), ("@contact", plan.ContactId), ("@content", plan.Content), ("@amount", plan.Amount),
            ("@tax", plan.TaxRateCode), ("@day", (byte)plan.SendDay), ("@a", actor) };
        if (plan.Id == Guid.Empty)
        {
            await using var insert = Command(cn, """
INSERT dbo.CustomerRecurringPlans(CustomerId,ContactId,Content,Amount,TaxRateCode,SendDay,CreatedBy) OUTPUT INSERTED.Id
VALUES(@c,@contact,@content,@amount,@tax,@day,@a)
""", args);
            return (Guid)(await insert.ExecuteScalarAsync())!;
        }
        await using var update = Command(cn, """
UPDATE dbo.CustomerRecurringPlans SET ContactId=@contact,Content=@content,Amount=@amount,TaxRateCode=@tax,SendDay=@day,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
WHERE CustomerId=@c AND Id=@id
""", args);
        await update.ExecuteNonQueryAsync();
        return plan.Id;
    }

    public async Task SetPlanActiveAsync(Guid customerId, Guid id, bool active, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerRecurringPlans SET IsActive=@v,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c AND Id=@id",
            ("@c", customerId), ("@id", id), ("@v", active), ("@a", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<RecurringRun>> RunsAsync(Guid customerId, int period)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {RunColumns} FROM dbo.CustomerRecurringRuns WHERE CustomerId=@c AND Period=@p", ("@c", customerId), ("@p", period));
        var list = new List<RecurringRun>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadRun(r));
        return list;
    }

    public async Task<RecurringRun> EnsureRunAsync(Guid customerId, Guid planId, int period)
    {
        await using var cn = await Open();
        // The plan must be this customer's; a second request creating the same run at the same time hits the unique index.
        await using (var insert = Command(cn, """
IF NOT EXISTS (SELECT 1 FROM dbo.CustomerRecurringRuns WHERE PlanId=@plan AND Period=@p)
 AND EXISTS (SELECT 1 FROM dbo.CustomerRecurringPlans WHERE CustomerId=@c AND Id=@plan)
INSERT dbo.CustomerRecurringRuns(CustomerId,PlanId,Period) VALUES(@c,@plan,@p)
""", ("@c", customerId), ("@plan", planId), ("@p", period)))
        {
            try { await insert.ExecuteNonQueryAsync(); }
            catch (SqlException ex) when (ex.Number is 2601 or 2627) { }
        }
        await using var read = Command(cn, $"SELECT {RunColumns} FROM dbo.CustomerRecurringRuns WHERE CustomerId=@c AND PlanId=@plan AND Period=@p",
            ("@c", customerId), ("@plan", planId), ("@p", period));
        await using var r = await read.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadRun(r) : throw new InvalidOperationException("Recurring plan not found for this customer.");
    }

    public async Task<bool> AttachOrderAsync(Guid customerId, Guid runId, Guid? expected, Guid orderId, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerRecurringRuns SET OrderId=@o,SendStatus='NONE',SendError=NULL,SentAt=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
WHERE CustomerId=@c AND Id=@id AND ((@e IS NULL AND OrderId IS NULL) OR OrderId=@e)
""", ("@c", customerId), ("@id", runId), ("@e", expected), ("@o", orderId), ("@a", actor));
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    public async Task SetBillDespiteDebtAsync(Guid customerId, Guid runId, bool value, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerRecurringRuns SET BillDespiteDebt=@v,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c AND Id=@id",
            ("@c", customerId), ("@id", runId), ("@v", value), ("@a", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task RecordSendAsync(Guid customerId, Guid runId, string? error, DateTime atUtc, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerRecurringRuns SET SendStatus=CASE WHEN @e IS NULL THEN 'SENT' ELSE 'FAILED' END,SendError=@e,SendCount=SendCount+CASE WHEN @e IS NULL THEN 1 ELSE 0 END,
 SentAt=CASE WHEN @e IS NULL THEN @t ELSE SentAt END,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
WHERE CustomerId=@c AND Id=@id
""", ("@c", customerId), ("@id", runId), ("@e", error is null ? null : error.Length <= 500 ? error : error[..500]), ("@t", atUtc), ("@a", actor));
        await cmd.ExecuteNonQueryAsync();
    }
}
