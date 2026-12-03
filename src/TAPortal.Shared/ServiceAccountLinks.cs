using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace TAPortal.Shared;

// SERVICE-PACKAGES phase 5 follow-up (operator 2026-12-03): T.A Admin puts an existing workspace (a customer that signed up,
// bought from the landing page or was created in Admin) under another customer's service account, so they share one plan,
// or takes it out again. Agreed rules: a workspace with its own unexpired or pending plan, its own unlimited setting, or
// overage not settled cannot be moved; the account owners become owners of the workspace (as for a workspace created in
// "Người dùng & workspace"), and the workspace's other owners become admins.

public enum ServiceLinkOutcome
{
    Done, NotFound, AccountNotFound, SameCustomer, TargetIsWorkspace, AlreadyLinked, NotLinked, HasWorkspaces, HasPlan, Unlimited, HasDebt, AuditUnavailable
}

/// <summary>A workspace of a service account.</summary>
public sealed record ServiceLinkedWorkspace(Guid Id, string Code, string Name);

/// <param name="Account">The service account the customer belongs to (itself when it is not linked).</param>
/// <param name="Workspaces">The other workspaces of that account.</param>
public sealed record ServiceAccountInfo(Guid CustomerId, ServiceLinkedWorkspace Account, IReadOnlyList<ServiceLinkedWorkspace> Workspaces)
{
    public bool IsLinked => Account.Id != CustomerId;
}

/// <summary>What the checks read about the workspace (and the target account when linking).</summary>
public sealed record ServiceLinkState(bool WorkspaceExists, bool Linked, int OwnWorkspaces, int OpenPlans, bool Unlimited, int OpenOverage,
    bool? TargetExists = null, Guid? TargetId = null, bool TargetIsWorkspace = false);

public static class ServiceLinkRules
{
    public static ServiceLinkOutcome CheckLink(Guid workspaceId, ServiceLinkState s) =>
        !s.WorkspaceExists ? ServiceLinkOutcome.NotFound
        : s.TargetExists != true ? ServiceLinkOutcome.AccountNotFound
        : s.TargetId == workspaceId ? ServiceLinkOutcome.SameCustomer
        : s.TargetIsWorkspace ? ServiceLinkOutcome.TargetIsWorkspace
        : s.Linked ? ServiceLinkOutcome.AlreadyLinked
        : s.OwnWorkspaces > 0 ? ServiceLinkOutcome.HasWorkspaces
        : s.OpenPlans > 0 ? ServiceLinkOutcome.HasPlan
        : s.Unlimited ? ServiceLinkOutcome.Unlimited
        : s.OpenOverage > 0 ? ServiceLinkOutcome.HasDebt
        : ServiceLinkOutcome.Done;

    public static ServiceLinkOutcome CheckUnlink(ServiceLinkState s) =>
        !s.WorkspaceExists ? ServiceLinkOutcome.NotFound
        : !s.Linked ? ServiceLinkOutcome.NotLinked
        : s.OpenOverage > 0 ? ServiceLinkOutcome.HasDebt
        : ServiceLinkOutcome.Done;

    public static string Message(ServiceLinkOutcome o, bool link) => o switch
    {
        ServiceLinkOutcome.Done => link ? "Đã gắn workspace vào tài khoản dịch vụ. Chủ tài khoản thành chủ workspace; workspace dùng chung gói của tài khoản."
                                        : "Đã tách workspace thành tài khoản dịch vụ riêng. Từ nay workspace cần gói riêng.",
        ServiceLinkOutcome.NotFound => "Không tìm thấy khách hàng.",
        ServiceLinkOutcome.AccountNotFound => "Không tìm thấy tài khoản dịch vụ theo mã đã nhập (hoặc khách hàng đó đang ngừng hoạt động).",
        ServiceLinkOutcome.SameCustomer => "Không thể gắn một khách hàng vào chính nó.",
        ServiceLinkOutcome.TargetIsWorkspace => "Mã đã nhập là một workspace của tài khoản khác. Hãy nhập mã của tài khoản dịch vụ (khách hàng chủ).",
        ServiceLinkOutcome.AlreadyLinked => "Workspace đang thuộc một tài khoản dịch vụ khác. Tách ra trước rồi gắn lại.",
        ServiceLinkOutcome.NotLinked => "Khách hàng này đang là tài khoản dịch vụ riêng, không có gì để tách.",
        ServiceLinkOutcome.HasWorkspaces => "Khách hàng này đang là tài khoản dịch vụ có workspace khác bên dưới, nên không gắn vào tài khoản khác được.",
        ServiceLinkOutcome.HasPlan => "Workspace còn gói dịch vụ riêng chưa hết hạn hoặc đang chờ thanh toán. Chờ gói hết hạn (hoặc hủy giao dịch chờ) rồi gắn.",
        ServiceLinkOutcome.Unlimited => "Workspace đang bật không giới hạn lượt giao dịch. Tắt thiết lập đó trước khi gắn.",
        ServiceLinkOutcome.HasDebt => "Còn giao dịch vượt gói chưa lập phiếu thu hoặc phiếu thu chưa thanh toán. Xử lý xong rồi thực hiện lại.",
        ServiceLinkOutcome.AuditUnavailable => "Không ghi được nhật ký kiểm toán nên chưa thay đổi gì.",
        _ => "Chưa thực hiện được."
    };
}

public interface IServiceAccountLinkStore
{
    Task<ServiceAccountInfo?> InfoAsync(Guid customerId);
    Task<ServiceLinkOutcome> LinkAsync(Guid workspaceId, string accountCode, Guid actor);
    Task<ServiceLinkOutcome> UnlinkAsync(Guid workspaceId, Guid actor);
}

public sealed class SqlServiceAccountLinkStore(IConfiguration configuration) : IServiceAccountLinkStore
{
    private SqlConnection Connection() => new(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));

    public async Task<ServiceAccountInfo?> InfoAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
IF COL_LENGTH(N'dbo.Customers',N'ServiceAccountId') IS NULL RETURN;
DECLARE @a uniqueidentifier = (SELECT COALESCE(ServiceAccountId,Id) FROM dbo.Customers WHERE Id=@c AND IsDeleted=0);
SELECT c.Id,c.Code,c.Name,CASE WHEN c.Id=@a THEN 1 ELSE 0 END FROM dbo.Customers c
WHERE @a IS NOT NULL AND (c.Id=@a OR c.ServiceAccountId=@a) AND c.IsDeleted=0 ORDER BY CASE WHEN c.Id=@a THEN 0 ELSE 1 END, c.Code;
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        ServiceLinkedWorkspace? account = null;
        var others = new List<ServiceLinkedWorkspace>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var w = new ServiceLinkedWorkspace(r.GetGuid(0), r.GetString(1), r.GetString(2));
            if (r.GetInt32(3) == 1) account = w; else if (w.Id != customerId) others.Add(w);
        }
        return account is null ? null : new(customerId, account, others);
    }

    // The state of workspace @w, read under update locks so the checks and the change happen together.
    private const string StateSql = """
SELECT
 CASE WHEN EXISTS(SELECT 1 FROM dbo.Customers WITH (UPDLOCK,HOLDLOCK) WHERE Id=@w AND IsDeleted=0) THEN 1 ELSE 0 END,
 CASE WHEN EXISTS(SELECT 1 FROM dbo.Customers WHERE Id=@w AND ServiceAccountId IS NOT NULL) THEN 1 ELSE 0 END,
 (SELECT COUNT(*) FROM dbo.Customers WHERE ServiceAccountId=@w AND IsDeleted=0),
 (SELECT COUNT(*) FROM dbo.ServicePackagePurchases WHERE CustomerId=@w AND (Status='PENDING' OR (Status='PAID' AND (ExpiresAt IS NULL OR ExpiresAt>SYSUTCDATETIME())
   AND (IsPlan=1 OR InvoicesRemaining>0 OR TransactionsRemaining>0)))),
 CAST(ISNULL((SELECT UnlimitedTransactions FROM dbo.Customers WHERE Id=@w),0) AS int),
 (SELECT COUNT(*) FROM dbo.ServiceUsageEntries e WHERE e.CustomerId=@w AND e.Kind='OVERAGE'
   AND (e.BillId IS NULL OR EXISTS(SELECT 1 FROM dbo.ServiceOverageBills b WHERE b.Id=e.BillId AND b.Status='ISSUED')))
 + (SELECT COUNT(*) FROM dbo.ServiceOverageBills WHERE CustomerId=@w AND Status='ISSUED'),
 (SELECT TOP 1 Id FROM dbo.Customers WHERE Code=@code AND IsDeleted=0 AND IsActive=1),
 CASE WHEN EXISTS(SELECT 1 FROM dbo.Customers WHERE Code=@code AND IsDeleted=0 AND ServiceAccountId IS NOT NULL) THEN 1 ELSE 0 END
""";

    private static async Task<ServiceLinkState> StateAsync(SqlConnection cn, SqlTransaction tx, Guid workspaceId, string? code)
    {
        await using var cmd = new SqlCommand(StateSql, cn, tx);
        cmd.Parameters.AddWithValue("@w", workspaceId);
        cmd.Parameters.AddWithValue("@code", (object?)code ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return new(r.GetInt32(0) == 1, r.GetInt32(1) == 1, r.GetInt32(2), r.GetInt32(3), r.GetInt32(4) == 1, r.GetInt32(5),
            code is null ? null : !r.IsDBNull(6), r.IsDBNull(6) ? null : r.GetGuid(6), r.GetInt32(7) == 1);
    }

    private static async Task Run(SqlConnection cn, SqlTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<ServiceLinkOutcome> LinkAsync(Guid workspaceId, string accountCode, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            var state = await StateAsync(cn, tx, workspaceId, accountCode.Trim());
            var outcome = ServiceLinkRules.CheckLink(workspaceId, state);
            if (outcome != ServiceLinkOutcome.Done) { await tx.RollbackAsync(); return outcome; }
            var account = state.TargetId!.Value;
            await Run(cn, tx, """
UPDATE dbo.Customers SET ServiceAccountId=@a,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@u WHERE Id=@w;
-- the workspace's own owners that do not own the account become admins
UPDATE m SET PortalRole='ADMIN' FROM dbo.CustomerPortalMemberships m
WHERE m.CustomerId=@w AND m.PortalRole='OWNER'
  AND NOT EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships o WHERE o.CustomerId=@a AND o.UserId=m.UserId AND o.PortalRole='OWNER' AND o.IsActive=1);
-- the account owners own the workspace (as for a workspace created by the account)
UPDATE m SET PortalRole='OWNER',IsActive=1 FROM dbo.CustomerPortalMemberships m
WHERE m.CustomerId=@w AND EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships o WHERE o.CustomerId=@a AND o.UserId=m.UserId AND o.PortalRole='OWNER' AND o.IsActive=1);
INSERT dbo.CustomerPortalMemberships(Id,UserId,CustomerId,PortalRole,IsActive,CreatedBy)
 SELECT NEWID(),o.UserId,@w,'OWNER',1,@u FROM dbo.CustomerPortalMemberships o
 WHERE o.CustomerId=@a AND o.PortalRole='OWNER' AND o.IsActive=1
   AND NOT EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=@w AND m.UserId=o.UserId);
""", ("@a", account), ("@w", workspaceId), ("@u", actor));
            await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), actor, "CUSTOMER_SERVICE_ACCOUNT_LINKED", "dbo.Customers", workspaceId.ToString(),
                "{}", AuditSql.Json(("serviceAccountId", account)), null);
            await tx.CommitAsync();
            return ServiceLinkOutcome.Done;
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return ServiceLinkOutcome.AuditUnavailable; }
    }

    public async Task<ServiceLinkOutcome> UnlinkAsync(Guid workspaceId, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            var outcome = ServiceLinkRules.CheckUnlink(await StateAsync(cn, tx, workspaceId, null));
            if (outcome != ServiceLinkOutcome.Done) { await tx.RollbackAsync(); return outcome; }
            Guid? before;
            await using (var q = new SqlCommand("SELECT ServiceAccountId FROM dbo.Customers WHERE Id=@w", cn, tx))
            {
                q.Parameters.AddWithValue("@w", workspaceId);
                before = await q.ExecuteScalarAsync() as Guid?;
            }
            await Run(cn, tx, "UPDATE dbo.Customers SET ServiceAccountId=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@u WHERE Id=@w;", ("@w", workspaceId), ("@u", actor));
            await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), actor, "CUSTOMER_SERVICE_ACCOUNT_UNLINKED", "dbo.Customers", workspaceId.ToString(),
                AuditSql.Json(("serviceAccountId", before)), "{}", null);
            await tx.CommitAsync();
            return ServiceLinkOutcome.Done;
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return ServiceLinkOutcome.AuditUnavailable; }
    }
}
