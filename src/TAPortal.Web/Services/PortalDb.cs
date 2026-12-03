using Microsoft.Data.SqlClient;
using TAPortal.Web.Models;

namespace TAPortal.Web.Services;

public sealed record AuthUserSnapshot(Guid Id, string Username, string DisplayName, string? Email, string? Phone, string PasswordHash, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, IReadOnlyList<string>? RoleNames = null, bool MustChangePassword = false);

// Login-eligible user row only (IsDeleted=0 AND IsActive=1 AND Status='ACTIVE'); ineligible accounts look exactly like unknown ones.
// MustChangePassword: the next page is "Đổi mật khẩu" (initial or weak password; operator 2026-11-13).
public sealed record LoginCandidate(Guid Id, string Username, string DisplayName, string? Email, string? Phone, string PasswordHash, bool MustChangePassword = false);
// RoleNames: display names of the active roles (shown in the top bar instead of codes).
public sealed record AuthGrants(IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, IReadOnlyList<string>? RoleNames = null);

// AUD-23: the login pipeline performs one lookup, then PBKDF2, and loads roles/permissions only after the password matched,
// so a wrong password for an existing account does the same database work as an unknown username.
public interface IAdminAuthStore
{
    Task<LoginCandidate?> FindLoginCandidateAsync(string username);
    Task<AuthGrants> LoadGrantsAsync(Guid userId);
    Task TouchLoginAsync(Guid userId);
    /// <summary>Sets Users.MustChangePassword=1 (signed in with a weak password).</summary>
    Task RequirePasswordChangeAsync(Guid userId) => Task.CompletedTask;
}

// Operator 2026-11-14: Quản lý người dùng lists T.A staff accounts only. A customer account (it has a Customer Portal
// membership, no TAPortal role or permission and no employee record) is managed under its customer (Khách hàng >
// Tài khoản Hóa đơn tự động), not here. An account that is both (staff who also owns a customer) stays listed.
public static class StaffAccountSql
{
    public static string IsStaff(string alias) => $"""
(NOT EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships sm WHERE sm.UserId={alias}.Id)
 OR EXISTS(SELECT 1 FROM dbo.UserRoles sr WHERE sr.UserId={alias}.Id)
 OR EXISTS(SELECT 1 FROM dbo.UserPermissions sp WHERE sp.UserId={alias}.Id)
 OR EXISTS(SELECT 1 FROM dbo.Employees se WHERE se.UserId={alias}.Id AND se.IsDeleted=0))
""";

    public static readonly string StaffUsers = "SELECT u.Id,u.Username,u.DisplayName,u.Email,u.Phone,u.Status,u.IsActive FROM dbo.Users u WHERE u.IsDeleted=0 AND " + IsStaff("u") + " ORDER BY u.DisplayName";

    // Every account, staff and customer alike. Customer Portal candidates come from here (then accounts holding a TAPortal
    // role are removed): StaffUsers hides customer accounts, which made every customer account look like TA staff when
    // resetting its password from the customer's "Tài khoản Portal" tab.
    public const string AllUsers = "SELECT u.Id,u.Username,u.DisplayName,u.Email,u.Phone,u.Status,u.IsActive FROM dbo.Users u WHERE u.IsDeleted=0 ORDER BY u.DisplayName";
}

public sealed class PortalDb : IAdminAuthStore
{
    private readonly string _connectionString;
    private readonly ILogger<PortalDb> _logger;
    private readonly AdminAuditOptions _audit;

    public PortalDb(IConfiguration configuration, ILogger<PortalDb> logger, AdminAuditOptions audit)
    {
        _logger = logger;
        _audit = audit;
        _connectionString = configuration["Database:ConnectionString"] ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new InvalidOperationException("Missing Database:ConnectionString. Configure it through appsettings or Database__ConnectionString.");
        }
    }

    private SqlConnection Open() => new(_connectionString);

    public async Task<AuthUserSnapshot?> GetAuthUserAsync(string username)
    {
        var candidate = await FindLoginCandidateAsync(username);
        if (candidate is null) return null;
        var grants = await LoadGrantsAsync(candidate.Id);
        return new(candidate.Id, candidate.Username, candidate.DisplayName, candidate.Email, candidate.Phone, candidate.PasswordHash, grants.Roles, grants.Permissions, grants.RoleNames, candidate.MustChangePassword);
    }

    public async Task<LoginCandidate?> FindLoginCandidateAsync(string username)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        const string sql = """
SELECT TOP 1 Id,Username,DisplayName,Email,Phone,PasswordHash,MustChangePassword
FROM dbo.Users
WHERE NormalizedUsername=@u AND IsDeleted=0 AND IsActive=1 AND Status='ACTIVE';
""";
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@u", username.Trim().ToUpperInvariant());
        await using var rd = await cmd.ExecuteReaderAsync();
        if (!await rd.ReadAsync()) return null;
        return new(rd.GetGuid(0), rd.GetString(1), rd.GetString(2), rd.IsDBNull(3) ? null : rd.GetString(3), rd.IsDBNull(4) ? null : rd.GetString(4), rd.IsDBNull(5) ? string.Empty : rd.GetString(5), !rd.IsDBNull(6) && rd.GetBoolean(6));
    }

    public async Task<AuthGrants> LoadGrantsAsync(Guid id)
    {
        await using var cn = Open();
        await cn.OpenAsync();
        var roles = new List<string>();
        var roleNames = new List<string>();
        const string roleSql = """
SELECT r.Code,r.Name FROM dbo.UserRoles ur JOIN dbo.Roles r ON r.Id=ur.RoleId
WHERE ur.UserId=@id AND r.IsDeleted=0 AND r.IsActive=1 ORDER BY r.Name;
""";
        await using (var roleCmd = new SqlCommand(roleSql, cn))
        {
            roleCmd.Parameters.AddWithValue("@id", id);
            await using var rr = await roleCmd.ExecuteReaderAsync();
            while (await rr.ReadAsync()) { roles.Add(rr.GetString(0)); roleNames.Add(rr.GetString(1)); }
        }

        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string permSql = """
SELECT DISTINCT p.Code
FROM dbo.UserRoles ur
JOIN dbo.Roles r ON r.Id=ur.RoleId AND r.IsActive=1 AND r.IsDeleted=0
JOIN dbo.RolePermissions rp ON rp.RoleId=ur.RoleId
JOIN dbo.Permissions p ON p.Id=rp.PermissionId
WHERE ur.UserId=@id AND p.IsDeleted=0 AND p.IsActive=1
UNION
SELECT p.Code
FROM dbo.UserPermissions up
JOIN dbo.Permissions p ON p.Id=up.PermissionId
WHERE up.UserId=@id AND up.Effect='ALLOW' AND p.IsDeleted=0 AND p.IsActive=1;
""";
        await using (var permCmd = new SqlCommand(permSql, cn))
        {
            permCmd.Parameters.AddWithValue("@id", id);
            await using var pr = await permCmd.ExecuteReaderAsync();
            while (await pr.ReadAsync()) permissions.Add(pr.GetString(0));
        }

        const string denySql = """
SELECT p.Code FROM dbo.UserPermissions up
JOIN dbo.Permissions p ON p.Id=up.PermissionId
WHERE up.UserId=@id AND up.Effect='DENY' AND p.IsDeleted=0;
""";
        await using (var denyCmd = new SqlCommand(denySql, cn))
        {
            denyCmd.Parameters.AddWithValue("@id", id);
            await using var dr = await denyCmd.ExecuteReaderAsync();
            while (await dr.ReadAsync()) permissions.Remove(dr.GetString(0));
        }

        return new(roles, permissions.ToList(), roleNames);
    }

    public async Task TouchLoginAsync(Guid userId)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("UPDATE dbo.Users SET LastLoginAt=SYSUTCDATETIME() WHERE Id=@id", cn);
        cmd.Parameters.AddWithValue("@id", userId);
        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (SqlException ex) when (ex.Number == 229)
        {
            _logger.LogWarning(ex, "Unable to update LastLoginAt for user {UserId} because the database principal lacks UPDATE permission.", userId);
        }
    }

    public async Task<bool> UsernameExistsAsync(string username)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.Users WHERE NormalizedUsername=@u AND IsDeleted=0", cn);
        cmd.Parameters.AddWithValue("@u", username.Trim().ToUpperInvariant());
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
    }

    public const string CreateUserRoleSql = """
INSERT dbo.UserRoles(UserId,RoleId,CreatedBy)
SELECT @u,r.Id,@by FROM dbo.Roles r
WHERE r.Id=@r AND r.IsActive=1 AND r.IsDeleted=0
 AND EXISTS(SELECT 1 FROM dbo.Users a JOIN dbo.UserRoles aur ON aur.UserId=a.Id JOIN dbo.Roles ar ON ar.Id=aur.RoleId
  WHERE a.Id=@by AND a.IsActive=1 AND a.IsDeleted=0 AND a.Status='ACTIVE' AND ar.Code='SYS_ADMIN' AND ar.IsActive=1 AND ar.IsDeleted=0);
""";

    public async Task<Guid> CreateUserAsync(UserCreateVm vm, string passwordHash, Guid? createdBy = null, bool mustChangePassword = false)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var id = await InsertUserAsync(cn, tx, _audit.RequireDurableAudit, vm, passwordHash, createdBy, vm.RoleId.HasValue ? [vm.RoleId.Value] : [], null, mustChangePassword);
        await tx.CommitAsync();
        return id;
    }

    // The single user-creation path (Users page and employee accounts), run inside the caller's transaction: inserts the
    // ACTIVE user, grants each role through CreateUserRoleSql (active roles only; SYS_ADMIN only when the creator is an
    // active SYS_ADMIN, else UnauthorizedAccessException) and writes the USER_CREATED audit row (AuditUnavailableException
    // when durable audit is mandatory and could not be written). Nothing is committed here.
    // mustChangePassword: an initial/weak password handed out by staff, replaced at the first sign-in (operator 2026-11-13).
    public static async Task<Guid> InsertUserAsync(SqlConnection cn, SqlTransaction tx, bool requireDurableAudit, UserCreateVm vm, string passwordHash,
        Guid? createdBy, IReadOnlyCollection<Guid> roleIds, string? ipAddress, bool mustChangePassword = false)
    {
        var id = Guid.NewGuid();
        const string sql = """
INSERT dbo.Users(Id,Username,NormalizedUsername,Email,NormalizedEmail,Phone,DisplayName,PasswordHash,MustChangePassword,Status,IsActive,CreatedBy)
VALUES(@id,@username,@nu,@email,@ne,@phone,@name,@hash,@must,'ACTIVE',1,@createdBy);
""";
        await using (var cmd = new SqlCommand(sql, cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@username", vm.Username.Trim());
            cmd.Parameters.AddWithValue("@nu", vm.Username.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@email", (object?)vm.Email ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ne", string.IsNullOrWhiteSpace(vm.Email) ? DBNull.Value : vm.Email.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@phone", (object?)vm.Phone ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@name", vm.DisplayName.Trim());
            cmd.Parameters.AddWithValue("@hash", passwordHash);
            cmd.Parameters.AddWithValue("@must", mustChangePassword);
            cmd.Parameters.AddWithValue("@createdBy", (object?)createdBy ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        foreach (var roleId in roleIds.Distinct())
        {
            // Only an active, non-deleted role, and only when the creator is an active SYS_ADMIN (role management is SYS_ADMIN only).
            await using var roleCmd = new SqlCommand(CreateUserRoleSql, cn, tx);
            roleCmd.Parameters.AddWithValue("@u", id);
            roleCmd.Parameters.AddWithValue("@r", roleId);
            roleCmd.Parameters.Add("@by", System.Data.SqlDbType.UniqueIdentifier).Value = (object?)createdBy ?? DBNull.Value;
            if (await roleCmd.ExecuteNonQueryAsync() != 1)
                throw new UnauthorizedAccessException("The selected role cannot be granted by this account.");
        }
        // AUD-35: account creation (possibly with SYS_ADMIN) is audited in the same transaction; throws AuditUnavailableException when mandatory.
        var roles = roleIds.Distinct().ToList();
        await AuditSql.WriteOrThrowAsync(cn, tx, requireDurableAudit, createdBy, "USER_CREATED", "dbo.Users", id.ToString(), "{}",
            roles.Count <= 1
                ? AuditSql.Json(("username", vm.Username.Trim()), ("displayName", vm.DisplayName.Trim()), ("email", vm.Email), ("roleId", roles.Count == 1 ? roles[0] : null))
                : AuditSql.Json(("username", vm.Username.Trim()), ("displayName", vm.DisplayName.Trim()), ("email", vm.Email), ("roleIds", string.Join(",", roles))), ipAddress);
        return id;
    }

    public async Task RequirePasswordChangeAsync(Guid userId)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("UPDATE dbo.Users SET MustChangePassword=1 WHERE Id=@id AND MustChangePassword=0", cn);
        cmd.Parameters.AddWithValue("@id", userId);
        await cmd.ExecuteNonQueryAsync();
    }

    // A password the user chose: MustChangePassword is cleared.
    public async Task UpdatePasswordAsync(Guid userId, string passwordHash)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using (var cmd = new SqlCommand("UPDATE dbo.Users SET PasswordHash=@h,MustChangePassword=0,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@id WHERE Id=@id", cn, tx))
        {
            cmd.Parameters.AddWithValue("@h", passwordHash);
            cmd.Parameters.AddWithValue("@id", userId);
            await cmd.ExecuteNonQueryAsync();
        }
        // AUD-35: credential change event only; hashes are never written to the audit row.
        await AuditSql.WriteOrThrowAsync(cn, tx, _audit.RequireDurableAudit, userId, "USER_PASSWORD_CHANGED", "dbo.Users", userId.ToString(), "{}", "{}", null);
        await tx.CommitAsync();
    }

    public async Task<bool> EmailInUseAsync(string? email, Guid? exceptUserId)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.Users WHERE NormalizedEmail=@e AND IsDeleted=0 AND (@id IS NULL OR Id<>@id)", cn);
        cmd.Parameters.AddWithValue("@e", email.Trim().ToUpperInvariant());
        cmd.Parameters.Add("@id", System.Data.SqlDbType.UniqueIdentifier).Value = (object?)exceptUserId ?? DBNull.Value;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
    }

    public async Task<Dictionary<Guid, List<string>>> GetUserRoleMapAsync()
    {
        var map = new Dictionary<Guid, List<string>>();
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT ur.UserId,r.Name FROM dbo.UserRoles ur JOIN dbo.Roles r ON r.Id=ur.RoleId WHERE r.IsDeleted=0 ORDER BY r.Name", cn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync())
        {
            if (!map.TryGetValue(rd.GetGuid(0), out var list)) map[rd.GetGuid(0)] = list = new();
            list.Add(rd.GetString(1));
        }
        return map;
    }

    public Task<List<PortalUser>> GetUsersAsync() => ReadUsersAsync(StaffAccountSql.StaffUsers);

    public Task<List<PortalUser>> GetAllUsersAsync() => ReadUsersAsync(StaffAccountSql.AllUsers);

    private async Task<List<PortalUser>> ReadUsersAsync(string sql)
    {
        var list = new List<PortalUser>();
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) list.Add(new(rd.GetGuid(0),rd.GetString(1),rd.GetString(2),rd.IsDBNull(3)?null:rd.GetString(3),rd.IsDBNull(4)?null:rd.GetString(4),rd.GetString(5),rd.GetBoolean(6)));
        return list;
    }

    public async Task<List<PortalRole>> GetRolesAsync()
    {
        var list = new List<PortalRole>();
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT Id,Code,Name,Description,IsSystem,IsActive FROM dbo.Roles WHERE IsDeleted=0 ORDER BY IsSystem DESC,Name", cn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) list.Add(new(rd.GetGuid(0),rd.GetString(1),rd.GetString(2),rd.IsDBNull(3)?null:rd.GetString(3),rd.GetBoolean(4),rd.GetBoolean(5)));
        return list;
    }

    public async Task<List<PortalMenu>> GetMenusAsync()
    {
        var list = new List<PortalMenu>();
        await using var cn = Open(); await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT Id,ParentId,Code,Name,Icon,Route,SortOrder,IsVisible,IsActive FROM dbo.Menus WHERE IsDeleted=0 ORDER BY SortOrder,Name", cn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) list.Add(new(rd.GetGuid(0),rd.IsDBNull(1)?null:rd.GetGuid(1),rd.GetString(2),rd.GetString(3),rd.IsDBNull(4)?null:rd.GetString(4),rd.IsDBNull(5)?null:rd.GetString(5),rd.GetInt32(6),rd.GetBoolean(7),rd.GetBoolean(8)));
        return list;
    }

    public async Task<List<CustomerRow>> GetCustomersAsync()
    {
        var list = new List<CustomerRow>();
        await using var cn = Open(); await cn.OpenAsync();
        // UsesInvoice (operator 2026-12-03): the company has its own account on Hóa đơn tự động (an active portal membership).
        await using var cmd = new SqlCommand("""
SELECT c.Id,c.Code,c.Name,c.TaxCode,c.Email,c.Phone,c.Status,c.IsActive,
 CASE WHEN EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1) THEN 1 ELSE 0 END
FROM dbo.Customers c WHERE c.IsDeleted=0 ORDER BY c.Name
""", cn);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) list.Add(new(rd.GetGuid(0),rd.GetString(1),rd.GetString(2),rd.IsDBNull(3)?null:rd.GetString(3),rd.IsDBNull(4)?null:rd.GetString(4),rd.IsDBNull(5)?null:rd.GetString(5),rd.GetString(6),rd.GetBoolean(7),rd.GetInt32(8)==1));
        return list;
    }

    public async Task EnsureAdminAsync(string passwordHash)
    {
        await using var cn = Open(); await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();

        var roleId = Guid.NewGuid();
        const string roleSql = """
IF NOT EXISTS(SELECT 1 FROM dbo.Roles WHERE Code='SYS_ADMIN' AND IsDeleted=0)
 INSERT dbo.Roles(Id,Code,Name,Description,IsSystem,IsActive) VALUES(@rid,'SYS_ADMIN',N'Quản trị hệ thống',N'Quản trị toàn bộ hệ thống',1,1);
SELECT TOP 1 Id FROM dbo.Roles WHERE Code='SYS_ADMIN' AND IsDeleted=0;
""";
        await using (var roleCmd = new SqlCommand(roleSql, cn, tx))
        {
            roleCmd.Parameters.AddWithValue("@rid", roleId);
            roleId = (Guid)(await roleCmd.ExecuteScalarAsync())!;
        }

        Guid userId;
        await using (var find = new SqlCommand("SELECT TOP 1 Id FROM dbo.Users WHERE NormalizedUsername='ADMIN' AND IsDeleted=0", cn, tx))
        {
            var existing = await find.ExecuteScalarAsync();
            if (existing is Guid id) userId = id;
            else
            {
                userId = Guid.NewGuid();
                const string userSql = """
INSERT dbo.Users(Id,Username,NormalizedUsername,Email,NormalizedEmail,DisplayName,PasswordHash,Status,IsActive)
VALUES(@id,'admin','ADMIN','admin@ta.local','ADMIN@TA.LOCAL',N'T.A Administrator',@hash,'ACTIVE',1);
""";
                await using var add = new SqlCommand(userSql, cn, tx);
                add.Parameters.AddWithValue("@id", userId);
                add.Parameters.AddWithValue("@hash", passwordHash);
                await add.ExecuteNonQueryAsync();
            }
        }

        await using (var ur = new SqlCommand("IF NOT EXISTS(SELECT 1 FROM dbo.UserRoles WHERE UserId=@u AND RoleId=@r) INSERT dbo.UserRoles(UserId,RoleId) VALUES(@u,@r)", cn, tx))
        {
            ur.Parameters.AddWithValue("@u", userId); ur.Parameters.AddWithValue("@r", roleId); await ur.ExecuteNonQueryAsync();
        }
        await using (var rp = new SqlCommand("INSERT dbo.RolePermissions(RoleId,PermissionId) SELECT @r,p.Id FROM dbo.Permissions p WHERE p.IsDeleted=0 AND NOT EXISTS(SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId=@r AND x.PermissionId=p.Id)", cn, tx))
        {
            rp.Parameters.AddWithValue("@r", roleId); await rp.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }
}
