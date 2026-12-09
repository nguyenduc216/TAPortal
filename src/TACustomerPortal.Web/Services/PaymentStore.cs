using Microsoft.Data.SqlClient;

namespace TACustomerPortal.Web.Services;

// Customer Portal payments data (migration 011). Every method takes the signed-in customer's id and filters by it in SQL,
// so one customer can never read or change another customer's bank accounts, contacts or orders.

public sealed record BankAccount(
    Guid Id, string BankBin, string BankCode, string BankName, string AccountType, string? AccountNumber, string? AccountName,
    string? VaAccountNumber, bool IsNotifyAccountNumber, long? ShopId, string Status, string? ConfirmId, DateTime? ConfirmExpiresAt,
    string? ActionLink, string? LastError, bool IsDefault, DateTime CreatedAt)
{
    /// <summary>The account payers transfer to: the VA when there is one, otherwise the notified root account.</summary>
    public string? ReceiveAccount => VaAccountNumber ?? (IsNotifyAccountNumber ? AccountNumber : null);
    public bool IsActive => Status == BankStatus.Active;
}

public static class BankStatus
{
    public const string PendingOtp = "PENDING_OTP", PendingBank = "PENDING_BANK", Active = "ACTIVE", Failed = "FAILED", PendingDelete = "PENDING_DELETE", Deleted = "DELETED";
}

public sealed record Contact(Guid Id, string Code, string Name, string? LegalName, string? TaxCode, string? Phone, string? Email, string? Address, string? Note, bool IsActive,
    string? BuyerType = null, string? BuyerGroup = null, string? IdentityNumber = null, string? Zalo = null, string? BankName = null, string? BankAccountNumber = null,
    string? BankAccountName = null, string? ZaloPaymentPhones = null, string? ZaloInvoicePhones = null)
{
    /// <summary>Stored type, or for rows saved before the type existed: a tax code ⇒ business, otherwise a retail customer.</summary>
    public string Type => BuyerTypes.Normalize(BuyerType) ?? (TaxCode is null ? BuyerTypes.Individual : BuyerTypes.Business);
}

/// <summary>Kinds of buyer a company sells to (operator 2026-11-06): only a business must give a tax code.</summary>
public static class BuyerTypes
{
    public const string Individual = "INDIVIDUAL";
    public const string Household = "HOUSEHOLD";
    public const string Business = "BUSINESS";
    public const string Organization = "ORGANIZATION";
    public static readonly IReadOnlyList<string> All = [Individual, Household, Business, Organization];

    public static string? Normalize(string? value) => All.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Label(string type) => type switch
    {
        Household => "Hộ kinh doanh",
        Business => "Doanh nghiệp",
        Organization => "Tổ chức khác",
        _ => "Khách lẻ"
    };

    public static string Hint(string type) => type switch
    {
        Household => "Cửa hàng, quán, hộ cá thể",
        Business => "Công ty, chi nhánh — cần MST",
        Organization => "Trường, hội, đơn vị sự nghiệp",
        _ => "Cá nhân, không cần MST"
    };

    /// <summary>Suggestions for the free "nhóm khách" field.</summary>
    public static readonly IReadOnlyList<string> Groups = ["Nhà hàng", "Quán cà phê", "Khách sạn", "Bán lẻ", "Bán buôn", "Spa / làm đẹp", "Giáo dục", "Y tế", "Văn phòng"];
}

/// <summary>ProductId: the catalogue product the line was taken from (migration 034); null for a typed line. Only written on create.</summary>
public sealed record OrderLine(int LineNumber, string ItemName, string? UnitName, decimal Quantity, decimal UnitPrice, string TaxRateCode, decimal AmountBeforeTax, decimal TaxAmount,
    Guid? ProductId = null)
{
    public decimal Total => AmountBeforeTax + TaxAmount;
}

public sealed record Order(
    Guid Id, string OrderNo, Guid? ContactId, string? ContactName, Guid? BankAccountId, string? Description, decimal Amount, decimal PaidAmount,
    string Status, string? QrType, string? QrPayload, string? QrAccount, string? BillId, int QrExpireMinutes, DateTime? ExpiresAt,
    bool AutoIssueInvoice, string InvoiceStatus, string? LastError, DateTime CreatedAt, IReadOnlyList<OrderLine> Lines,
    decimal? PartnerPaidAmount = null, DateTime? PartnerCheckedAt = null,
    string? InvoiceCode = null, string? InvoiceNumber = null, DateTime? InvoiceIssuedAt = null, string? InvoiceError = null, DateTime? InvoiceEmailedAt = null,
    bool? PricesIncludeTax = null, decimal ManualPaidAmount = 0, string? InvoiceIssueMode = null, decimal OffQrPaid = 0, int RepeatPayments = 0, string? InvoiceLookupCode = null,
    string? InvoiceBuyerCheck = null, DateTime? InvoiceBuyerCheckAt = null, string? InvoiceBuyerNote = null)
{
    /// <summary>
    /// Operator 2026-12-02: payments still to review that named this order after it was paid in full (flag ALREADY_PAID):
    /// the accountant refunds or records them.
    /// </summary>
    public bool HasRepeatPayment => RepeatPayments > 0;
    /// <summary>How the prices were typed; orders from before migration 073 (NULL) were typed including VAT.</summary>
    public bool TypedIncludingTax => PricesIncludeTax ?? true;
    /// <summary>Lines can still be changed: no QR yet and no money (operator 2026-11-29: save first, then "Tạo QR").</summary>
    public bool IsEditable => Status == OrderStatus.Draft && PaidAmount == 0 && QrPayload is null;
    public decimal Remaining => Math.Max(0, Amount - PaidAmount);
    public decimal Overpaid => Math.Max(0, PaidAmount - Amount);
    /// <summary>The payment service reported a different amount paid than the system counted from bank notifications.</summary>
    /// <summary>
    /// The payment service reported a different amount paid than the system counted from bank notifications. Amounts recorded
    /// by hand (<see cref="ManualPaidAmount"/>, "Hoàn thành đơn hàng") and, for a dynamic QR, money found by the order number in the
    /// transfer content (<see cref="OffQrPaid"/>, operator 2026-12-02) never reach the payment service, so they are added to its figure.
    /// </summary>
    public bool PartnerDiffers => PartnerPaidAmount is decimal p && p + ManualPaidAmount + OffQrPaid != PaidAmount;
}

/// <summary>How a payment recorded by hand was made (dbo.CustomerOrderManualPayments.Method, migration 080).</summary>
public static class ManualPaymentMethod
{
    public const string Cash = "CASH", Transfer = "TRANSFER";
    public static bool IsKnown(string? method) => method is Cash or Transfer;
    public static string Label(string method) => method == Cash ? "Tiền mặt" : "Chuyển khoản";
}

/// <summary>
/// "Hoàn thành đơn hàng" (operator 2026-12-01): an amount the buyer paid outside the QR. <paramref name="IssueInvoice"/>: the
/// order's automatic e-invoice setting from now on (ticked: issued once the order is paid in full; not ticked: not issued).
/// </summary>
public sealed record ManualPayment(decimal Amount, string Method, string? Note, bool IssueInvoice, string? InvoiceMode = null);

/// <param name="Code">OK, NOT_FOUND, WRONG_STATE (cancelled, paid or waiting for reconciliation).</param>
public sealed record ManualPaymentResult(string Code, string? Status = null, decimal PaidAmount = 0, decimal Amount = 0)
{
    public bool Ok => Code == "OK";
}

public static class OrderStatus
{
    public const string Draft = "DRAFT", Awaiting = "AWAITING_PAYMENT", Partial = "PARTIALLY_PAID", Paid = "PAID", Expired = "EXPIRED", Cancelled = "CANCELLED";
    /// <summary>Money arrived after the QR expired / on a cancelled order (migration 019): waits for staff in "Đối soát giao dịch".</summary>
    public const string ExpiredPaid = "EXPIRED_PAID", CancelledPaid = "CANCELLED_PAID";
    public static bool IsOpen(string status) => status is Draft or Awaiting or Partial;
}

public sealed record NewOrder(Guid? ContactId, Guid BankAccountId, string? Description, int QrExpireMinutes, bool AutoIssueInvoice, IReadOnlyList<OrderLine> Lines,
    bool PricesIncludeTax = false, string? InvoiceIssueMode = null)
{
    public decimal Amount => Lines.Sum(l => l.Total);
}

/// <param name="PricesIncludeTaxDefault">New orders: prices typed including VAT. Default false, prices before VAT (operator 2026-11-29).</param>
public sealed record PaymentSettings(bool AutoIssueInvoiceDefault, int DefaultQrExpireMinutes, bool PricesIncludeTaxDefault = false)
{
    public static readonly PaymentSettings Default = new(true, 1440);
}

public interface IPaymentStore
{
    Task<long?> MerchantIdAsync(Guid customerId);

    Task<IReadOnlyList<BankAccount>> BankAccountsAsync(Guid customerId);
    Task<BankAccount?> BankAccountAsync(Guid customerId, Guid id);
    Task<Guid> AddBankAccountAsync(Guid customerId, BankAccount account, Guid actor);
    Task UpdateBankAccountAsync(Guid customerId, BankAccount account, Guid actor);
    Task SetDefaultBankAccountAsync(Guid customerId, Guid id, Guid actor);

    Task<IReadOnlyList<Contact>> ContactsAsync(Guid customerId);
    Task<Contact?> ContactAsync(Guid customerId, Guid id);
    /// <summary>Insert (Id empty) or update. False when the code is already used by another contact of this customer.</summary>
    Task<bool> SaveContactAsync(Guid customerId, Contact contact, Guid actor);
    /// <summary>Operator 2026-12-09: the buyer's more Zalo numbers for payment requests and for the e-invoice link (stored form).</summary>
    Task SaveContactZaloPhonesAsync(Guid customerId, Guid contactId, string? paymentPhones, string? invoicePhones) => Task.CompletedTask;
    Task SetContactActiveAsync(Guid customerId, Guid id, bool active, Guid actor);

    Task<IReadOnlyList<Order>> OrdersAsync(Guid customerId);
    Task<Order?> OrderAsync(Guid customerId, Guid id);
    Task<(Guid Id, string OrderNo)> CreateOrderAsync(Guid customerId, NewOrder order, Guid actor);
    /// <summary>
    /// Replaces the details and lines of an order that has no QR and no money yet (DRAFT). False when the order is no longer a
    /// draft: once a QR exists the amount is fixed, since the QR carries it.
    /// </summary>
    Task<bool> UpdateDraftOrderAsync(Guid customerId, Guid id, NewOrder order, Guid actor) => Task.FromResult(false);
    /// <summary>
    /// Writes the mutable state of an order: status, QR, expiry, last error. The amount paid is never written here (only the
    /// payment processor and staff reconciliation change it), and a payment status is recomputed from the stored amount.
    /// </summary>
    Task UpdateOrderAsync(Guid customerId, Order order, Guid actor);
    /// <summary>Stores the amount paid reported by the payment service, next to the system's own count.</summary>
    Task RecordPartnerPaidAsync(Guid customerId, Guid orderId, decimal partnerPaid);

    Task<PaymentSettings> SettingsAsync(Guid customerId);
    Task SaveSettingsAsync(Guid customerId, PaymentSettings settings, Guid actor);

    /// <summary>What happened to an order after it was created: its payments (direct or through a payment collection) and the messages sent to the buyer about them.</summary>
    Task<OrderActivity> OrderActivityAsync(Guid customerId, Guid orderId) => Task.FromResult(OrderActivity.Empty);

    /// <summary>Order history (operator 2026-12-02): who created the order, its logged events and Zalo chat sends.</summary>
    Task<OrderHistoryData> OrderHistoryAsync(Guid customerId, Guid orderId) => Task.FromResult(OrderHistoryData.Empty);
    /// <summary>Adds one entry to the order history; never fails the work it describes.</summary>
    Task AddOrderEventAsync(TAPortal.Integrations.OrderEvent e) => Task.CompletedTask;

    /// <summary>
    /// Records an amount paid outside the QR (migration 080) and moves the order's payment status with it, in one transaction:
    /// PAID when the order is covered (e-invoice queued when <see cref="ManualPayment.IssueInvoice"/>), else PARTIALLY_PAID.
    /// Only for an order that is open or expired (not cancelled, not already paid, not waiting for reconciliation).
    /// </summary>
    Task<ManualPaymentResult> RecordManualPaymentAsync(Guid customerId, Guid orderId, ManualPayment payment, Guid actor) =>
        throw new NotSupportedException();
}

/// <summary>A payment counted on an order. <paramref name="CollectionNo"/>: paid through that payment collection (only this order's share).</summary>
public sealed record OrderPayment(long TransactionId, decimal Amount, DateTime At, string Status, string? CollectionNo,
    string? MatchedBy = null, string? Bank = null, string? TransactionCode = null, string? Content = null, string? ResolvedBy = null, string? ResolutionNote = null);

/// <summary>A message to the buyer (email or Zalo) about a payment of the order, as queued in the notification outbox.</summary>
public sealed record OrderNotice(long TransactionId, string Channel, string Recipient, string Status, DateTime CreatedAt, DateTime? SentAt, string? Subject, string Body, string? Error);

/// <summary>An amount recorded by hand on the order ("Hoàn thành đơn hàng", migration 080).</summary>
public sealed record OrderManualPayment(long Id, decimal Amount, string Method, DateTime At, string? Note);

/// <summary>One logged entry of an order's history (dbo.CustomerOrderEvents); <paramref name="ActorName"/> from the user who did it.</summary>
public sealed record OrderEventRow(DateTime At, string Kind, string? ActorName, string? Actor, string? Channel, string? Recipient, string? Content, bool Ok, string? Error);

/// <summary>A Zalo chat send recorded before the history existed (dbo.ZaloOaOrderSends / ZaloOaInvoiceSends): time only, no text.</summary>
public sealed record OrderChatSend(DateTime At, bool Invoice, string? Result);

public sealed record OrderHistoryData(string? CreatedBy, IReadOnlyList<OrderEventRow> Events, IReadOnlyDictionary<long, string> ManualBy, IReadOnlyList<OrderChatSend> ChatSends)
{
    public static readonly OrderHistoryData Empty = new(null, [], new Dictionary<long, string>(), []);
}

public sealed record OrderActivity(IReadOnlyList<OrderPayment> Payments, IReadOnlyList<OrderNotice> BuyerNotices, IReadOnlyList<OrderManualPayment>? ManualPayments = null)
{
    public static readonly OrderActivity Empty = new([], []);
    public IReadOnlyList<OrderManualPayment> Manual => ManualPayments ?? [];
}

public sealed class SqlPaymentStore(IConfiguration configuration) : IPaymentStore
{
    private async Task<SqlConnection> Open()
    {
        var cn = new SqlConnection(configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Configure Database__ConnectionString"));
        await cn.OpenAsync();
        return cn;
    }

    private static SqlCommand Command(SqlConnection cn, string sql, params (string Name, object? Value)[] args) => Command(cn, null, sql, args);

    private static SqlCommand Command(SqlConnection cn, SqlTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static string? S(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public async Task<long?> MerchantIdAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT MerchantId FROM dbo.TingeeMerchants WHERE CustomerId=@c", ("@c", customerId));
        return await cmd.ExecuteScalarAsync() is long id ? id : null;
    }

    // ---- bank accounts ------------------------------------------------------------------------------------
    private const string BankColumns = "Id,BankBin,BankCode,BankName,AccountType,AccountNumber,AccountName,VaAccountNumber,IsNotifyAccountNumber,TingeeShopId,Status,ConfirmId,ConfirmExpiresAt,ActionLink,LastError,IsDefault,CreatedAt";

    private static BankAccount ReadBank(SqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), S(r, 5), S(r, 6), S(r, 7),
        r.GetBoolean(8), r.IsDBNull(9) ? null : r.GetInt64(9), r.GetString(10), S(r, 11), r.IsDBNull(12) ? null : r.GetDateTime(12), S(r, 13), S(r, 14), r.GetBoolean(15), r.GetDateTime(16));

    public async Task<IReadOnlyList<BankAccount>> BankAccountsAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {BankColumns} FROM dbo.CustomerBankAccounts WHERE CustomerId=@c AND Status<>'DELETED' ORDER BY IsDefault DESC, CreatedAt DESC", ("@c", customerId));
        var list = new List<BankAccount>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadBank(r));
        return list;
    }

    public async Task<BankAccount?> BankAccountAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {BankColumns} FROM dbo.CustomerBankAccounts WHERE CustomerId=@c AND Id=@id AND Status<>'DELETED'", ("@c", customerId), ("@id", id));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadBank(r) : null;
    }

    public async Task<Guid> AddBankAccountAsync(Guid customerId, BankAccount a, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
INSERT dbo.CustomerBankAccounts(CustomerId,BankBin,BankCode,BankName,AccountType,AccountNumber,AccountName,VaAccountNumber,IsNotifyAccountNumber,TingeeShopId,Status,ConfirmId,ConfirmExpiresAt,ActionLink,LastError,IsDefault,CreatedBy)
OUTPUT inserted.Id
VALUES(@c,@bin,@code,@name,@type,@number,@holder,@va,@notify,@shop,@status,@confirm,@expires,@link,@error,
 CASE WHEN EXISTS(SELECT 1 FROM dbo.CustomerBankAccounts WHERE CustomerId=@c AND Status='ACTIVE') THEN 0 ELSE 1 END,@actor)
""", ("@c", customerId), ("@bin", a.BankBin), ("@code", a.BankCode), ("@name", a.BankName), ("@type", a.AccountType), ("@number", a.AccountNumber), ("@holder", a.AccountName),
            ("@va", a.VaAccountNumber), ("@notify", a.IsNotifyAccountNumber), ("@shop", a.ShopId), ("@status", a.Status), ("@confirm", a.ConfirmId), ("@expires", a.ConfirmExpiresAt),
            ("@link", a.ActionLink), ("@error", a.LastError), ("@actor", actor));
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task UpdateBankAccountAsync(Guid customerId, BankAccount a, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerBankAccounts SET AccountNumber=@number,VaAccountNumber=@va,TingeeShopId=@shop,Status=@status,ConfirmId=@confirm,ConfirmExpiresAt=@expires,
 ActionLink=@link,LastError=@error,IsDefault=CASE WHEN @status='ACTIVE' THEN IsDefault ELSE 0 END,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND Id=@id
""", ("@c", customerId), ("@id", a.Id), ("@number", a.AccountNumber), ("@va", a.VaAccountNumber), ("@shop", a.ShopId), ("@status", a.Status), ("@confirm", a.ConfirmId),
            ("@expires", a.ConfirmExpiresAt), ("@link", a.ActionLink), ("@error", a.LastError), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SetDefaultBankAccountAsync(Guid customerId, Guid id, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
IF EXISTS(SELECT 1 FROM dbo.CustomerBankAccounts WHERE CustomerId=@c AND Id=@id AND Status='ACTIVE')
UPDATE dbo.CustomerBankAccounts SET IsDefault=CASE WHEN Id=@id THEN 1 ELSE 0 END,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND (IsDefault=1 OR Id=@id)
""", ("@c", customerId), ("@id", id), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    // ---- contacts -----------------------------------------------------------------------------------------
    private const string ContactColumns = "Id,Code,Name,LegalName,TaxCode,Phone,Email,Address,Note,IsActive,BuyerType,BuyerGroup,IdentityNumber,Zalo,BankName,BankAccountNumber,BankAccountName,ZaloPaymentPhones,ZaloInvoicePhones";
    private static Contact ReadContact(SqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), S(r, 7), S(r, 8), r.GetBoolean(9),
        S(r, 10), S(r, 11), S(r, 12), S(r, 13), S(r, 14), S(r, 15), S(r, 16), S(r, 17), S(r, 18));

    public async Task SaveContactZaloPhonesAsync(Guid customerId, Guid contactId, string? paymentPhones, string? invoicePhones)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerBuyers SET ZaloPaymentPhones=@pay,ZaloInvoicePhones=@inv WHERE CustomerId=@c AND Id=@id AND IsDeleted=0",
            ("@c", customerId), ("@id", contactId), ("@pay", paymentPhones), ("@inv", invoicePhones));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<Contact>> ContactsAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {ContactColumns} FROM dbo.CustomerBuyers WHERE CustomerId=@c AND IsDeleted=0 ORDER BY Name", ("@c", customerId));
        var list = new List<Contact>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadContact(r));
        return list;
    }

    public async Task<Contact?> ContactAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, $"SELECT {ContactColumns} FROM dbo.CustomerBuyers WHERE CustomerId=@c AND Id=@id AND IsDeleted=0", ("@c", customerId), ("@id", id));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadContact(r) : null;
    }

    public async Task<bool> SaveContactAsync(Guid customerId, Contact x, Guid actor)
    {
        await using var cn = await Open();
        var sql = x.Id == Guid.Empty
            ? """
INSERT dbo.CustomerBuyers(CustomerId,Code,Name,LegalName,TaxCode,Phone,Email,Address,Note,IsActive,CreatedBy,BuyerType,BuyerGroup,IdentityNumber,Zalo,BankName,BankAccountNumber,BankAccountName)
OUTPUT INSERTED.Id
VALUES(@c,@code,@name,@legal,@tax,@phone,@email,@address,@note,1,@actor,@type,@group,@identity,@zalo,@bank,@bankNo,@bankName)
"""
            : """
UPDATE dbo.CustomerBuyers SET Code=@code,Name=@name,LegalName=@legal,TaxCode=@tax,Phone=@phone,Email=@email,Address=@address,Note=@note,
 BuyerType=@type,BuyerGroup=@group,IdentityNumber=@identity,Zalo=@zalo,BankName=@bank,BankAccountNumber=@bankNo,BankAccountName=@bankName,
 UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c AND Id=@id AND IsDeleted=0
""";
        await using var cmd = Command(cn, sql, ("@c", customerId), ("@id", x.Id), ("@code", x.Code), ("@name", x.Name), ("@legal", x.LegalName), ("@tax", x.TaxCode),
            ("@phone", x.Phone), ("@email", x.Email), ("@address", x.Address), ("@note", x.Note), ("@actor", actor), ("@type", x.Type), ("@group", x.BuyerGroup),
            ("@identity", x.IdentityNumber), ("@zalo", x.Zalo), ("@bank", x.BankName), ("@bankNo", x.BankAccountNumber), ("@bankName", x.BankAccountName));
        Guid buyerId;
        try
        {
            if (x.Id == Guid.Empty) buyerId = (Guid)(await cmd.ExecuteScalarAsync())!;
            else if (await cmd.ExecuteNonQueryAsync() == 1) buyerId = x.Id;
            else return true;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return false; }
        // Operator 2026-12-03: T.A's own buyers are kept in step with T.A Portal's customers (no-op for other sellers).
        await TAPortal.Shared.TaCustomerSync.TryBuyerChangedAsync(configuration, customerId, buyerId, actor);
        return true;
    }

    public async Task SetContactActiveAsync(Guid customerId, Guid id, bool active, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerBuyers SET IsActive=@a,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c AND Id=@id AND IsDeleted=0",
            ("@c", customerId), ("@id", id), ("@a", active), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    // ---- orders -------------------------------------------------------------------------------------------
    private const string OrderSelect = """
SELECT o.Id,o.OrderNo,o.ContactId,c.Name,o.BankAccountId,o.Description,o.Amount,o.PaidAmount,o.Status,o.QrType,o.QrPayload,o.QrAccount,o.BillId,
 o.QrExpireMinutes,o.ExpiresAt,o.AutoIssueInvoice,o.InvoiceStatus,o.LastError,o.CreatedAt,o.PartnerPaidAmount,o.PartnerCheckedAt,
 o.InvoiceCode,o.InvoiceNumber,o.InvoiceIssuedAt,o.InvoiceError,o.InvoiceEmailedAt,o.PricesIncludeTax,
 (SELECT ISNULL(SUM(mp.Amount),0) FROM dbo.CustomerOrderManualPayments mp WHERE mp.OrderId=o.Id),o.InvoiceIssueMode,
 CASE WHEN o.QrType='RECURRING' THEN (SELECT ISNULL(SUM(t.Amount),0) FROM dbo.PaymentTransactions t WHERE t.OrderId=o.Id AND t.MatchedBy='CONTENT' AND t.Status IN ('MATCHED','REVIEW','RESOLVED')) ELSE 0 END,
 (SELECT COUNT(*) FROM dbo.PaymentTransactions t WHERE t.OrderId=o.Id AND t.Status='REVIEW' AND t.Flags LIKE '%ALREADY_PAID%'),o.InvoiceLookupCode,
 o.InvoiceBuyerCheck,o.InvoiceBuyerCheckAt,o.InvoiceBuyerNote
FROM dbo.CustomerOrders o LEFT JOIN dbo.CustomerBuyers c ON c.Id=o.ContactId AND c.CustomerId=o.CustomerId
""";

    private static Order ReadOrder(SqlDataReader r, IReadOnlyList<OrderLine> lines) => new(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2), S(r, 3),
        r.IsDBNull(4) ? null : r.GetGuid(4), S(r, 5), r.GetDecimal(6), r.GetDecimal(7), r.GetString(8), S(r, 9), S(r, 10), S(r, 11), S(r, 12), r.GetInt32(13),
        r.IsDBNull(14) ? null : r.GetDateTime(14), r.GetBoolean(15), r.GetString(16), S(r, 17), r.GetDateTime(18), lines,
        r.IsDBNull(19) ? null : r.GetDecimal(19), r.IsDBNull(20) ? null : r.GetDateTime(20),
        S(r, 21), S(r, 22), r.IsDBNull(23) ? null : r.GetDateTime(23), S(r, 24), r.IsDBNull(25) ? null : r.GetDateTime(25), r.IsDBNull(26) ? null : r.GetBoolean(26),
        r.GetDecimal(27), S(r, 28), r.GetDecimal(29), r.GetInt32(30), S(r, 31),
        S(r, 32), r.IsDBNull(33) ? null : DateTime.SpecifyKind(r.GetDateTime(33), DateTimeKind.Utc), S(r, 34));

    public async Task<IReadOnlyList<Order>> OrdersAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, OrderSelect + " WHERE o.CustomerId=@c ORDER BY o.CreatedAt DESC", ("@c", customerId));
        var list = new List<Order>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(ReadOrder(r, []));
        return list;
    }

    public async Task<Order?> OrderAsync(Guid customerId, Guid id)
    {
        await using var cn = await Open();
        var lines = new List<OrderLine>();
        await using (var linesCmd = Command(cn, """
SELECT l.LineNumber,l.ItemName,l.UnitName,l.Quantity,l.UnitPrice,l.TaxRateCode,l.AmountBeforeTax,l.TaxAmount,l.ProductId
FROM dbo.CustomerOrderLines l JOIN dbo.CustomerOrders o ON o.Id=l.OrderId WHERE o.CustomerId=@c AND o.Id=@id ORDER BY l.LineNumber
""", ("@c", customerId), ("@id", id)))
        await using (var lr = await linesCmd.ExecuteReaderAsync())
            while (await lr.ReadAsync())
                lines.Add(new(lr.GetInt32(0), lr.GetString(1), S(lr, 2), lr.GetDecimal(3), lr.GetDecimal(4), lr.GetString(5), lr.GetDecimal(6), lr.GetDecimal(7),
                    lr.IsDBNull(8) ? null : lr.GetGuid(8)));
        await using var cmd = Command(cn, OrderSelect + " WHERE o.CustomerId=@c AND o.Id=@id", ("@c", customerId), ("@id", id));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadOrder(r, lines) : null;
    }

    public async Task<OrderActivity> OrderActivityAsync(Guid customerId, Guid orderId)
    {
        await using var cn = await Open();
        var payments = new List<OrderPayment>();
        await using (var cmd = Command(cn, """
SELECT t.Id,t.Amount,ISNULL(t.TransactionAt,t.ReceivedAt),t.Status,CAST(NULL AS nvarchar(30)),t.MatchedBy,t.Bank,t.TransactionCode,t.Content,
 (SELECT ISNULL(NULLIF(u.DisplayName,''),u.Username) FROM dbo.Users u WHERE u.Id=t.ResolvedBy),t.ResolutionNote
FROM dbo.PaymentTransactions t WHERE t.CustomerId=@c AND t.OrderId=@o AND t.Status IN ('MATCHED','REVIEW','RESOLVED')
UNION ALL
SELECT t.Id,a.Amount,ISNULL(t.TransactionAt,t.ReceivedAt),t.Status,pc.CollectionNo,t.MatchedBy,t.Bank,t.TransactionCode,t.Content,
 (SELECT ISNULL(NULLIF(u.DisplayName,''),u.Username) FROM dbo.Users u WHERE u.Id=t.ResolvedBy),t.ResolutionNote
FROM dbo.PaymentAllocations a
JOIN dbo.PaymentTransactions t ON t.Id=a.TransactionId AND t.CustomerId=@c
JOIN dbo.PaymentCollections pc ON pc.Id=a.CollectionId AND pc.CustomerId=@c
WHERE a.OrderId=@o
ORDER BY 3,1
""", ("@c", customerId), ("@o", orderId)))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                payments.Add(new(r.GetInt64(0), r.GetDecimal(1), DateTime.SpecifyKind(r.GetDateTime(2), DateTimeKind.Utc), r.GetString(3), S(r, 4),
                    S(r, 5), S(r, 6), S(r, 7), S(r, 8), S(r, 9), S(r, 10)));
        var manual = new List<OrderManualPayment>();
        await using (var cmd = Command(cn, "SELECT Id,Amount,Method,PaidAt,Note FROM dbo.CustomerOrderManualPayments WHERE CustomerId=@c AND OrderId=@o ORDER BY PaidAt,Id",
            ("@c", customerId), ("@o", orderId)))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                manual.Add(new(r.GetInt64(0), r.GetDecimal(1), r.GetString(2), DateTime.SpecifyKind(r.GetDateTime(3), DateTimeKind.Utc), S(r, 4)));
        var notices = new List<OrderNotice>();
        if (payments.Count > 0)
        {
            // Buyer messages are the company's own channels (scope CUSTOMER) that reach the buyer: email and Zalo ZNS.
            var ids = string.Join(",", payments.Select(p => p.TransactionId).Distinct());
            await using var cmd = Command(cn, $"""
SELECT n.TransactionId,n.Channel,n.Recipient,n.Status,n.CreatedAt,n.SentAt,n.Subject,n.Body,n.LastError
FROM dbo.NotificationOutbox n WHERE n.CustomerId=@c AND n.Scope='CUSTOMER' AND n.Channel IN ('SMTP','ZALO_OA') AND n.TransactionId IN ({ids})
ORDER BY n.Id
""", ("@c", customerId));
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                notices.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc),
                    r.IsDBNull(5) ? null : DateTime.SpecifyKind(r.GetDateTime(5), DateTimeKind.Utc), S(r, 6), r.GetString(7), S(r, 8)));
        }
        return new(payments, notices, manual);
    }

    public async Task<OrderHistoryData> OrderHistoryAsync(Guid customerId, Guid orderId)
    {
        await using var cn = await Open();
        string? createdBy = null;
        await using (var cmd = Command(cn, "SELECT ISNULL(NULLIF(u.DisplayName,''),u.Username) FROM dbo.CustomerOrders o LEFT JOIN dbo.Users u ON u.Id=o.CreatedBy WHERE o.CustomerId=@c AND o.Id=@o",
            ("@c", customerId), ("@o", orderId)))
            createdBy = await cmd.ExecuteScalarAsync() as string;
        var events = new List<OrderEventRow>();
        await using (var cmd = Command(cn, """
IF OBJECT_ID(N'dbo.CustomerOrderEvents', N'U') IS NOT NULL
SELECT TOP (300) e.At,e.Kind,ISNULL(NULLIF(u.DisplayName,''),u.Username),e.Actor,e.Channel,e.Recipient,e.Content,e.Ok,e.Error
FROM dbo.CustomerOrderEvents e LEFT JOIN dbo.Users u ON u.Id=e.ActorUserId
WHERE e.CustomerId=@c AND e.OrderId=@o ORDER BY e.At,e.Id
""", ("@c", customerId), ("@o", orderId)))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                events.Add(new(DateTime.SpecifyKind(r.GetDateTime(0), DateTimeKind.Utc), r.GetString(1), S(r, 2), S(r, 3), S(r, 4), S(r, 5), S(r, 6), r.GetBoolean(7), S(r, 8)));
        var manualBy = new Dictionary<long, string>();
        await using (var cmd = Command(cn, "SELECT mp.Id,ISNULL(NULLIF(u.DisplayName,''),u.Username) FROM dbo.CustomerOrderManualPayments mp JOIN dbo.Users u ON u.Id=mp.CreatedBy WHERE mp.CustomerId=@c AND mp.OrderId=@o",
            ("@c", customerId), ("@o", orderId)))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) if (!r.IsDBNull(1)) manualBy[r.GetInt64(0)] = r.GetString(1);
        var sends = new List<OrderChatSend>();
        await using (var cmd = Command(cn, """
IF OBJECT_ID(N'dbo.ZaloOaOrderSends', N'U') IS NOT NULL
SELECT s.SentAt,CAST(0 AS bit),s.Result FROM dbo.ZaloOaOrderSends s JOIN dbo.CustomerOrders o ON o.Id=s.OrderId AND o.CustomerId=@c WHERE s.OrderId=@o;
IF OBJECT_ID(N'dbo.ZaloOaInvoiceSends', N'U') IS NOT NULL
SELECT s.SentAt,CAST(1 AS bit),s.Result FROM dbo.ZaloOaInvoiceSends s JOIN dbo.CustomerOrders o ON o.Id=s.OrderId AND o.CustomerId=@c WHERE s.OrderId=@o;
""", ("@c", customerId), ("@o", orderId)))
        await using (var r = await cmd.ExecuteReaderAsync())
            do
                while (await r.ReadAsync()) sends.Add(new(DateTime.SpecifyKind(r.GetDateTime(0), DateTimeKind.Utc), r.GetBoolean(1), S(r, 2)));
            while (await r.NextResultAsync());
        return new(createdBy, events, manualBy, sends);
    }

    public Task AddOrderEventAsync(TAPortal.Integrations.OrderEvent e) => TAPortal.Integrations.OrderEventLog.AddAsync(configuration["Database:ConnectionString"], e);

    public async Task<ManualPaymentResult> RecordManualPaymentAsync(Guid customerId, Guid orderId, ManualPayment p, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
SET XACT_ABORT ON;
BEGIN TRAN;
DECLARE @before decimal(18,0), @amountDue decimal(18,0), @status varchar(20);
SELECT @before=PaidAmount,@amountDue=Amount,@status=Status FROM dbo.CustomerOrders WITH (UPDLOCK,HOLDLOCK) WHERE CustomerId=@c AND Id=@o;
IF @status IS NULL BEGIN ROLLBACK; SELECT 'NOT_FOUND',NULL,CAST(0 AS decimal(18,0)),CAST(0 AS decimal(18,0)); RETURN; END
IF @status NOT IN ('DRAFT','AWAITING_PAYMENT','PARTIALLY_PAID','EXPIRED') BEGIN ROLLBACK; SELECT 'WRONG_STATE',@status,@before,@amountDue; RETURN; END
DECLARE @after decimal(18,0) = @before + @amount;
DECLARE @new varchar(20) = CASE WHEN @after>=@amountDue THEN 'PAID' ELSE 'PARTIALLY_PAID' END;
INSERT dbo.CustomerOrderManualPayments(CustomerId,OrderId,Amount,Method,Note,CreatedBy) VALUES(@c,@o,@amount,@method,@note,@actor);
UPDATE dbo.CustomerOrders SET PaidAmount=@after,Status=@new,AutoIssueInvoice=@issue,InvoiceIssueMode=CASE WHEN @issue=1 THEN ISNULL(@mode,InvoiceIssueMode) ELSE NULL END,
 InvoiceStatus=CASE WHEN @new='PAID' AND @issue=1 AND InvoiceStatus='NONE' THEN 'PENDING' ELSE InvoiceStatus END,
 PaidAt=CASE WHEN @new='PAID' AND PaidAt IS NULL THEN SYSUTCDATETIME() ELSE PaidAt END,
 LastError=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND Id=@o;
COMMIT;
SELECT 'OK',@new,@after,@amountDue;
""", ("@c", customerId), ("@o", orderId), ("@amount", p.Amount), ("@method", p.Method),
            ("@note", string.IsNullOrWhiteSpace(p.Note) ? null : p.Note.Trim().Length <= 500 ? p.Note.Trim() : p.Note.Trim()[..500]), ("@issue", p.IssueInvoice), ("@mode", p.InvoiceMode), ("@actor", actor));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetString(0), S(r, 1), r.GetDecimal(2), r.GetDecimal(3)) : new("NOT_FOUND");
    }

    public async Task<(Guid Id, string OrderNo)> CreateOrderAsync(Guid customerId, NewOrder order, Guid actor)
    {
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        // Order number DH-yyMMdd-NNNN, sequential per customer and day (UTC+7); the range lock serializes concurrent creates.
        var prefix = "DH" + DateTime.UtcNow.AddHours(7).ToString("yyMMdd") + "-";
        await using var next = Command(cn, tx, "SELECT ISNULL(MAX(CAST(RIGHT(OrderNo,4) AS int)),0)+1 FROM dbo.CustomerOrders WITH (UPDLOCK,HOLDLOCK) WHERE CustomerId=@c AND OrderNo LIKE @p",
            ("@c", customerId), ("@p", prefix + "%"));
        var orderNo = prefix + Convert.ToInt32(await next.ExecuteScalarAsync()).ToString("0000");
        await using var insert = Command(cn, tx, """
INSERT dbo.CustomerOrders(CustomerId,OrderNo,ContactId,BankAccountId,Description,Amount,Status,QrExpireMinutes,AutoIssueInvoice,InvoiceIssueMode,PricesIncludeTax,CreatedBy)
OUTPUT inserted.Id VALUES(@c,@no,@contact,@bank,@desc,@amount,'DRAFT',@expire,@invoice,@mode,@includesTax,@actor)
""", ("@c", customerId), ("@no", orderNo), ("@contact", order.ContactId), ("@bank", order.BankAccountId), ("@desc", order.Description), ("@amount", order.Amount),
            ("@expire", order.QrExpireMinutes), ("@invoice", order.AutoIssueInvoice), ("@mode", order.InvoiceIssueMode), ("@includesTax", order.PricesIncludeTax), ("@actor", actor));
        var id = (Guid)(await insert.ExecuteScalarAsync())!;
        await InsertLinesAsync(cn, tx, customerId, id, order.Lines);
        await tx.CommitAsync();
        return (id, orderNo);
    }

    public async Task<bool> UpdateDraftOrderAsync(Guid customerId, Guid id, NewOrder order, Guid actor)
    {
        await using var cn = await Open();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using var update = Command(cn, tx, """
UPDATE dbo.CustomerOrders SET ContactId=@contact,BankAccountId=@bank,Description=@desc,Amount=@amount,QrExpireMinutes=@expire,AutoIssueInvoice=@invoice,InvoiceIssueMode=@mode,
 PricesIncludeTax=@includesTax,LastError=NULL,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
WHERE CustomerId=@c AND Id=@id AND Status='DRAFT' AND PaidAmount=0 AND QrPayload IS NULL
""", ("@c", customerId), ("@id", id), ("@contact", order.ContactId), ("@bank", order.BankAccountId), ("@desc", order.Description), ("@amount", order.Amount),
            ("@expire", order.QrExpireMinutes), ("@invoice", order.AutoIssueInvoice), ("@mode", order.InvoiceIssueMode), ("@includesTax", order.PricesIncludeTax), ("@actor", actor));
        if (await update.ExecuteNonQueryAsync() == 0)
        {
            await tx.RollbackAsync();
            return false;
        }
        await using (var clear = Command(cn, tx, "DELETE FROM dbo.CustomerOrderLines WHERE OrderId=@o", ("@o", id)))
            await clear.ExecuteNonQueryAsync();
        await InsertLinesAsync(cn, tx, customerId, id, order.Lines);
        await tx.CommitAsync();
        return true;
    }

    private static async Task InsertLinesAsync(SqlConnection cn, SqlTransaction tx, Guid customerId, Guid id, IReadOnlyList<OrderLine> lines)
    {
        foreach (var l in lines)
        {
            // A product id is kept only when the product belongs to this company.
            await using var line = Command(cn, tx, l.ProductId is null
                ? "INSERT dbo.CustomerOrderLines(OrderId,LineNumber,ItemName,UnitName,Quantity,UnitPrice,TaxRateCode,AmountBeforeTax,TaxAmount) VALUES(@o,@n,@item,@unit,@qty,@price,@tax,@before,@taxAmount)"
                : "INSERT dbo.CustomerOrderLines(OrderId,LineNumber,ItemName,UnitName,Quantity,UnitPrice,TaxRateCode,AmountBeforeTax,TaxAmount,ProductId) VALUES(@o,@n,@item,@unit,@qty,@price,@tax,@before,@taxAmount,(SELECT Id FROM dbo.CustomerProducts WHERE Id=@product AND CustomerId=@c))",
                ("@c", customerId), ("@product", l.ProductId), ("@o", id), ("@n", l.LineNumber), ("@item", l.ItemName), ("@unit", l.UnitName), ("@qty", l.Quantity), ("@price", l.UnitPrice), ("@tax", l.TaxRateCode), ("@before", l.AmountBeforeTax), ("@taxAmount", l.TaxAmount));
            await line.ExecuteNonQueryAsync();
        }
    }

    public async Task UpdateOrderAsync(Guid customerId, Order o, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE o SET BankAccountId=@bank,Status=n.Status,QrType=@qrType,QrPayload=@payload,QrAccount=@qrAccount,BillId=@bill,QrExpireMinutes=@minutes,ExpiresAt=@expires,LastError=@error,
 InvoiceStatus=CASE WHEN n.Status='PAID' AND o.AutoIssueInvoice=1 AND o.InvoiceStatus='NONE' THEN 'PENDING' ELSE o.InvoiceStatus END,
 PaidAt=CASE WHEN n.Status='PAID' AND o.PaidAt IS NULL THEN SYSUTCDATETIME() ELSE o.PaidAt END,
 CancelledAt=CASE WHEN n.Status='CANCELLED' AND o.CancelledAt IS NULL THEN SYSUTCDATETIME() ELSE o.CancelledAt END,
 UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor
FROM dbo.CustomerOrders o
-- The payment processor may have counted money since the order was read: payment states follow the stored amount, and an
-- order that has received money is never cancelled here.
CROSS APPLY (SELECT CASE
  WHEN @status IN ('AWAITING_PAYMENT','PARTIALLY_PAID','PAID') THEN CASE WHEN o.PaidAmount>=o.Amount THEN 'PAID' WHEN o.PaidAmount>0 THEN 'PARTIALLY_PAID' ELSE 'AWAITING_PAYMENT' END
  WHEN @status='CANCELLED' AND o.PaidAmount>0 THEN o.Status
  ELSE @status END AS Status) n
WHERE o.CustomerId=@c AND o.Id=@id AND o.Status NOT IN ('EXPIRED_PAID','CANCELLED_PAID')
""", ("@c", customerId), ("@id", o.Id), ("@bank", o.BankAccountId), ("@status", o.Status), ("@qrType", o.QrType), ("@payload", o.QrPayload), ("@qrAccount", o.QrAccount),
            ("@bill", o.BillId), ("@minutes", o.QrExpireMinutes), ("@expires", o.ExpiresAt), ("@error", o.LastError), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task RecordPartnerPaidAsync(Guid customerId, Guid orderId, decimal partnerPaid)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "UPDATE dbo.CustomerOrders SET PartnerPaidAmount=@p,PartnerCheckedAt=SYSUTCDATETIME() WHERE CustomerId=@c AND Id=@id",
            ("@c", customerId), ("@id", orderId), ("@p", partnerPaid));
        await cmd.ExecuteNonQueryAsync();
    }

    // ---- settings -----------------------------------------------------------------------------------------
    public async Task<PaymentSettings> SettingsAsync(Guid customerId)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, "SELECT AutoIssueInvoiceDefault,DefaultQrExpireMinutes,PricesIncludeTaxDefault FROM dbo.CustomerPaymentSettings WHERE CustomerId=@c", ("@c", customerId));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetBoolean(0), r.GetInt32(1), r.GetBoolean(2)) : PaymentSettings.Default;
    }

    public async Task SaveSettingsAsync(Guid customerId, PaymentSettings s, Guid actor)
    {
        await using var cn = await Open();
        await using var cmd = Command(cn, """
UPDATE dbo.CustomerPaymentSettings SET AutoIssueInvoiceDefault=@auto,DefaultQrExpireMinutes=@expire,PricesIncludeTaxDefault=@includesTax,UpdatedAt=SYSUTCDATETIME(),UpdatedBy=@actor WHERE CustomerId=@c;
IF @@ROWCOUNT=0 INSERT dbo.CustomerPaymentSettings(CustomerId,AutoIssueInvoiceDefault,DefaultQrExpireMinutes,PricesIncludeTaxDefault,UpdatedBy) VALUES(@c,@auto,@expire,@includesTax,@actor);
""", ("@c", customerId), ("@auto", s.AutoIssueInvoiceDefault), ("@expire", s.DefaultQrExpireMinutes), ("@includesTax", s.PricesIncludeTaxDefault), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
    }
}
