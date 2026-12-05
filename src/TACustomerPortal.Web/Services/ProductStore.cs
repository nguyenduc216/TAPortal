using System.Data;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Services;

// Product catalogue of a company and the prices agreed with each of its own customers (migration 034). Catalogue prices
// are reference prices INCLUDING VAT; an order line converts them to the price before tax (OrderMath.PriceBeforeTax).
// A customer price replaces the catalogue price on that customer's next orders (operator request 2026-11-09).

/// <summary>ImageAt: last change of the image (null: no image), used as cache-busting version.</summary>
/// <summary>
/// A catalogue product. <see cref="PriceIncludesTax"/> (operator 2026-12-01) says whether <see cref="Price"/> includes VAT; a new
/// product starts from Cài đặt thanh toán, products saved before the choice existed include VAT.
/// </summary>
public sealed record Product(Guid Id, string Name, string? UnitName, decimal Price, string TaxRateCode, bool IsActive, DateTime? ImageAt, int CustomPrices = 0,
    bool PriceIncludesTax = true, string? Description = null, string? SaleToken = null, bool SalePageOn = false, Guid? ServicePackageId = null,
    bool ShowInStore = false, decimal? PromoPrice = null, string? PromoLabel = null, string? GroupName = null, int StoreSort = 0)
{
    /// <summary>
    /// Operator 2026-12-05: price 0 = "Liên hệ báo giá" (a service quoted after a survey): the storefront and the sale page show
    /// the seller's contact instead of a price, and no order can be made from the sale page.
    /// </summary>
    public bool IsQuote => Price <= 0;

    /// <summary>The price including VAT, as the order form and the prices kept per customer use it.</summary>
    public decimal PriceWithTax => WithTax(Price);

    /// <summary>Operator 2026-12-05: a promotion lower than the price (same VAT basis); the sale page and storefront sell at it.</summary>
    public bool HasPromo => PromoPrice is decimal promo && promo < Price;

    /// <summary>What a buyer pays on the sale page and sees on the storefront, including VAT: the promotion when there is one.</summary>
    public decimal SalePriceWithTax => HasPromo ? WithTax(PromoPrice!.Value) : PriceWithTax;

    /// <summary>The promotion as a whole percent off the price (for the "−20%" badge); 0 without a promotion.</summary>
    public int PromoPercent => HasPromo && Price > 0 ? (int)Math.Round((Price - PromoPrice!.Value) * 100m / Price, 0, MidpointRounding.AwayFromZero) : 0;

    private decimal WithTax(decimal amount) => PriceIncludesTax ? amount : Math.Round(amount * (100 + OrderMath.Percent(TaxRateCode)) / 100m, 0, MidpointRounding.AwayFromZero);
}

/// <summary>An extra picture of a product (migration 103); the main picture stays on the product.</summary>
public sealed record ProductPicture(Guid Id, DateTime CreatedAt);

/// <summary>A price agreed with one customer (dbo.CustomerBuyers) for one product.</summary>
public sealed record BuyerPrice(Guid BuyerId, string BuyerCode, string BuyerName, Guid ProductId, decimal Price, DateTime UpdatedAt);

/// <summary>A product reached through its public sale page (operator 2026-12-03): the product and the company selling it.</summary>
public sealed record SaleProduct(Guid CustomerId, string SellerName, string? SellerTaxCode, Product Product);

public interface IProductStore
{
    /// <summary>The product's sale page token (/sp/{token}), created on first use; null when the product is not this company's.</summary>
    Task<string?> SaleTokenAsync(Guid customerId, Guid productId) => Task.FromResult<string?>(null);
    /// <summary>An active product with its sale page on, of an active company, by its sale page token; null otherwise.</summary>
    Task<SaleProduct?> SaleProductAsync(string token) => Task.FromResult<SaleProduct?>(null);
    /// <summary>Operator 2026-12-03: the sign-in name a buyer chose on a package's sale page, kept with the order (migration 100).</summary>
    Task SaveSaleUsernameAsync(Guid orderId, string username) => Task.CompletedTask;

    Task<IReadOnlyList<Product>> ProductsAsync(Guid customerId);
    Task<Product?> ProductAsync(Guid customerId, Guid id);
    /// <summary>Insert (Id empty) or update; returns the id. image: new image; removeImage: drop the current one.</summary>
    Task<Guid> SaveProductAsync(Guid customerId, Product product, LogoImage? image, bool removeImage, Guid actor);
    Task SetActiveAsync(Guid customerId, Guid id, bool active, Guid actor);
    Task<LogoImage?> ImageAsync(Guid customerId, Guid id);
    /// <summary>Prices agreed with one customer, by product id.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> BuyerPricesAsync(Guid customerId, Guid buyerId);
    /// <summary>Customers with their own price for one product.</summary>
    Task<IReadOnlyList<BuyerPrice>> ProductPricesAsync(Guid customerId, Guid productId);
    /// <summary>
    /// Stores the prices agreed with a customer. A price equal to the catalogue price removes the customer's own price
    /// (the customer is back on the catalogue price). Products or buyers of another company are ignored.
    /// </summary>
    Task SaveBuyerPricesAsync(Guid customerId, Guid buyerId, IReadOnlyDictionary<Guid, decimal> prices, Guid actor);
    Task RemoveBuyerPriceAsync(Guid customerId, Guid buyerId, Guid productId);

    /// <summary>Operator 2026-12-05: the extra pictures of a product, in order (the main picture is <see cref="ImageAsync"/>).</summary>
    Task<IReadOnlyList<ProductPicture>> PicturesAsync(Guid customerId, Guid productId) => Task.FromResult<IReadOnlyList<ProductPicture>>([]);
    Task<LogoImage?> PictureAsync(Guid customerId, Guid productId, Guid pictureId) => Task.FromResult<LogoImage?>(null);
    /// <summary>Adds pictures after the existing ones and removes the listed ones; products of another company are ignored.</summary>
    Task SavePicturesAsync(Guid customerId, Guid productId, IReadOnlyList<LogoImage> add, IReadOnlyCollection<Guid> remove, Guid actor) => Task.CompletedTask;
}

public sealed class SqlProductStore(IConfiguration configuration) : IProductStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, Guid customerId, SqlTransaction? tx = null)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.Add("@c", SqlDbType.UniqueIdentifier).Value = customerId;
        return cmd;
    }

    private const string Select = """
SELECT p.Id,p.Name,p.UnitName,p.Price,p.TaxRateCode,p.IsActive,p.ImageUpdatedAt,
 (SELECT COUNT(*) FROM dbo.CustomerBuyerPrices bp WHERE bp.ProductId=p.Id),p.PriceIncludesTax,p.Description,p.SaleToken,p.SalePageOn,p.ServicePackageId,
 p.ShowInStore,p.PromoPrice,p.PromoLabel,p.GroupName,p.StoreSort
FROM dbo.CustomerProducts p WHERE p.CustomerId=@c
""";

    private static Product Read(SqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetDecimal(3), r.GetString(4), r.GetBoolean(5),
        r.IsDBNull(6) ? null : r.GetDateTime(6), r.GetInt32(7), r.GetBoolean(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10), r.GetBoolean(11), r.IsDBNull(12) ? null : r.GetGuid(12),
        r.GetBoolean(13), r.IsDBNull(14) ? null : r.GetDecimal(14), r.IsDBNull(15) ? null : r.GetString(15), r.IsDBNull(16) ? null : r.GetString(16), r.GetInt32(17));

    public async Task<string?> SaleTokenAsync(Guid customerId, Guid productId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerProducts SET SaleToken=@t WHERE CustomerId=@c AND Id=@id AND SaleToken IS NULL;
SELECT SaleToken FROM dbo.CustomerProducts WHERE CustomerId=@c AND Id=@id;
""", customerId);
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = productId;
        // 24 random bytes, base64url: the page cannot be found by guessing (same as the order payment page).
        cmd.Parameters.Add("@t", SqlDbType.VarChar, 40).Value = SqlOrderPageStore.NewToken();
        return await cmd.ExecuteScalarAsync() as string;
    }

    public async Task SaveSaleUsernameAsync(Guid orderId, string username)
    {
        await using var cn = await Open();
        await using var cmd = new SqlCommand("""
IF OBJECT_ID(N'dbo.PackageSaleRequests', N'U') IS NOT NULL
EXEC sp_executesql N'UPDATE dbo.PackageSaleRequests SET Username=@u WHERE OrderId=@o;
IF @@ROWCOUNT = 0 INSERT dbo.PackageSaleRequests(OrderId,Username) VALUES(@o,@u);', N'@o uniqueidentifier, @u varchar(100)', @o=@o, @u=@u
""", cn);
        cmd.Parameters.Add("@o", SqlDbType.UniqueIdentifier).Value = orderId;
        cmd.Parameters.Add("@u", SqlDbType.VarChar, 100).Value = username;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<SaleProduct?> SaleProductAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 40) return null;
        await using var cn = await Open();
        await using var cmd = new SqlCommand("""
SELECT c.Id,c.Name,c.TaxCode FROM dbo.CustomerProducts p JOIN dbo.Customers c ON c.Id=p.CustomerId
WHERE p.SaleToken=@t AND p.IsActive=1 AND p.SalePageOn=1 AND c.IsDeleted=0 AND c.IsActive=1
""", cn);
        cmd.Parameters.Add("@t", SqlDbType.VarChar, 40).Value = token;
        Guid customerId; string name; string? tax;
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            if (!await r.ReadAsync()) return null;
            (customerId, name, tax) = (r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
        }
        await using var p = Command(cn, Select + " AND p.SaleToken=@t", customerId);
        p.Parameters.Add("@t", SqlDbType.VarChar, 40).Value = token;
        await using var pr = await p.ExecuteReaderAsync();
        return await pr.ReadAsync() ? new SaleProduct(customerId, name, tax, Read(pr)) : null;
    }

    public async Task<IReadOnlyList<Product>> ProductsAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, Select + " ORDER BY p.IsActive DESC, p.Name", customerId);
        var list = new List<Product>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(Read(r));
        return list;
    }

    public async Task<Product?> ProductAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, Select + " AND p.Id=@id", customerId);
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? Read(r) : null;
    }

    public async Task<Guid> SaveProductAsync(Guid customerId, Product p, LogoImage? image, bool removeImage, Guid actor)
    {
        await using var cn = await Open();
        // Image columns: replaced by a new image, cleared on removal, otherwise kept.
        var imageSet = image is not null ? ",ImageType=@it,Image=@img,ImageUpdatedAt=SYSUTCDATETIME()" : removeImage ? ",ImageType=NULL,Image=NULL,ImageUpdatedAt=NULL" : "";
        await using var cmd = Command(cn, p.Id == Guid.Empty
            ? $"""
INSERT dbo.CustomerProducts(CustomerId,Name,UnitName,Price,PriceIncludesTax,TaxRateCode,IsActive,ImageType,Image,ImageUpdatedAt,UpdatedBy,Description,SalePageOn,ShowInStore,PromoPrice,PromoLabel,GroupName,StoreSort)
OUTPUT inserted.Id VALUES(@c,@name,@unit,@price,@incl,@tax,@active,@it,@img,{(image is null ? "NULL" : "SYSUTCDATETIME()")},@a,@desc,@sale,@store,@promo,@plabel,@group,@sort)
"""
            : $"""
UPDATE dbo.CustomerProducts SET Name=@name,UnitName=@unit,Price=@price,PriceIncludesTax=@incl,TaxRateCode=@tax,IsActive=@active,Description=@desc,SalePageOn=@sale,ShowInStore=@store,PromoPrice=@promo,PromoLabel=@plabel,GroupName=@group,StoreSort=@sort,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a{imageSet}
OUTPUT inserted.Id WHERE CustomerId=@c AND Id=@id
""", customerId);
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = p.Id;
        cmd.Parameters.Add("@name", SqlDbType.NVarChar, 500).Value = p.Name;
        cmd.Parameters.Add("@unit", SqlDbType.NVarChar, 50).Value = (object?)p.UnitName ?? DBNull.Value;
        cmd.Parameters.Add("@price", SqlDbType.Decimal).Value = p.Price;
        cmd.Parameters["@price"].Precision = 18;
        cmd.Parameters.Add("@incl", SqlDbType.Bit).Value = p.PriceIncludesTax;
        cmd.Parameters.Add("@tax", SqlDbType.VarChar, 3).Value = p.TaxRateCode;
        cmd.Parameters.Add("@active", SqlDbType.Bit).Value = p.IsActive;
        cmd.Parameters.Add("@it", SqlDbType.VarChar, 20).Value = (object?)image?.ContentType ?? DBNull.Value;
        cmd.Parameters.Add("@img", SqlDbType.VarBinary, -1).Value = (object?)image?.Data ?? DBNull.Value;
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        cmd.Parameters.Add("@desc", SqlDbType.NVarChar, 2000).Value = (object?)p.Description ?? DBNull.Value;
        cmd.Parameters.Add("@sale", SqlDbType.Bit).Value = p.SalePageOn;
        cmd.Parameters.Add("@store", SqlDbType.Bit).Value = p.ShowInStore;
        cmd.Parameters.Add("@promo", SqlDbType.Decimal).Value = (object?)p.PromoPrice ?? DBNull.Value;
        cmd.Parameters["@promo"].Precision = 18;
        cmd.Parameters.Add("@plabel", SqlDbType.NVarChar, 100).Value = (object?)p.PromoLabel ?? DBNull.Value;
        cmd.Parameters.Add("@group", SqlDbType.NVarChar, 100).Value = (object?)p.GroupName ?? DBNull.Value;
        cmd.Parameters.Add("@sort", SqlDbType.Int).Value = p.StoreSort;
        return await cmd.ExecuteScalarAsync() is Guid id ? id : Guid.Empty;
    }

    public async Task SetActiveAsync(Guid customerId, Guid id, bool active, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerProducts SET IsActive=@active,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c AND Id=@id", customerId);
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        cmd.Parameters.Add("@active", SqlDbType.Bit).Value = active;
        cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<LogoImage?> ImageAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT ImageType,Image,ImageUpdatedAt FROM dbo.CustomerProducts WHERE CustomerId=@c AND Id=@id AND Image IS NOT NULL", customerId);
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetString(0), (byte[])r[1], r.GetDateTime(2)) : null;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> BuyerPricesAsync(Guid customerId, Guid buyerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT ProductId,Price FROM dbo.CustomerBuyerPrices WHERE CustomerId=@c AND BuyerId=@b", customerId);
        cmd.Parameters.Add("@b", SqlDbType.UniqueIdentifier).Value = buyerId;
        var map = new Dictionary<Guid, decimal>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) map[r.GetGuid(0)] = r.GetDecimal(1);
        return map;
    }

    public async Task<IReadOnlyList<BuyerPrice>> ProductPricesAsync(Guid customerId, Guid productId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
SELECT bp.BuyerId,b.Code,b.Name,bp.ProductId,bp.Price,bp.UpdatedAt
FROM dbo.CustomerBuyerPrices bp JOIN dbo.CustomerBuyers b ON b.Id=bp.BuyerId AND b.CustomerId=bp.CustomerId
WHERE bp.CustomerId=@c AND bp.ProductId=@p ORDER BY b.Name
""", customerId);
        cmd.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
        var list = new List<BuyerPrice>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetGuid(3), r.GetDecimal(4), r.GetDateTime(5)));
        return list;
    }

    public async Task SaveBuyerPricesAsync(Guid customerId, Guid buyerId, IReadOnlyDictionary<Guid, decimal> prices, Guid actor)
    {
        if (prices.Count == 0) return;
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        foreach (var (productId, price) in prices)
        {
            await using var cmd = Command(cn, """
IF EXISTS(SELECT 1 FROM dbo.CustomerProducts WHERE Id=@p AND CustomerId=@c AND Price=@price)
 DELETE dbo.CustomerBuyerPrices WHERE CustomerId=@c AND BuyerId=@b AND ProductId=@p;
ELSE IF EXISTS(SELECT 1 FROM dbo.CustomerProducts WHERE Id=@p AND CustomerId=@c)
   AND EXISTS(SELECT 1 FROM dbo.CustomerBuyers WHERE Id=@b AND CustomerId=@c AND IsDeleted=0)
BEGIN
 UPDATE dbo.CustomerBuyerPrices SET Price=@price,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@a WHERE CustomerId=@c AND BuyerId=@b AND ProductId=@p;
 IF @@ROWCOUNT=0 INSERT dbo.CustomerBuyerPrices(CustomerId,BuyerId,ProductId,Price,UpdatedBy) VALUES(@c,@b,@p,@price,@a);
END
""", customerId, tx);
            cmd.Parameters.Add("@b", SqlDbType.UniqueIdentifier).Value = buyerId;
            cmd.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
            cmd.Parameters.Add("@price", SqlDbType.Decimal).Value = price;
            cmd.Parameters["@price"].Precision = 18;
            cmd.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    public async Task RemoveBuyerPriceAsync(Guid customerId, Guid buyerId, Guid productId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "DELETE dbo.CustomerBuyerPrices WHERE CustomerId=@c AND BuyerId=@b AND ProductId=@p", customerId);
        cmd.Parameters.Add("@b", SqlDbType.UniqueIdentifier).Value = buyerId;
        cmd.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<ProductPicture>> PicturesAsync(Guid customerId, Guid productId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT Id,CreatedAt FROM dbo.CustomerProductImages WHERE CustomerId=@c AND ProductId=@p ORDER BY SortOrder,CreatedAt", customerId);
        cmd.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
        var list = new List<ProductPicture>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new(r.GetGuid(0), r.GetDateTime(1)));
        return list;
    }

    public async Task<LogoImage?> PictureAsync(Guid customerId, Guid productId, Guid pictureId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT ImageType,Image,CreatedAt FROM dbo.CustomerProductImages WHERE CustomerId=@c AND ProductId=@p AND Id=@i", customerId);
        cmd.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
        cmd.Parameters.Add("@i", SqlDbType.UniqueIdentifier).Value = pictureId;
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetString(0), (byte[])r[1], r.GetDateTime(2)) : null;
    }

    public async Task SavePicturesAsync(Guid customerId, Guid productId, IReadOnlyList<LogoImage> add, IReadOnlyCollection<Guid> remove, Guid actor)
    {
        if (add.Count == 0 && remove.Count == 0) return;
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        foreach (var id in remove)
        {
            await using var del = Command(cn, "DELETE dbo.CustomerProductImages WHERE CustomerId=@c AND ProductId=@p AND Id=@i", customerId, tx);
            del.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
            del.Parameters.Add("@i", SqlDbType.UniqueIdentifier).Value = id;
            await del.ExecuteNonQueryAsync();
        }
        foreach (var image in add)
        {
            // Only this company's product; each new picture goes after the last one.
            await using var ins = Command(cn, """
INSERT dbo.CustomerProductImages(CustomerId,ProductId,SortOrder,ImageType,Image,CreatedBy)
SELECT @c,p.Id,ISNULL((SELECT MAX(SortOrder) FROM dbo.CustomerProductImages WHERE ProductId=p.Id),0)+1,@it,@img,@a
FROM dbo.CustomerProducts p WHERE p.CustomerId=@c AND p.Id=@p
""", customerId, tx);
            ins.Parameters.Add("@p", SqlDbType.UniqueIdentifier).Value = productId;
            ins.Parameters.Add("@it", SqlDbType.VarChar, 20).Value = image.ContentType;
            ins.Parameters.Add("@img", SqlDbType.VarBinary, -1).Value = image.Data;
            ins.Parameters.Add("@a", SqlDbType.UniqueIdentifier).Value = actor;
            await ins.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }
}
