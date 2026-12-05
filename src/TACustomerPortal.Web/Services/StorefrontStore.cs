using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Services;

// Storefront of a company (operator 2026-12-05): one public page (/gian-hang/{slug}) laid out like a Facebook page - banner,
// logo, name, hotline and the other public details - then the products ticked "Hiện trên gian hàng", each opening its own
// sale page (/sp/{token}). Stored in dbo.CustomerStorefronts (migration 103); empty texts fall back to the company profile.

/// <summary>The storefront's own settings; null texts are taken from the company profile.</summary>
public sealed record Storefront(Guid CustomerId, string Slug, bool IsOn, string? DisplayName, string? Tagline, string? Intro, string? Address, string? Hotline,
    string? Email, string? Website, string? Facebook, string AccentColor, DateTime? BannerAt)
{
    public static Storefront Default(Guid customerId, string slug) =>
        new(customerId, slug, false, null, null, null, null, null, null, null, null, BankStandee.DefaultAccent, null);
}

/// <summary>The company profile a storefront falls back to.</summary>
public sealed record StoreSeller(Guid CustomerId, string Name, string? TaxCode, string? Phone, string? Email, string? Address, DateTime? LogoAt);

/// <summary>A storefront as the public sees it: its settings, the seller and the products listed on it.</summary>
public sealed record PublicStore(Storefront Store, StoreSeller Seller, IReadOnlyList<Product> Products)
{
    public string Name => Store.DisplayName ?? Seller.Name;
    public string? Hotline => Store.Hotline ?? Seller.Phone;
    public string? Address => Store.Address ?? Seller.Address;
    public string? Email => Store.Email ?? Seller.Email;
}

public interface IStorefrontStore
{
    /// <summary>The company's storefront; one with a free address made from <paramref name="companyName"/> when there is none yet (not saved).</summary>
    Task<Storefront> GetAsync(Guid customerId, string companyName);
    /// <summary>Saves the settings; false when the address is already another company's.</summary>
    Task<bool> SaveAsync(Storefront store, Guid actor);
    Task SaveBannerAsync(Guid customerId, LogoImage banner, Guid actor);
    Task RemoveBannerAsync(Guid customerId, Guid actor);
    Task<LogoImage?> BannerAsync(Guid customerId);
    /// <summary>An open storefront of an active company, by its address, with its listed products; null otherwise.</summary>
    Task<PublicStore?> PublicAsync(string slug);
    /// <summary>The address of the company's storefront while it is open; null otherwise (the sale page's "back to the store").</summary>
    Task<string?> OpenSlugAsync(Guid customerId);
    /// <summary>
    /// Operator 2026-12-05: the company's public contact (storefront hotline / email, else the profile's), shown on the sale page
    /// of a "Liên hệ báo giá" product.
    /// </summary>
    Task<StoreContact?> ContactAsync(Guid customerId) => Task.FromResult<StoreContact?>(null);
}

/// <summary>A company's public contact; Dial: the hotline as digits for tel: and Zalo links.</summary>
public sealed record StoreContact(string? Hotline, string? Email)
{
    public string? Dial => Hotline is { } h && new string(h.Where(c => char.IsDigit(c) || c == '+').ToArray()) is { Length: >= 8 } d ? d : null;
    /// <summary>zalo.me/{phone}: a Vietnamese number (0xxxxxxxxx or +84...) opens a Zalo chat with it.</summary>
    public string? Zalo => Dial is { } d ? "https://zalo.me/" + (d.StartsWith("+84", StringComparison.Ordinal) ? "0" + d[3..] : d) : null;
}

/// <summary>Storefront address: lower-case letters, digits and hyphens, 3-60 characters, made from the company name by default.</summary>
public static partial class StoreSlug
{
    public const int MaxLength = 60;
    public const string Error = "Đường dẫn gồm chữ thường không dấu, số và dấu gạch ngang (-), từ 3 đến 60 ký tự.";

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,58})[a-z0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static bool IsValid(string? slug) => slug is not null && Pattern().IsMatch(slug) && !slug.Contains("--", StringComparison.Ordinal);

    /// <summary>"Công ty TNHH Cà Phê Đất Việt" → "ca-phe-dat-viet" (legal-form words dropped); "cua-hang" when nothing is left.</summary>
    public static string From(string? name)
    {
        var text = (name ?? "").Trim().ToLowerInvariant().Replace('đ', 'd');
        var plain = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) plain.Append(ch);
        var words = Regex.Split(plain.ToString(), "[^a-z0-9]+").Where(w => w.Length > 0).ToList();
        string[][] forms = [["cong", "ty", "co", "phan"], ["cong", "ty", "tnhh"], ["cong", "ty", "cp"], ["cong", "ty"], ["ho", "kinh", "doanh"], ["doanh", "nghiep", "tu", "nhan"], ["mot", "thanh", "vien"], ["hai", "thanh", "vien", "tro", "len"]];
        foreach (var form in forms)
            for (var i = 0; i + form.Length <= words.Count; i++)
                if (words.Skip(i).Take(form.Length).SequenceEqual(form)) { words.RemoveRange(i, form.Length); i--; }
        var slug = string.Join('-', words);
        if (slug.Length > MaxLength) slug = slug[..MaxLength].TrimEnd('-');
        return slug.Length >= 3 ? slug : "cua-hang";
    }
}

public sealed class SqlStorefrontStore(IConfiguration configuration, IProductStore products) : IStorefrontStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    private const string Columns = "CustomerId,Slug,IsOn,DisplayName,Tagline,Intro,Address,Hotline,Email,Website,Facebook,AccentColor,BannerUpdatedAt";

    private static Storefront Read(SqlDataReader r)
    {
        string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new(r.GetGuid(0), r.GetString(1), r.GetBoolean(2), S(3), S(4), S(5), S(6), S(7), S(8), S(9), S(10), r.GetString(11), r.IsDBNull(12) ? null : r.GetDateTime(12));
    }

    public async Task<Storefront> GetAsync(Guid customerId, string companyName)
    {
        await using var cn = await Open();
        await using (var cmd = new SqlCommand($"SELECT {Columns} FROM dbo.CustomerStorefronts WHERE CustomerId=@c", cn))
        {
            cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) return Read(r);
        }
        // A first address: the company name, then -2, -3... while taken.
        var baseSlug = StoreSlug.From(companyName);
        for (var n = 1; n < 100; n++)
        {
            var slug = n == 1 ? baseSlug : $"{baseSlug[..Math.Min(baseSlug.Length, StoreSlug.MaxLength - 4)]}-{n}";
            await using var check = new SqlCommand("SELECT COUNT(*) FROM dbo.CustomerStorefronts WHERE Slug=@s", cn);
            check.Parameters.Add("@s", SqlDbType.VarChar, 60).Value = slug;
            if ((int)(await check.ExecuteScalarAsync())! == 0) return Storefront.Default(customerId, slug);
        }
        return Storefront.Default(customerId, $"{baseSlug[..Math.Min(baseSlug.Length, 40)]}-{customerId.ToString("N")[..8]}");
    }

    public async Task<bool> SaveAsync(Storefront s, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("""
IF EXISTS(SELECT 1 FROM dbo.CustomerStorefronts WHERE Slug=@s AND CustomerId<>@c) BEGIN SELECT 0; RETURN; END
UPDATE dbo.CustomerStorefronts SET Slug=@s,IsOn=@on,DisplayName=@dn,Tagline=@tl,Intro=@intro,Address=@addr,Hotline=@hot,Email=@mail,Website=@web,Facebook=@fb,
 AccentColor=@accent,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c;
IF @@ROWCOUNT=0 INSERT dbo.CustomerStorefronts(CustomerId,Slug,IsOn,DisplayName,Tagline,Intro,Address,Hotline,Email,Website,Facebook,AccentColor,UpdatedBy)
 VALUES(@c,@s,@on,@dn,@tl,@intro,@addr,@hot,@mail,@web,@fb,@accent,@a);
SELECT 1;
""", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = s.CustomerId;
        cmd.Parameters.Add("@s", SqlDbType.VarChar, 60).Value = s.Slug;
        cmd.Parameters.Add("@on", SqlDbType.Bit).Value = s.IsOn;
        void Text(string name, int size, string? value) => cmd.Parameters.Add(name, SqlDbType.NVarChar, size).Value = (object?)value ?? DBNull.Value;
        Text("@dn", 200, s.DisplayName); Text("@tl", 200, s.Tagline); Text("@intro", 2000, s.Intro); Text("@addr", 300, s.Address);
        Text("@hot", 60, s.Hotline); Text("@mail", 100, s.Email); Text("@web", 300, s.Website); Text("@fb", 300, s.Facebook);
        cmd.Parameters.Add("@accent", SqlDbType.VarChar, 7).Value = s.AccentColor;
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        try { return (int)(await cmd.ExecuteScalarAsync())! == 1; }
        catch (SqlException ex) when (ex.Number is 2627 or 2601) { return false; }   // the address was taken meanwhile
    }

    public async Task SaveBannerAsync(Guid customerId, LogoImage banner, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("UPDATE dbo.CustomerStorefronts SET BannerType=@t,Banner=@b,BannerUpdatedAt=SYSUTCDATETIME(),UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        cmd.Parameters.Add("@t", SqlDbType.VarChar, 20).Value = banner.ContentType;
        cmd.Parameters.Add("@b", SqlDbType.VarBinary, -1).Value = banner.Data;
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task RemoveBannerAsync(Guid customerId, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("UPDATE dbo.CustomerStorefronts SET BannerType=NULL,Banner=NULL,BannerUpdatedAt=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<LogoImage?> BannerAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("SELECT BannerType,Banner,BannerUpdatedAt FROM dbo.CustomerStorefronts WHERE CustomerId=@c AND Banner IS NOT NULL", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetString(0), (byte[])r[1], r.GetDateTime(2)) : null;
    }

    public async Task<PublicStore?> PublicAsync(string slug)
    {
        if (!StoreSlug.IsValid(slug)) return null;
        Storefront store; StoreSeller seller;
        await using (var cn = await Open())
        {
            await using var cmd = new SqlCommand($"""
SELECT {string.Join(',', Columns.Split(',').Select(c => "s." + c))},c.Name,c.TaxCode,c.Phone,c.Email,c.Address
FROM dbo.CustomerStorefronts s JOIN dbo.Customers c ON c.Id=s.CustomerId
WHERE s.Slug=@s AND s.IsOn=1 AND c.IsDeleted=0 AND c.IsActive=1
""", cn);
            cmd.Parameters.Add("@s", SqlDbType.VarChar, 60).Value = slug;
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            store = Read(r);
            string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            seller = new(store.CustomerId, r.GetString(13), S(14), S(15), S(16), S(17), null);   // LogoAt: from ILogoStore
        }
        // Listed products: active, ticked for the store, with their own sale page (ticking the store turns it on).
        // Operator 2026-12-05: in the seller's order (Thứ tự trên gian hàng), then by name.
        var list = (await products.ProductsAsync(store.CustomerId)).Where(p => p.IsActive && p.ShowInStore && p.SalePageOn && p.SaleToken is not null)
            .OrderBy(p => p.StoreSort).ThenBy(p => p.Name, StringComparer.CurrentCulture).ToList();
        return new(store, seller, list);
    }

    public async Task<StoreContact?> ContactAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("SELECT COALESCE(s.Hotline,c.Phone),COALESCE(s.Email,c.Email) FROM dbo.Customers c LEFT JOIN dbo.CustomerStorefronts s ON s.CustomerId=c.Id WHERE c.Id=@c", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)) : null;
    }

    public async Task<string?> OpenSlugAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("SELECT Slug FROM dbo.CustomerStorefronts WHERE CustomerId=@c AND IsOn=1", cn);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        return await cmd.ExecuteScalarAsync() as string;
    }
}
