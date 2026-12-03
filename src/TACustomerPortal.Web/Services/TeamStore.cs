using Microsoft.Data.SqlClient;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Services;

// SERVICE-PACKAGES phase 5 (operator 2026-12-03): workspaces of one service account and their users.
// - Chủ tài khoản (OWNER): sees every workspace of the account (an OWNER membership in each), creates workspaces, buys.
// - Quản trị workspace (ADMIN): creates users and resets passwords, adds products, in the workspaces assigned to it.
// - Nhân viên (STAFF): creates orders and sends QR codes, sees every order of its workspace.
// The plan of the account limits the workspaces, the users (distinct people across the account, owner included) and the
// bank accounts per workspace; without a plan the limits are 1/1/1, an unlimited company has none.

public static class TeamRoles
{
    public const string Owner = "OWNER", Admin = "ADMIN", Staff = "STAFF", Viewer = "VIEWER";

    /// <summary>Roles a workspace admin or the owner can give from the portal.</summary>
    public static readonly IReadOnlyList<string> Assignable = [Admin, Staff];

    public static string Label(string role) => role switch
    {
        Owner => "Chủ tài khoản",
        Admin => "Quản trị workspace",
        Staff => "Nhân viên",
        Viewer => "Chỉ xem",
        _ => role
    };
}

public sealed record TeamLimits(int Workspaces, int Users, int BanksPerWorkspace, bool Unlimited)
{
    public static readonly TeamLimits NoPlan = new(1, 1, 1, false);
    public static readonly TeamLimits None = new(int.MaxValue, int.MaxValue, int.MaxValue, true);

    public static TeamLimits Of(ServicePlanTier? plan, bool unlimited) =>
        unlimited ? None : plan is null ? NoPlan : new(Math.Max(1, plan.MaxWorkspaces), Math.Max(1, plan.MaxUsers), Math.Max(1, plan.MaxBankAccountsPerWorkspace), false);

    public static string Text(int limit) => limit == int.MaxValue ? "không giới hạn" : limit.ToString("#,##0");
}

public sealed record TeamWorkspace(Guid Id, string Code, string Name, string? TaxCode, int Members, int Banks, bool IsAccount);

public sealed record TeamMember(Guid MembershipId, Guid UserId, string Name, string Username, string? Email, string? Phone, string Role,
    string? Department, string? Position, bool IsActive, DateTime? LastLoginUtc);

public sealed class TeamMemberInput
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Username { get; set; }
    public string? Department { get; set; }
    public string? Position { get; set; }
    public string Role { get; set; } = TeamRoles.Staff;
}

public sealed class TeamWorkspaceInput
{
    public string? Name { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
}

public enum TeamOutcome { Done, NotFound, LimitReached, UsernameTaken, EmailTaken, TaxCodeTaken, NotAllowed, AuditUnavailable }

public interface ITeamStore
{
    Task<IReadOnlyList<TeamWorkspace>> WorkspacesAsync(Guid accountId);
    Task<IReadOnlyList<TeamMember>> MembersAsync(Guid customerId);
    /// <summary>Distinct active people with an active membership in any workspace of the account.</summary>
    Task<int> UsersAsync(Guid accountId);
    Task<int> BanksAsync(Guid customerId);
    Task<(TeamOutcome Outcome, Guid Id)> CreateWorkspaceAsync(Guid accountId, TeamWorkspaceInput input, Guid actor);
    Task<(TeamOutcome Outcome, string? Username)> AddMemberAsync(Guid customerId, TeamMemberInput input, string passwordHash, Guid actor);
    Task<TeamOutcome> UpdateMemberAsync(Guid customerId, Guid membershipId, string role, string? department, string? position, bool active, Guid actor);
    /// <summary>Sets a new temporary password (changed at the next sign-in); returns the member for delivering it.</summary>
    Task<TeamMember?> ResetPasswordAsync(Guid customerId, Guid membershipId, string passwordHash, Guid actor);
}

public sealed class SqlTeamStore(IConfiguration configuration) : ITeamStore
{
    private SqlConnection Connection() => new(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));

    private bool RequireAudit => AuditPolicy.RequireDurable(configuration);

    public async Task<IReadOnlyList<TeamWorkspace>> WorkspacesAsync(Guid accountId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT c.Id,c.Code,c.Name,c.TaxCode,
 (SELECT COUNT(*) FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1),
 (SELECT COUNT(*) FROM dbo.CustomerBankAccounts b WHERE b.CustomerId=c.Id AND b.Status<>'DELETED'),
 CASE WHEN c.Id=@a THEN 1 ELSE 0 END
FROM dbo.Customers c WHERE (c.Id=@a OR c.ServiceAccountId=@a) AND c.IsDeleted=0
ORDER BY CASE WHEN c.Id=@a THEN 0 ELSE 1 END, c.Name
""", cn);
        cmd.Parameters.AddWithValue("@a", accountId);
        var list = new List<TeamWorkspace>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6) == 1));
        return list;
    }

    public async Task<IReadOnlyList<TeamMember>> MembersAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT m.Id,u.Id,u.DisplayName,u.Username,u.Email,u.Phone,m.PortalRole,m.Department,m.Position,CAST(CASE WHEN m.IsActive=1 AND u.IsActive=1 THEN 1 ELSE 0 END AS bit),u.LastLoginAt
FROM dbo.CustomerPortalMemberships m JOIN dbo.Users u ON u.Id=m.UserId
WHERE m.CustomerId=@c AND u.IsDeleted=0
ORDER BY CASE m.PortalRole WHEN 'OWNER' THEN 0 WHEN 'ADMIN' THEN 1 ELSE 2 END, u.DisplayName
""", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        var list = new List<TeamMember>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.GetBoolean(9), r.IsDBNull(10) ? null : DateTime.SpecifyKind(r.GetDateTime(10), DateTimeKind.Utc)));
        return list;
    }

    public async Task<int> UsersAsync(Guid accountId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT COUNT(DISTINCT m.UserId) FROM dbo.CustomerPortalMemberships m JOIN dbo.Customers c ON c.Id=m.CustomerId JOIN dbo.Users u ON u.Id=m.UserId
WHERE (c.Id=@a OR c.ServiceAccountId=@a) AND m.IsActive=1 AND u.IsActive=1 AND u.IsDeleted=0
""", cn);
        cmd.Parameters.AddWithValue("@a", accountId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    public async Task<int> BanksAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.CustomerBankAccounts WHERE CustomerId=@c AND Status<>'DELETED'", cn);
        cmd.Parameters.AddWithValue("@c", customerId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    public async Task<(TeamOutcome Outcome, Guid Id)> CreateWorkspaceAsync(Guid accountId, TeamWorkspaceInput x, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            var tax = string.IsNullOrWhiteSpace(x.TaxCode) ? null : x.TaxCode.Trim();
            if (tax is not null && await Scalar(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK,HOLDLOCK) WHERE TaxCode=@v AND IsDeleted=0", ("@v", tax)) is not null)
            { await tx.RollbackAsync(); return (TeamOutcome.TaxCodeTaken, Guid.Empty); }
            var type = await Scalar(cn, tx, "SELECT CustomerType FROM dbo.Customers WHERE Id=@a", ("@a", accountId)) as string;
            string code;
            if (tax is not null && await Scalar(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK,HOLDLOCK) WHERE Code=@v AND IsDeleted=0", ("@v", tax)) is null) code = tax;
            else
            {
                do code = "WS" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (await Scalar(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK,HOLDLOCK) WHERE Code=@v AND IsDeleted=0", ("@v", code)) is not null);
            }
            var id = Guid.NewGuid();
            await Run(cn, tx, """
INSERT dbo.Customers(Id,Code,Name,TaxCode,Address,CustomerType,Status,IsActive,CreatedBy,ServiceAccountId) VALUES(@id,@code,@name,@tax,@addr,@type,'ACTIVE',1,@u,@a);
INSERT dbo.CustomerPortalMemberships(Id,UserId,CustomerId,PortalRole,IsActive,CreatedBy)
 SELECT NEWID(),m.UserId,@id,'OWNER',1,@u FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=@a AND m.PortalRole='OWNER' AND m.IsActive=1;
""", ("@id", id), ("@code", code), ("@name", x.Name!.Trim()), ("@tax", tax), ("@addr", string.IsNullOrWhiteSpace(x.Address) ? null : x.Address.Trim()),
                ("@type", type ?? "BUSINESS"), ("@u", actor), ("@a", accountId));
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "CUSTOMER_WORKSPACE_CREATED", "dbo.Customers", id.ToString(), "{}",
                AuditSql.Json(("code", code), ("serviceAccountId", accountId), ("via", "CUSTOMER_PORTAL")), null);
            await tx.CommitAsync();
            return (TeamOutcome.Done, id);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return (TeamOutcome.AuditUnavailable, Guid.Empty); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { await tx.RollbackAsync(); return (TeamOutcome.TaxCodeTaken, Guid.Empty); }
    }

    public async Task<(TeamOutcome Outcome, string? Username)> AddMemberAsync(Guid customerId, TeamMemberInput x, string passwordHash, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            var email = string.IsNullOrWhiteSpace(x.Email) ? null : x.Email.Trim();
            if (email is not null && await Scalar(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK,HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", ("@v", email.ToUpperInvariant())) is not null)
            { await tx.RollbackAsync(); return (TeamOutcome.EmailTaken, null); }
            string username;
            if (!string.IsNullOrWhiteSpace(x.Username))
            {
                username = x.Username.Trim();
                if (await Scalar(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK,HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", ("@v", username.ToUpperInvariant())) is not null)
                { await tx.RollbackAsync(); return (TeamOutcome.UsernameTaken, null); }
            }
            else
            {
                var baseName = UsernameRules.FromFullName(x.Name);
                username = baseName;
                for (var n = 2; await Scalar(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK,HOLDLOCK) WHERE NormalizedUsername=@v", ("@v", username.ToUpperInvariant())) is not null; n++)
                    username = baseName + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            var userId = Guid.NewGuid();
            await Run(cn, tx, """
INSERT dbo.Users(Id,Username,NormalizedUsername,DisplayName,Email,NormalizedEmail,Phone,PasswordHash,MustChangePassword,Status,IsActive,CreatedBy)
VALUES(@id,@name,@nu,@display,@email,@ne,@phone,@hash,1,'ACTIVE',1,@actor);
INSERT dbo.CustomerPortalMemberships(Id,UserId,CustomerId,PortalRole,IsActive,CreatedBy,Department,Position) VALUES(NEWID(),@id,@c,@role,1,@actor,@dep,@pos);
""", ("@id", userId), ("@name", username), ("@nu", username.ToUpperInvariant()), ("@display", x.Name!.Trim()), ("@email", email), ("@ne", email?.ToUpperInvariant()),
                ("@phone", x.Phone), ("@hash", passwordHash), ("@actor", actor), ("@c", customerId), ("@role", x.Role), ("@dep", Cut(x.Department)), ("@pos", Cut(x.Position)));
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "CUSTOMER_MEMBER_CREATED", "dbo.CustomerPortalMemberships", userId.ToString(), "{}",
                AuditSql.Json(("customerId", customerId), ("role", x.Role), ("via", "CUSTOMER_PORTAL")), null);
            await tx.CommitAsync();
            return (TeamOutcome.Done, username);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return (TeamOutcome.AuditUnavailable, null); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { await tx.RollbackAsync(); return (TeamOutcome.UsernameTaken, null); }
    }

    public async Task<TeamOutcome> UpdateMemberAsync(Guid customerId, Guid membershipId, string role, string? department, string? position, bool active, Guid actor)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            // The owner's own membership is never changed here.
            var n = Convert.ToInt32(await Scalar(cn, tx, """
UPDATE dbo.CustomerPortalMemberships SET PortalRole=@role,Department=@dep,Position=@pos,IsActive=@active,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE Id=@id AND CustomerId=@c AND PortalRole<>'OWNER';
SELECT @@ROWCOUNT;
""", ("@role", role), ("@dep", Cut(department)), ("@pos", Cut(position)), ("@active", active), ("@actor", actor), ("@id", membershipId), ("@c", customerId)));
            if (n == 0) { await tx.RollbackAsync(); return TeamOutcome.NotFound; }
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "CUSTOMER_MEMBER_UPDATED", "dbo.CustomerPortalMemberships", membershipId.ToString(), "{}",
                AuditSql.Json(("role", role), ("active", active)), null);
            await tx.CommitAsync();
            return TeamOutcome.Done;
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return TeamOutcome.AuditUnavailable; }
    }

    public async Task<TeamMember?> ResetPasswordAsync(Guid customerId, Guid membershipId, string passwordHash, Guid actor)
    {
        var member = (await MembersAsync(customerId)).FirstOrDefault(m => m.MembershipId == membershipId && m.Role != TeamRoles.Owner);
        if (member is null) return null;
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            await Run(cn, tx, "UPDATE dbo.Users SET PasswordHash=@h,MustChangePassword=1,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE Id=@u",
                ("@h", passwordHash), ("@actor", actor), ("@u", member.UserId));
            await AuditSql.WriteOrThrowAsync(cn, tx, RequireAudit, actor, "CUSTOMER_MEMBER_PASSWORD_RESET", "dbo.Users", member.UserId.ToString(), "{}",
                AuditSql.Json(("customerId", customerId)), null);
            await tx.CommitAsync();
            return member;
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return null; }
    }

    private static string? Cut(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().Length <= 100 ? v.Trim() : v.Trim()[..100];

    private static async Task<object?> Scalar(SqlConnection cn, SqlTransaction tx, string sql, params (string Name, object? Value)[] values)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    private static async Task Run(SqlConnection cn, SqlTransaction tx, string sql, params (string Name, object? Value)[] values)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>The limits of the plan of a workspace's service account (phase 5).</summary>
public static class TeamLimitsReader
{
    public static async Task<(Guid Account, TeamLimits Limits)> ReadAsync(IServicePackageStore packages, Guid customerId, DateTime nowUtc)
    {
        var account = await packages.AccountOfAsync(customerId);
        var unlimited = await packages.IsUnlimitedAsync(account);
        var plan = ServicePackageRules.CurrentPlan(await packages.PurchasesAsync(account, ServicePurchaseStatus.Paid, 100), nowUtc)?.Plan;
        return (account, TeamLimits.Of(plan, unlimited));
    }
}
