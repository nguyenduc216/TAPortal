using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Shared;

namespace TAPortal.Webhooks;

// Operator 2026-12-03: T.A sells its service packages through its Zalo OA (step 2 → product sale page → order + QR). Once such
// an order is paid, the buyer's Hóa đơn tự động account is found (tax code, else phone) or created, the package is activated
// on it, and the buyer gets the sign-in details (a temporary password for a new account) and the invoice link on Zalo, with
// buttons. Each paid order is claimed once (dbo.PackageSaleActivations, migration 097) and never handled twice.

/// <summary>A line of a paid order that sells a service package.</summary>
public sealed record PackageSaleLine(Guid PackageId, decimal Quantity, decimal Amount);

/// <summary>A paid order of T.A with package lines, and its buyer as T.A's customer record holds it.</summary>
public sealed record PackageSaleOrder(Guid OrderId, Guid SellerCustomerId, string OrderNo, string? Token, string? BuyerName, string? BuyerLegalName,
    string? BuyerTaxCode, string? BuyerPhone, string? BuyerZalo, string? BuyerEmail, string? BuyerAddress, string? BuyerType, IReadOnlyList<PackageSaleLine> Lines,
    string? Username = null, bool BuyerNoInvoice = false);

/// <summary>A Hóa đơn tự động account: the company and its owner user.</summary>
public sealed record PackageSaleAccount(Guid CustomerId, Guid UserId, string Username, string CompanyName);

/// <summary>What a new account is made from (the buyer details of the order).</summary>
/// <summary>Username: the sign-in name the buyer chose on the sale page (used when still free; else the phone).</summary>
public sealed record PackageSaleSignup(string? TaxCode, string CompanyName, string CustomerType, string? Address, string ContactName, string? Email, string? Phone, string PasswordHash,
    string? Username = null, Guid? OrderId = null);

public interface IPackageSaleStore
{
    /// <summary>Paid orders of these sellers since <paramref name="sinceUtc"/> with package lines and no activation row yet.</summary>
    Task<IReadOnlyList<PackageSaleOrder>> PaidOrdersAsync(IReadOnlySet<string> sellerTaxCodes, DateTime sinceUtc, CancellationToken ct = default);
    /// <summary>Takes the order (one row per order); false when another run already has it.</summary>
    Task<bool> ClaimAsync(Guid orderId, Guid sellerCustomerId, CancellationToken ct = default);
    /// <summary>The account with this tax code; without a tax code, the account whose owner has this phone.</summary>
    Task<PackageSaleAccount?> FindAccountAsync(string? taxCode, string? phone, CancellationToken ct = default);
    /// <summary>A new account (company, owner user with a temporary password to change, OWNER membership); null + why when not made.</summary>
    Task<(PackageSaleAccount? Account, string? Error)> CreateAccountAsync(PackageSaleSignup signup, CancellationToken ct = default);
    Task FinishAsync(Guid orderId, string status, PackageSaleAccount? account, bool created, string? purchases, string? note, CancellationToken ct = default);
    Task LogAsync(OrderEvent e, CancellationToken ct = default);
}

/// <summary>How the buyer is told: the OA chat with buttons, and the temporary password by ZNS when the chat is closed.</summary>
public interface IPackageSaleMessenger
{
    Task<IReadOnlySet<string>> SellerTaxCodesAsync(CancellationToken ct = default);
    Task<string?> SendAsync(string phone, string text, IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct = default);
    Task<string?> SendPasswordAsync(string phone, string name, string password, CancellationToken ct = default);
    string LoginUrl { get; }
    string PayUrl(string token);
}

public static class PackageSaleText
{
    public const string Kind = OrderEventKinds.PackageActivated;
    public const string Actor = "Tự động kích hoạt gói khi khách thanh toán";

    public static string Message(PackageSaleOrder o, PackageSaleAccount a, IReadOnlyList<string> packages, string? password, bool hasInvoiceLink)
    {
        var what = packages.Count == 0 ? "gói dịch vụ" : string.Join(", ", packages.Distinct());
        var text = $"Cảm ơn bạn đã thanh toán đơn hàng {o.OrderNo}!\nĐã kích hoạt {what} cho tài khoản Hóa đơn tự động của {a.CompanyName}.\n\n";
        text += password is not null
            ? $"THÔNG TIN ĐĂNG NHẬP\nTên đăng nhập: {a.Username}\nMật khẩu tạm: {password}\nLần đăng nhập đầu tiên hệ thống sẽ yêu cầu đổi mật khẩu.\n"
            : $"Gói đã được cộng vào tài khoản hiện có của bạn: {a.Username}\n";
        if (hasInvoiceLink) text += "\nHóa đơn điện tử của đơn hàng: bấm \"Xem hóa đơn\" (nếu hóa đơn đang được xuất, vài phút nữa sẽ có).";
        return text;
    }

    /// <summary>The same message for the order history, without the password.</summary>
    public static string Masked(string text, string? password) => password is null ? text : text.Replace(password, "••••••••", StringComparison.Ordinal);

    /// <summary>Local mobile number (0xxxxxxxxx) or null.</summary>
    public static string? Phone(string? raw)
    {
        var digits = new string((raw ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length == 11) digits = "0" + digits[2..];
        return digits.Length == 10 && digits[0] == '0' ? digits : null;
    }

    public static string CustomerType(string? buyerType, string? taxCode) => buyerType switch
    {
        "BUSINESS" or "ORGANIZATION" => "BUSINESS",
        "HOUSEHOLD" => "HOUSEHOLD",
        "INDIVIDUAL" => "INDIVIDUAL",
        _ => taxCode is null ? "INDIVIDUAL" : taxCode.Length == 12 ? "HOUSEHOLD" : "BUSINESS",
    };
}

public sealed class PackageSaleActivator(IPackageSaleStore store, IServicePackageStore packages, IPackageSaleMessenger messenger, TimeProvider clock,
    ILogger<PackageSaleActivator> logger)
{
    /// <summary>Orders paid in this window are handled (older ones are left to T.A staff).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);
    public const int MaxUnits = 20;

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var sellers = await messenger.SellerTaxCodesAsync(ct);
        if (sellers.Count == 0) return 0;
        var done = 0;
        foreach (var order in await store.PaidOrdersAsync(sellers, clock.GetUtcNow().UtcDateTime - Window, ct))
        {
            if (!await store.ClaimAsync(order.OrderId, order.SellerCustomerId, ct)) continue;
            try
            {
                if (await ActivateAsync(order, ct)) done++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "PACKAGE_SALE_FAILED order={Order}", order.OrderNo);
                await store.FinishAsync(order.OrderId, "FAILED", null, false, null, "Lỗi: " + ex.GetType().Name, ct);
            }
        }
        return done;
    }

    private async Task<bool> ActivateAsync(PackageSaleOrder order, CancellationToken ct)
    {
        var phone = PackageSaleText.Phone(order.BuyerZalo) ?? PackageSaleText.Phone(order.BuyerPhone);
        var tax = string.IsNullOrWhiteSpace(order.BuyerTaxCode) ? null : order.BuyerTaxCode.Trim();
        var account = await store.FindAccountAsync(tax, phone, ct);
        string? password = null;
        if (account is null)
        {
            if (phone is null && tax is null) return await FailAsync(order, null, false, "Đơn không có số điện thoại hoặc mã số thuế người mua.", ct);
            password = PasswordPolicy.GenerateTemporary();
            var name = (tax is not null ? order.BuyerLegalName : null) ?? order.BuyerName ?? ("Khách " + phone);
            var (created, error) = await store.CreateAccountAsync(new PackageSaleSignup(tax, name, PackageSaleText.CustomerType(order.BuyerType, tax), order.BuyerAddress,
                order.BuyerName ?? name, order.BuyerEmail, phone, new PasswordService().Hash(password),
                order.Username is { } u && UsernameRules.IsValid(u) ? u : null, order.OrderId), ct);
            if (created is null) return await FailAsync(order, null, false, "Không tạo được tài khoản: " + error, ct);
            account = created;
        }

        var purchases = new List<string>();
        var names = new List<string>();
        var wanted = 0;
        foreach (var line in order.Lines)
        {
            var units = (int)Math.Clamp(Math.Round(line.Quantity, MidpointRounding.AwayFromZero), 1, MaxUnits);
            var unitAmount = Math.Round(line.Amount / units, 0, MidpointRounding.AwayFromZero);
            for (var n = 0; n < units; n++)
            {
                wanted++;
                var (outcome, purchase) = await packages.RequestAsync(account.CustomerId, line.PackageId, "CUSTOMER", account.UserId);
                if (outcome != ServicePurchaseOutcome.Done || purchase is null) { logger.LogWarning("PACKAGE_SALE_REQUEST order={Order}: {Outcome}", order.OrderNo, outcome); continue; }
                var paid = await packages.ConfirmPaidAsync(purchase.Id, unitAmount, "BANK_TRANSFER", order.OrderNo, account.UserId);
                if (paid != ServicePurchaseOutcome.Done) { logger.LogWarning("PACKAGE_SALE_CONFIRM order={Order}: {Outcome}", order.OrderNo, paid); continue; }
                purchases.Add(purchase.PurchaseNo);
                names.Add(purchase.PackageName);
            }
        }

        // Operator 2026-12-04: a buyer who chose no invoice (only a draft is made) gets no "Xem hóa đơn".
        var invoiceLink = order.Token is not null && !order.BuyerNoInvoice;
        var text = PackageSaleText.Message(order, account, names, password, invoiceLink);
        List<ZaloOaButton> buttons = [new("Đăng nhập Hóa đơn tự động", messenger.LoginUrl)];
        if (invoiceLink && order.Token is string token) buttons.Add(new("Xem hóa đơn", messenger.PayUrl(token) + "#invoice"));
        string? sendError = phone is null ? "Không có số điện thoại Zalo" : await messenger.SendAsync(phone, text, buttons, ct);
        var note = purchases.Count == wanted ? null : $"Chỉ kích hoạt được {purchases.Count}/{wanted} gói.";
        if (sendError is not null && password is not null && phone is not null)
        {
            // The chat is closed: the temporary password still reaches the buyer (ZNS), else T.A staff must reset it.
            var zns = await messenger.SendPasswordAsync(phone, account.CompanyName, password, ct);
            note = (note is null ? "" : note + " ") + (zns is null ? "Zalo OA không gửi được, đã gửi mật khẩu tạm qua ZNS." : $"Chưa gửi được mật khẩu tạm ({sendError}; ZNS: {zns}).");
        }
        else if (sendError is not null) note = (note is null ? "" : note + " ") + "Chưa gửi được tin Zalo: " + sendError;

        var status = purchases.Count == wanted && wanted > 0 ? "DONE" : "FAILED";
        await store.FinishAsync(order.OrderId, status, account, password is not null, string.Join(",", purchases), note, ct);
        await store.LogAsync(new OrderEvent(order.SellerCustomerId, order.OrderId, PackageSaleText.Kind, Actor: PackageSaleText.Actor, Channel: "Zalo OA",
            Recipient: phone, Content: ZaloOaChatText.WithLinks(PackageSaleText.Masked(text, password), buttons) + (purchases.Count > 0 ? "\n[Mã mua gói: " + string.Join(", ", purchases) + "]" : ""),
            Ok: status == "DONE" && sendError is null, Error: note), ct);
        logger.LogInformation("PACKAGE_SALE {Status} order={Order} customer={Customer} created={Created} purchases={Count}", status, order.OrderNo, account.CustomerId, password is not null, purchases.Count);
        return status == "DONE";
    }

    private async Task<bool> FailAsync(PackageSaleOrder order, PackageSaleAccount? account, bool created, string note, CancellationToken ct)
    {
        logger.LogWarning("PACKAGE_SALE_FAILED order={Order}: {Note}", order.OrderNo, note);
        await store.FinishAsync(order.OrderId, "FAILED", account, created, null, note, ct);
        await store.LogAsync(new OrderEvent(order.SellerCustomerId, order.OrderId, PackageSaleText.Kind, Actor: PackageSaleText.Actor, Ok: false, Error: note), ct);
        return false;
    }
}

/// <summary>The OA chat (ZaloOaChat) and the ZNS temporary password (NotificationSettings) of the webhook site.</summary>
public sealed class ZaloPackageSaleMessenger(IServiceProvider services, IConfiguration configuration) : IPackageSaleMessenger
{
    public async Task<IReadOnlySet<string>> SellerTaxCodesAsync(CancellationToken ct = default) =>
        services.GetService<NotificationSettings>() is { } settings ? await settings.SharedTaxCodesAsync(ct) : new HashSet<string>();

    public async Task<string?> SendAsync(string phone, string text, IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct = default) =>
        services.GetService<ZaloOaChat>() is { } chat ? await chat.NotifyPhoneAsync(phone, text, buttons, ct) : "Chưa bật Zalo OA";

    public async Task<string?> SendPasswordAsync(string phone, string name, string password, CancellationToken ct = default) =>
        services.GetService<NotificationSettings>() is { } settings ? await settings.SendTemporaryPasswordAsync(phone, name, password, ct) : "Chưa cấu hình ZNS";

    public string LoginUrl => PublicPayLinks.Base(configuration) + "/account/login";
    public string PayUrl(string token) => PublicPayLinks.Base(configuration) + "/pay/" + Uri.EscapeDataString(token);
}

public sealed class SqlPackageSaleStore(IConfiguration configuration) : IPackageSaleStore
{
    public const string AuditAction = "CUSTOMER_CREATED_BY_PACKAGE_SALE";
    private string ConnectionString => configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString");

    private async Task<SqlConnection> Open(CancellationToken ct)
    {
        var cn = new SqlConnection(ConnectionString);
        await cn.OpenAsync(ct);
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, SqlTransaction? tx, params (string Name, object? Value)[] values)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public async Task<IReadOnlyList<PackageSaleOrder>> PaidOrdersAsync(IReadOnlySet<string> sellerTaxCodes, DateTime sinceUtc, CancellationToken ct = default)
    {
        if (sellerTaxCodes.Count == 0) return [];
        await using var cn = await Open(ct);
        // Before migration 097 there is nothing to do rather than an error every half minute.
        await using (var check = Command(cn, "SELECT CASE WHEN OBJECT_ID(N'dbo.PackageSaleActivations', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.CustomerProducts', N'ServicePackageId') IS NOT NULL THEN 1 ELSE 0 END", null))
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) != 1) return [];
        bool requests;
        await using (var probe = Command(cn, "SELECT CASE WHEN OBJECT_ID(N'dbo.PackageSaleRequests', N'U') IS NULL THEN 0 ELSE 1 END", null))
            requests = Convert.ToInt32(await probe.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
        var args = new List<(string, object?)> { ("@since", sinceUtc) };
        var names = sellerTaxCodes.Select((code, i) => { args.Add(("@tax" + i, code)); return "@tax" + i; }).ToList();
        await using var cmd = Command(cn, $"""
SELECT o.Id,o.CustomerId,o.OrderNo,o.PublicToken,b.Name,b.LegalName,b.TaxCode,b.Phone,b.Zalo,b.Email,b.Address,b.BuyerType,
 l.Quantity,l.AmountBeforeTax+l.TaxAmount,p.ServicePackageId,{(requests ? "r.Username" : "CAST(NULL AS varchar(100))")},CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.CustomerOrderEvents ev WHERE ev.OrderId=o.Id AND ev.Kind='BUYER_NO_INVOICE') THEN 1 ELSE 0 END AS bit)
FROM dbo.CustomerOrders o
JOIN dbo.Customers c ON c.Id=o.CustomerId AND c.IsDeleted=0
JOIN dbo.CustomerOrderLines l ON l.OrderId=o.Id
JOIN dbo.CustomerProducts p ON p.Id=l.ProductId AND p.CustomerId=o.CustomerId AND p.ServicePackageId IS NOT NULL
LEFT JOIN dbo.CustomerBuyers b ON b.Id=o.ContactId AND b.CustomerId=o.CustomerId
{(requests ? "LEFT JOIN dbo.PackageSaleRequests r ON r.OrderId=o.Id" : "")}
WHERE o.Status='PAID' AND o.PaidAt>=@since AND c.TaxCode IN ({string.Join(",", names)})
  AND NOT EXISTS (SELECT 1 FROM dbo.PackageSaleActivations a WHERE a.OrderId=o.Id)
ORDER BY o.PaidAt, o.Id, l.LineNumber
""", null, [.. args]);
        var orders = new List<PackageSaleOrder>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            var line = new PackageSaleLine(r.GetGuid(14), r.GetDecimal(12), r.GetDecimal(13));
            var id = r.GetGuid(0);
            if (orders.Count > 0 && orders[^1].OrderId == id) { orders[^1] = orders[^1] with { Lines = [.. orders[^1].Lines, line] }; continue; }
            orders.Add(new(id, r.GetGuid(1), r.GetString(2), S(3), S(4), S(5), S(6), S(7), S(8), S(9), S(10), S(11), [line], S(15), r.GetBoolean(16)));
        }
        return orders;
    }

    public async Task<bool> ClaimAsync(Guid orderId, Guid sellerCustomerId, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, "INSERT dbo.PackageSaleActivations(OrderId,SellerCustomerId,Status) VALUES(@o,@s,'CLAIMED')", null, ("@o", orderId), ("@s", sellerCustomerId));
        try { return await cmd.ExecuteNonQueryAsync(ct) == 1; }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
    }

    private const string AccountSelect = """
SELECT TOP (1) c.Id,u.Id,u.Username,c.Name
FROM dbo.Customers c
JOIN dbo.CustomerPortalMemberships m ON m.CustomerId=c.Id AND m.IsActive=1 AND m.PortalRole='OWNER'
JOIN dbo.Users u ON u.Id=m.UserId AND u.IsDeleted=0 AND u.IsActive=1
WHERE c.IsDeleted=0 AND
""";

    public async Task<PackageSaleAccount?> FindAccountAsync(string? taxCode, string? phone, CancellationToken ct = default)
    {
        if (taxCode is null && phone is null) return null;
        await using var cn = await Open(ct);
        await using var cmd = taxCode is not null
            ? Command(cn, AccountSelect + " c.TaxCode=@t ORDER BY m.CreatedAt", null, ("@t", taxCode))
            : Command(cn, AccountSelect + " u.Phone IN (@p,@p84) ORDER BY m.CreatedAt", null, ("@p", phone), ("@p84", "84" + phone![1..]));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3)) : null;
    }

    public async Task<(PackageSaleAccount? Account, string? Error)> CreateAccountAsync(PackageSaleSignup x, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        try
        {
            async Task<bool> Exists(string sql, string value)
            {
                await using var cmd = Command(cn, sql, tx, ("@v", value));
                return await cmd.ExecuteScalarAsync(ct) is not null;
            }
            // Operator 2026-12-03: T.A's customers are kept in step between T.A Portal and T.A's buyer list, so the buyer of the
            // order often already has its T.A Portal customer (same tax code, or the one linked to the buyer). That customer becomes
            // the account when nobody owns it yet, rather than a second customer for the same company.
            Guid? reuse = null;
            string? reuseCode = null;
            if (x.TaxCode is not null && await ExistingAsync("c.TaxCode=@v", x.TaxCode) is var byTax && byTax.Id is not null)
            {
                if (byTax.Owned) { await tx.RollbackAsync(ct); return (null, $"mã số thuế {x.TaxCode} đã có tài khoản chủ"); }
                (reuse, reuseCode) = (byTax.Id, byTax.Code);
            }
            else if (x.TaxCode is null && x.OrderId is Guid orderId && await ExistingAsync(
                "c.TaxCode IS NULL AND c.Id=(SELECT b.LinkedCustomerId FROM dbo.CustomerOrders o JOIN dbo.CustomerBuyers b ON b.Id=o.ContactId AND b.CustomerId=o.CustomerId WHERE o.Id=@o)",
                null, orderId) is { Id: not null, Owned: false } linked)
                (reuse, reuseCode) = (linked.Id, linked.Code);
            async Task<(Guid? Id, string? Code, bool Owned)> ExistingAsync(string where, string? value, Guid? order = null)
            {
                await using var cmd = Command(cn, $"""
SELECT TOP (1) c.Id,c.Code,CASE WHEN EXISTS(SELECT 1 FROM dbo.CustomerPortalMemberships m WHERE m.CustomerId=c.Id AND m.IsActive=1 AND m.PortalRole='OWNER') THEN 1 ELSE 0 END
FROM dbo.Customers c WITH (UPDLOCK, HOLDLOCK) WHERE c.IsDeleted=0 AND {where}
""", tx, ("@v", value), ("@o", order));
                await using var r = await cmd.ExecuteReaderAsync(ct);
                return await r.ReadAsync(ct) ? (r.GetGuid(0), r.GetString(1), r.GetInt32(2) == 1) : (null, null, false);
            }
            string code;
            if (reuseCode is not null) code = reuseCode;
            else if (x.TaxCode is not null)
                code = await Exists("SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE Code=@v AND IsDeleted=0", x.TaxCode) ? "DK" + x.TaxCode : x.TaxCode;
            else
                do code = "CN" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString(CultureInfo.InvariantCulture);
                while (await Exists("SELECT 1 FROM dbo.Customers WITH (UPDLOCK, HOLDLOCK) WHERE Code=@v AND IsDeleted=0", code));
            // The sign-in name is the Zalo phone (else the tax code): easy to remember; a number is added when it is taken.
            // Operator 2026-12-03: the name chosen on the sale page first (when still free).
            var baseName = x.Username is { } chosen && !await Exists("SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", chosen.ToUpperInvariant())
                ? chosen
                : UsernameRules.FromCompany(TAPortal.Integrations.Tingee.OrderInvoiceRules.IsPlaceholder(x.CompanyName) ? null : x.CompanyName) is { Length: > 0 } fromName ? fromName
                : x.Phone is string p ? UsernameRules.FromPhone(p) : x.TaxCode ?? "user";
            var username = baseName;
            for (var n = 2; await Exists("SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", username.ToUpperInvariant()); n++)
                username = baseName + "_" + n.ToString(CultureInfo.InvariantCulture);
            // The email is kept only when no other account uses it (it also signs in).
            var email = x.Email is { Length: > 0 } e && !await Exists("SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK) WHERE (NormalizedUsername=@v OR NormalizedEmail=@v) AND IsDeleted=0", e.ToUpperInvariant()) ? e : null;
            var customerId = reuse ?? Guid.NewGuid();
            var userId = Guid.NewGuid();
            await using (var c = Command(cn, reuse is null
                ? "INSERT dbo.Customers(Id,Code,Name,TaxCode,Email,Phone,Address,CustomerType,Status,IsActive,CreatedBy) VALUES(@id,@code,@name,@tax,@email,@phone,@address,@type,'ACTIVE',1,@u)"
                : "UPDATE dbo.Customers SET Name=@name,Email=COALESCE(Email,@email),Phone=COALESCE(Phone,@phone),Address=COALESCE(Address,@address),CustomerType=@type,Status='ACTIVE',IsActive=1,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@u WHERE Id=@id", tx,
                ("@id", customerId), ("@code", code), ("@name", Cut(x.CompanyName, 250)), ("@tax", x.TaxCode), ("@email", email), ("@phone", x.Phone), ("@address", Cut(x.Address, 500)), ("@type", x.CustomerType), ("@u", userId)))
                await c.ExecuteNonQueryAsync(ct);
            await using (var u = Command(cn, "INSERT dbo.Users(Id,Username,NormalizedUsername,DisplayName,Email,NormalizedEmail,Phone,PasswordHash,MustChangePassword,Status,IsActive,CreatedBy) VALUES(@u,@name,@nu,@display,@email,@ne,@phone,@hash,1,'ACTIVE',1,@u)", tx,
                ("@u", userId), ("@name", username), ("@nu", username.ToUpperInvariant()), ("@display", Cut(x.ContactName, 200)), ("@email", email), ("@ne", email?.ToUpperInvariant()), ("@phone", x.Phone), ("@hash", x.PasswordHash)))
                await u.ExecuteNonQueryAsync(ct);
            await using (var m = Command(cn, "INSERT dbo.CustomerPortalMemberships(Id,UserId,CustomerId,PortalRole,IsActive,CreatedBy) VALUES(NEWID(),@u,@c,'OWNER',1,@u)", tx, ("@u", userId), ("@c", customerId)))
                await m.ExecuteNonQueryAsync(ct);
            // No password and no contact details in the audit row.
            await AuditSql.WriteOrThrowAsync(cn, tx, AuditPolicy.RequireDurable(configuration), userId, AuditAction, "dbo.Customers", customerId.ToString(), "{}",
                AuditSql.Json(("code", code), ("customerType", x.CustomerType), ("userId", userId), ("role", "OWNER"), ("via", "ZALO_OA_PACKAGE_SALE"), ("existingCustomer", reuse is not null)), null);
            await tx.CommitAsync(ct);
            return (new(customerId, userId, username, x.CompanyName), null);
        }
        catch (AuditUnavailableException) { await tx.RollbackAsync(ct); return (null, "chưa ghi được nhật ký hệ thống"); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { await tx.RollbackAsync(ct); return (null, "trùng tên đăng nhập hoặc mã số thuế"); }
    }

    public async Task FinishAsync(Guid orderId, string status, PackageSaleAccount? account, bool created, string? purchases, string? note, CancellationToken ct = default)
    {
        await using var cn = await Open(ct);
        await using var cmd = Command(cn, """
UPDATE dbo.PackageSaleActivations SET Status=@s,BuyerCustomerId=@c,BuyerUserId=@u,AccountCreated=@created,Purchases=@p,Note=@n,UpdatedAt=SYSUTCDATETIME() WHERE OrderId=@o
""", null, ("@s", status), ("@c", account?.CustomerId), ("@u", account?.UserId), ("@created", created), ("@p", Cut(purchases, 400)), ("@n", Cut(note, 1000)), ("@o", orderId));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public Task LogAsync(OrderEvent e, CancellationToken ct = default) => OrderEventLog.AddAsync(configuration["Database:ConnectionString"], e, ct);

    private static string? Cut(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
}

/// <summary>Runs <see cref="PackageSaleActivator"/> every 20 seconds in the webhook site.</summary>
public sealed class PackageSaleWorker(IServiceScopeFactory scopes, ILogger<PackageSaleWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PackageSaleActivator>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "PACKAGE_SALE_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
