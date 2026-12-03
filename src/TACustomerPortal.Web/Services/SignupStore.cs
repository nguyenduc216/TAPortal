using Microsoft.Data.SqlClient;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Services;

/// <summary>A company signing itself up: the company (dbo.Customers), its first user (dbo.Users) and the OWNER membership.</summary>
public sealed record SignupRequest(string? TaxCode, string CompanyName, string CustomerType, string? Address, string ContactName, string? Email, string Phone, string PasswordHash, string? Ip, string? TermsVersion = null, string? Username = null);

public enum SignupOutcome { Created, TaxCodeTaken, EmailTaken, AuditUnavailable, UsernameTaken }

public sealed record SignupResult(SignupOutcome Outcome, Guid UserId = default, Guid CustomerId = default, string? CustomerCode = null, string? Username = null);

public interface ISignupStore
{
    Task<SignupResult> RegisterAsync(SignupRequest request);
    /// <summary>Operator 2026-12-03: whether a sign-in name is taken (as a username or another account's email), for the live check.</summary>
    Task<bool> UsernameTakenAsync(string username) => Task.FromResult(false);
    /// <summary>Operator 2026-12-03: the sign-in name of the account owned by this phone (a verified Zalo phone only), if any.</summary>
    Task<string?> OwnerUsernameByPhoneAsync(string phone) => Task.FromResult<string?>(null);
    /// <summary>Operator 2026-12-03: whether a company with this tax code already has an owner account (the package goes there).</summary>
    Task<bool> TaxCodeHasAccountAsync(string taxCode) => Task.FromResult(false);
}

/// <summary>
/// Operator decision 2026-11-06: a company that signs up uses the portal at once (no T.A approval); it picks a service
/// package and pays by transfer, which T.A confirms as before. One transaction: tax code and email are checked under
/// locks, the customer code is the tax code, the email is the username, and the sign-up is audited.
/// Operator 2026-11-12: an individual may sign up without a tax code (code "CN" + 8 random digits), and the password is a
/// generated one sent by email, so the user must change it at first login (MustChangePassword = 1).
/// </summary>
public sealed class SqlSignupStore(IConfiguration configuration) : ISignupStore
{
    public const string AuditAction = "CUSTOMER_SELF_REGISTERED";

    public async Task<SignupResult> RegisterAsync(SignupRequest x)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        try
        {
            if (x.TaxCode is not null && await Exists(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE TaxCode=@v AND IsDeleted=0", x.TaxCode))
            { await tx.RollbackAsync(); return new(SignupOutcome.TaxCodeTaken); }
            // Operator 2026-12-02: the email is optional.
            var normalizedEmail = x.Email?.ToUpperInvariant();
            if (normalizedEmail is not null
                && await Exists(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", normalizedEmail))
            { await tx.RollbackAsync(); return new(SignupOutcome.EmailTaken); }

            // The tax code is the customer code; a legacy customer may already use it as a code without a tax code.
            string code;
            if (x.TaxCode is not null)
                code = await Exists(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE Code=@v AND IsDeleted=0", x.TaxCode)
                    ? "DK" + x.TaxCode : x.TaxCode;
            else
            {
                do code = "CN" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture);
                while (await Exists(cn, tx, "SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE Code=@v AND IsDeleted=0", code));
            }
            // Operator 2026-11-13: usernames are ASCII letters, digits, '.' and '_' only, so the email is not the username:
            // it is built from the part before '@' (made unique with a number). The email still signs in (CustomerStore.FindUser).
            // Operator 2026-12-02: the user chooses the sign-in name (suggested from the company name); it must be free, also as
            // another account's email, since either signs in.
            string username;
            if (x.Username is { Length: > 0 } chosen)
            {
                username = chosen;
                if (await Exists(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", chosen.ToUpperInvariant()))
                { await tx.RollbackAsync(); return new(SignupOutcome.UsernameTaken); }
            }
            else
            {
                var baseName = x.Email is null ? "user" : UsernameRules.FromEmail(x.Email);
                username = baseName;
                for (var n = 2; await Exists(cn, tx, "SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE NormalizedUsername=@v", username.ToUpperInvariant()); n++)
                    username = baseName + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            var customerId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            await Run(cn, tx, "INSERT dbo.Customers(Id,Code,Name,TaxCode,Email,Phone,Address,CustomerType,Status,IsActive,CreatedBy) VALUES(@id,@code,@name,@tax,@email,@phone,@address,@type,'ACTIVE',1,@u)",
                ("@id", customerId), ("@code", code), ("@name", x.CompanyName), ("@tax", x.TaxCode), ("@email", x.Email), ("@phone", x.Phone), ("@address", x.Address), ("@type", x.CustomerType), ("@u", userId));
            await Run(cn, tx, "INSERT dbo.Users(Id,Username,NormalizedUsername,DisplayName,Email,NormalizedEmail,Phone,PasswordHash,MustChangePassword,Status,IsActive,CreatedBy) VALUES(@u,@name,@nu,@display,@email,@ne,@phone,@hash,1,'ACTIVE',1,@u)",
                ("@u", userId), ("@name", username), ("@nu", username.ToUpperInvariant()), ("@email", x.Email), ("@ne", normalizedEmail), ("@display", x.ContactName), ("@phone", x.Phone), ("@hash", x.PasswordHash));
            await Run(cn, tx, "INSERT dbo.CustomerPortalMemberships(Id,UserId,CustomerId,PortalRole,IsActive,CreatedBy) VALUES(NEWID(),@u,@c,'OWNER',1,@u)",
                ("@u", userId), ("@c", customerId));
            // No password data and no contact details in the audit row: ids, code and type only.
            await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), userId, AuditAction, "dbo.Customers", customerId.ToString(),
                "{}", AuditSql.Json(("code", code), ("customerType", x.CustomerType), ("userId", userId), ("role", "OWNER"), ("via", "CUSTOMER_PORTAL"), ("termsAccepted", x.TermsVersion)), x.Ip);
            await tx.CommitAsync();
            // Operator 2026-12-03: a company using Hóa đơn tự động is also T.A's customer (T.A's buyer list).
            await TaCustomerSync.TryCustomerChangedAsync(configuration, customerId, userId);
            return new(SignupOutcome.Created, userId, customerId, code, username);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(); return new(SignupOutcome.AuditUnavailable); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            // A concurrent sign-up won the race on a unique index.
            await tx.RollbackAsync();
            return new(ex.Message.Contains("Users", StringComparison.OrdinalIgnoreCase) ? SignupOutcome.EmailTaken : SignupOutcome.TaxCodeTaken);
        }
    }

    public async Task<string?> OwnerUsernameByPhoneAsync(string phone)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT TOP (1) u.Username FROM dbo.Users u
JOIN dbo.CustomerPortalMemberships m ON m.UserId=u.Id AND m.IsActive=1 AND m.PortalRole='OWNER'
JOIN dbo.Customers c ON c.Id=m.CustomerId AND c.IsDeleted=0
WHERE u.IsDeleted=0 AND u.IsActive=1 AND u.Phone IN (@p,@p84) ORDER BY m.CreatedAt
""", cn);
        cmd.Parameters.AddWithValue("@p", phone);
        cmd.Parameters.AddWithValue("@p84", phone.Length == 10 ? "84" + phone[1..] : phone);
        return await cmd.ExecuteScalarAsync() as string;
    }

    public async Task<bool> TaxCodeHasAccountAsync(string taxCode)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
SELECT 1 FROM dbo.Customers c JOIN dbo.CustomerPortalMemberships m ON m.CustomerId=c.Id AND m.IsActive=1 AND m.PortalRole='OWNER'
JOIN dbo.Users u ON u.Id=m.UserId AND u.IsDeleted=0 AND u.IsActive=1 WHERE c.TaxCode=@t AND c.IsDeleted=0
""", cn);
        cmd.Parameters.AddWithValue("@t", taxCode);
        return await cmd.ExecuteScalarAsync() is not null;
    }

    public async Task<bool> UsernameTakenAsync(string username)
    {
        await using var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT 1 FROM dbo.Users WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", cn);
        cmd.Parameters.AddWithValue("@v", username.ToUpperInvariant());
        return await cmd.ExecuteScalarAsync() is not null;
    }

    private static async Task<bool> Exists(SqlConnection cn, SqlTransaction tx, string sql, string value)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@v", value);
        return await cmd.ExecuteScalarAsync() is not null;
    }

    private static async Task Run(SqlConnection cn, SqlTransaction tx, string sql, params (string Name, object? Value)[] values)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
