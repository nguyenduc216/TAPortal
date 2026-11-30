using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Services;

// Standee per receiving account (operator 2026-11-30): a printable card to put on a counter or a table so buyers scan and
// pay by themselves. A dynamic QR cannot be printed (MB removed them about an hour after creation), so the standee carries a
// static VietQR to the account's receiving number (the VA, which never expires and whose payments are notified); a payment
// without an order number lands in the transactions for staff to assign. Stored in dbo.CustomerBankStandees (migration 077).

/// <summary>What a standee shows besides the account: texts (null = from the company profile), colours and the banner.</summary>
public sealed record BankStandee(Guid BankAccountId, string? DisplayName, string? Address, string? Hotline, string? Tagline,
    string AccentColor, string BackgroundColor, DateTime? BannerUpdatedAt)
{
    public const string DefaultAccent = "#1d4ed8", DefaultBackground = "#ffffff";

    public static BankStandee Default(Guid bankAccountId) => new(bankAccountId, null, null, null, null, DefaultAccent, DefaultBackground, null);

    /// <summary>Preset colour pairs (accent, background) offered next to the free colour pickers.</summary>
    public static readonly IReadOnlyList<(string Name, string Accent, string Background)> Presets =
    [
        ("Xanh dương", "#1d4ed8", "#ffffff"), ("Xanh lá", "#15803d", "#f0fdf4"), ("Đỏ", "#b91c1c", "#fff7ed"),
        ("Cam", "#c2410c", "#fffbeb"), ("Tím", "#6d28d9", "#faf5ff"), ("Đen", "#0f172a", "#f8fafc"),
    ];

    private static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant);

    /// <summary>A colour as #rrggbb (lower case), or <paramref name="fallback"/> when the value is not one.</summary>
    public static string Color(string? value, string fallback) => value is not null && Hex.IsMatch(value.Trim()) ? value.Trim().ToLowerInvariant() : fallback;

    /// <summary>Black or white, whichever reads better on <paramref name="hex"/> (text on the accent colour).</summary>
    public static string TextOn(string hex)
    {
        var c = Color(hex, DefaultAccent);
        double L(int i) { var v = int.Parse(c.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        var lum = 0.2126 * L(0) + 0.7152 * L(1) + 0.0722 * L(2);
        return lum > 0.4 ? "#0f172a" : "#ffffff";
    }
}

/// <summary>Banner upload: PNG, JPEG or WEBP by content, at most 2 MB. Recommended 1200 × 400 px (3:1).</summary>
public static class StandeeBanner
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int Width = 1200, Height = 400;

    public static async Task<(LogoImage? Image, string? Error)> ReadAsync(IFormFile? file, DateTime now, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0) return (null, null);
        if (file.Length > MaxBytes) return (null, "Ảnh bìa tối đa 2 MB.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var data = buffer.ToArray();
        return LogoUpload.Sniff(data) is { } type ? (new LogoImage(type, data, now), null) : (null, "Ảnh bìa phải là ảnh PNG, JPG hoặc WEBP.");
    }
}

/// <summary>
/// Static VietQR (NAPAS 247, EMVCo): bank BIN + account, transfer to account (QRIBFTTA), no amount and no content, so the
/// payer types both. Built here, without the payment partner: it never expires.
/// </summary>
public static class VietQr
{
    public static string Static(string bankBin, string account, string? purpose = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bankBin);
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        var beneficiary = Field("00", bankBin.Trim()) + Field("01", account.Trim());
        var merchant = Field("00", "A000000727") + Field("01", beneficiary) + Field("02", "QRIBFTTA");
        var b = new StringBuilder()
            .Append(Field("00", "01")).Append(Field("01", "11"))
            .Append(Field("38", merchant))
            .Append(Field("53", "704")).Append(Field("58", "VN"));
        if (!string.IsNullOrWhiteSpace(purpose)) b.Append(Field("62", Field("08", purpose.Trim())));
        b.Append("6304");
        return b + Crc(b.ToString());
    }

    private static string Field(string id, string value) => id + value.Length.ToString("00", CultureInfo.InvariantCulture) + value;

    /// <summary>CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF) over the text up to and including "6304", as 4 upper-case hex digits.</summary>
    public static string Crc(string text)
    {
        ushort crc = 0xFFFF;
        foreach (var by in Encoding.UTF8.GetBytes(text))
        {
            crc ^= (ushort)(by << 8);
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }
}

public interface IStandeeStore
{
    /// <summary>The saved standee of one receiving account; null when none was saved (defaults apply).</summary>
    Task<BankStandee?> GetAsync(Guid customerId, Guid bankAccountId);
    /// <summary>Saves texts and colours; the banner is left as it is.</summary>
    Task SaveAsync(Guid customerId, BankStandee standee, Guid actor);
    Task<LogoImage?> BannerAsync(Guid customerId, Guid bankAccountId);
    Task SaveBannerAsync(Guid customerId, Guid bankAccountId, LogoImage banner, Guid actor);
    Task RemoveBannerAsync(Guid customerId, Guid bankAccountId, Guid actor);
}

public sealed class SqlStandeeStore(IConfiguration configuration) : IStandeeStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    // The account must belong to the company: a row is only written for one of its own accounts.
    private const string Upsert = """
IF NOT EXISTS (SELECT 1 FROM dbo.CustomerBankStandees WHERE CustomerId=@c AND BankAccountId=@b)
 INSERT dbo.CustomerBankStandees(CustomerId,BankAccountId,UpdatedBy)
 SELECT @c,@b,@a WHERE EXISTS (SELECT 1 FROM dbo.CustomerBankAccounts WHERE Id=@b AND CustomerId=@c);
""";

    private static SqlCommand Command(SqlConnection cn, string sql, Guid customerId, Guid bankAccountId)
    {
        var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        cmd.Parameters.Add("@b", SqlDbType.UniqueIdentifier).Value = bankAccountId;
        return cmd;
    }

    private static object Db(string? value) => string.IsNullOrWhiteSpace(value) ? DBNull.Value : value.Trim();

    public async Task<BankStandee?> GetAsync(Guid customerId, Guid bankAccountId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
SELECT DisplayName,Address,Hotline,Tagline,AccentColor,BackgroundColor,CASE WHEN BannerData IS NULL THEN NULL ELSE BannerUpdatedAt END
FROM dbo.CustomerBankStandees WHERE CustomerId=@c AND BankAccountId=@b
""", customerId, bankAccountId);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new(bankAccountId, S(0), S(1), S(2), S(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetDateTime(6));
    }

    public async Task SaveAsync(Guid customerId, BankStandee standee, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, Upsert + """
UPDATE dbo.CustomerBankStandees SET DisplayName=@name,Address=@addr,Hotline=@phone,Tagline=@tag,AccentColor=@accent,BackgroundColor=@bg,
 UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c AND BankAccountId=@b;
""", customerId, standee.BankAccountId);
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        cmd.Parameters.Add("@name", SqlDbType.NVarChar, 200).Value = Db(standee.DisplayName);
        cmd.Parameters.Add("@addr", SqlDbType.NVarChar, 300).Value = Db(standee.Address);
        cmd.Parameters.Add("@phone", SqlDbType.NVarChar, 60).Value = Db(standee.Hotline);
        cmd.Parameters.Add("@tag", SqlDbType.NVarChar, 200).Value = Db(standee.Tagline);
        cmd.Parameters.Add("@accent", SqlDbType.Char, 7).Value = BankStandee.Color(standee.AccentColor, BankStandee.DefaultAccent);
        cmd.Parameters.Add("@bg", SqlDbType.Char, 7).Value = BankStandee.Color(standee.BackgroundColor, BankStandee.DefaultBackground);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<LogoImage?> BannerAsync(Guid customerId, Guid bankAccountId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT BannerContentType,BannerData,BannerUpdatedAt FROM dbo.CustomerBankStandees WHERE CustomerId=@c AND BankAccountId=@b AND BannerData IS NOT NULL",
            customerId, bankAccountId);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetString(0), (byte[])r[1], r.GetDateTime(2)) : null;
    }

    public async Task SaveBannerAsync(Guid customerId, Guid bankAccountId, LogoImage banner, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, Upsert + """
UPDATE dbo.CustomerBankStandees SET BannerContentType=@t,BannerData=@d,BannerUpdatedAt=SYSUTCDATETIME(),UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
WHERE CustomerId=@c AND BankAccountId=@b;
""", customerId, bankAccountId);
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        cmd.Parameters.Add("@t", SqlDbType.VarChar, 20).Value = banner.ContentType;
        cmd.Parameters.Add("@d", SqlDbType.VarBinary, -1).Value = banner.Data;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task RemoveBannerAsync(Guid customerId, Guid bankAccountId, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerBankStandees SET BannerContentType=NULL,BannerData=NULL,BannerUpdatedAt=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a
WHERE CustomerId=@c AND BankAccountId=@b;
""", customerId, bankAccountId);
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        await cmd.ExecuteNonQueryAsync();
    }
}
