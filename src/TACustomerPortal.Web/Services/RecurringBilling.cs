using TACustomerPortal.Web.Models;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Services;

/// <summary>One plan on the "Thu định kỳ" page for a month: its buyer, the month's run and order, and what the buyer still owes.</summary>
/// <param name="Debts">The buyer's other unpaid orders (any month, not this month's order).</param>
public sealed record RecurringRow(RecurringPlan Plan, Contact Contact, RecurringRun? Run, Order? Order, string? OrderStatus, IReadOnlyList<Order> Debts)
{
    public decimal Debt => Debts.Sum(o => o.Remaining);
    /// <summary>This month's order, unless it was cancelled (then a new one can be made).</summary>
    public Order? Current => Order is { Status: not Services.OrderStatus.Cancelled } ? Order : null;
    /// <summary>The order has a QR the buyer can still pay.</summary>
    public bool CanSend => Current is { QrPayload: not null } && OrderStatus is Services.OrderStatus.Awaiting or Services.OrderStatus.Partial;
    public bool CanMakeQr => Plan.IsActive && Contact.IsActive && (Current is null || Current is { QrPayload: null, Status: Services.OrderStatus.Draft });
}

/// <summary>The month's table ("Tháng"), buyers still owing money ("Công nợ") and paused plans ("Tạm ngưng").</summary>
public sealed record RecurringBoard(int Period, IReadOnlyList<RecurringRow> Month, IReadOnlyList<RecurringRow> Debtors, IReadOnlyList<RecurringRow> Paused);

/// <summary>What one bulk action did: how many rows it changed and why the others were skipped.</summary>
public sealed record RecurringOutcome(int Done, IReadOnlyList<string> Problems);

/// <summary>
/// "Thu định kỳ" actions (operator 2026-12-02): the month's orders and QRs are made with the existing order and QR steps
/// (one order per buyer and month, its description from the plan with the month filled in), and sent with the existing
/// "Gửi QR qua Zalo". Nothing is made or sent without the seller pressing the button.
/// </summary>
public sealed class RecurringBilling(IRecurringStore recurring, IPaymentStore store, OrderPayments payments, IOrderInvoiceStore invoices, TimeProvider clock,
    IServiceProvider services, ILogger<RecurringBilling> logger)
{
    public const int MaxRows = 200;

    public async Task<RecurringBoard> BoardAsync(Guid customerId, int period)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var plans = await recurring.PlansAsync(customerId);
        var contacts = (await store.ContactsAsync(customerId)).ToDictionary(c => c.Id);
        var runs = (await recurring.RunsAsync(customerId, period)).ToDictionary(r => r.PlanId);
        var orders = (await store.OrdersAsync(customerId)).ToList();
        var byId = orders.ToDictionary(o => o.Id);
        var debts = orders.Where(o => o.ContactId is not null && CollectionMath.IsDebt(o, now)).ToLookup(o => o.ContactId!.Value);
        List<RecurringRow> month = [], debtors = [], paused = [];
        foreach (var plan in plans)
        {
            var contact = contacts.TryGetValue(plan.ContactId, out var c) ? c
                : new Contact(plan.ContactId, "", "Khách hàng đã xóa", null, null, null, null, null, null, false);
            var run = runs.GetValueOrDefault(plan.Id);
            var order = run?.OrderId is Guid id ? byId.GetValueOrDefault(id) : null;
            var row = new RecurringRow(plan, contact, run, order, order is null ? null : OrderMath.EffectiveStatus(order, now),
                debts[plan.ContactId].Where(o => o.Id != order?.Id).OrderBy(o => o.CreatedAt).ToList());
            if (!plan.IsActive || !contact.IsActive) paused.Add(row);
            else if (row.Current is not null || run?.BillDespiteDebt == true || row.Debts.Count == 0) month.Add(row);
            else debtors.Add(row);
        }
        static List<RecurringRow> Sort(List<RecurringRow> rows) =>
            [.. rows.OrderBy(r => r.Plan.SendDay).ThenBy(r => r.Contact.Name, StringComparer.CurrentCulture)];
        return new(period, Sort(month), Sort(debtors), Sort(paused));
    }

    /// <summary>
    /// Makes the month's order and QR for each chosen plan: an order already made for the month is kept (only a draft without
    /// QR gets its QR now); a cancelled one is replaced. The receiving account is the company's default one.
    /// </summary>
    public async Task<RecurringOutcome> MakeQrsAsync(Guid customerId, IReadOnlyList<Guid> planIds, int period, int qrExpireMinutes, Guid actor)
    {
        var problems = new List<string>();
        if (await store.MerchantIdAsync(customerId) is not long merchantId) return new(0, ["Doanh nghiệp chưa được kích hoạt dịch vụ thanh toán."]);
        var banks = (await store.BankAccountsAsync(customerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        if ((banks.FirstOrDefault(b => b.IsDefault) ?? banks.FirstOrDefault()) is not { } bank) return new(0, ["Chưa có tài khoản nhận tiền đang hoạt động."]);
        var settings = await store.SettingsAsync(customerId);
        var invoiceMode = (await invoices.SettingsAsync(customerId)).Mode;
        var board = await BoardAsync(customerId, period);
        var rows = board.Month.Concat(board.Debtors).Concat(board.Paused).ToDictionary(r => r.Plan.Id);
        var done = 0;
        foreach (var planId in planIds.Distinct().Take(MaxRows))
        {
            if (!rows.TryGetValue(planId, out var row)) continue;
            var name = row.Contact.Name;
            if (!row.Plan.IsActive || !row.Contact.IsActive) { problems.Add($"{name}: kế hoạch đang tạm ngưng hoặc khách hàng đã ngừng sử dụng."); continue; }
            if (board.Debtors.Contains(row)) { problems.Add($"{name}: khách còn nợ, đang ở thẻ Công nợ. Bấm \"Chỉ thu tháng này\" trước nếu vẫn muốn thu tháng {RecurringMath.Label(period)}."); continue; }
            if (!row.CanMakeQr) { problems.Add($"{name}: đã có đơn {row.Current?.OrderNo} tháng {RecurringMath.Label(period)}."); continue; }
            var order = row.Current;
            if (order is null)
            {
                var run = await recurring.EnsureRunAsync(customerId, planId, period);
                var content = RecurringMath.Content(row.Plan.Content, period);
                var auto = settings.AutoIssueInvoiceDefault;
                var mode = OrderInvoiceChoice.Of(auto, null, invoiceMode);
                var created = await store.CreateOrderAsync(customerId, new NewOrder(row.Contact.Id, bank.Id, content, qrExpireMinutes, auto,
                    [OrderMath.LineWithTax(1, content, null, 1, row.Plan.Amount, row.Plan.TaxRateCode)], PricesIncludeTax: true, InvoiceIssueMode: auto ? mode : null), actor);
                order = await store.OrderAsync(customerId, created.Id);
                if (order is null) { problems.Add($"{name}: không đọc lại được đơn vừa tạo."); continue; }
                // Two clicks at once: only one order stays linked to the month; the other draft is cancelled.
                if (!await recurring.AttachOrderAsync(customerId, run.Id, run.OrderId, order.Id, actor))
                {
                    await payments.CancelAsync(customerId, merchantId, order, actor);
                    problems.Add($"{name}: đơn tháng {RecurringMath.Label(period)} vừa được tạo ở nơi khác.");
                    continue;
                }
            }
            var result = await payments.IssueQrAsync(customerId, merchantId, order, bank, actor);
            if (result.Error is not null) problems.Add($"{name}: đã lưu đơn {order.OrderNo} nhưng chưa tạo được QR ({result.Error}).");
            else done++;
        }
        return new(done, problems);
    }

    /// <summary>Sends the month's QR of each chosen plan to the buyer's Zalo and records the result on the month's row.</summary>
    public async Task<RecurringOutcome> SendZaloAsync(Guid customerId, IReadOnlyList<Guid> planIds, int period, Guid actor, CancellationToken ct)
    {
        if (services.GetService<ZaloOaChat>() is not { } chat) return new(0, ["Chưa bật gửi tin qua Zalo."]);
        var board = await BoardAsync(customerId, period);
        var rows = board.Month.Concat(board.Debtors).Concat(board.Paused).ToDictionary(r => r.Plan.Id);
        var problems = new List<string>();
        var done = 0;
        foreach (var planId in planIds.Distinct().Take(MaxRows))
        {
            if (!rows.TryGetValue(planId, out var row)) continue;
            if (!row.CanSend || row.Run is not { } run || row.Current is not { } order) { problems.Add($"{row.Contact.Name}: chưa có mã QR đang chờ thanh toán tháng {RecurringMath.Label(period)}."); continue; }
            string? error;
            try
            {
                error = await chat.SendOrderQrAsync(customerId, order.Id, [row.Contact.Zalo, row.Contact.Phone], QrPicture.Version(order.QrPayload, row.OrderStatus!), ct, actor, "Thu định kỳ");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Recurring Zalo send failed for an order.");
                error = "Không gửi được qua Zalo. Vui lòng thử lại.";
            }
            await recurring.RecordSendAsync(customerId, run.Id, error, clock.GetUtcNow().UtcDateTime, actor);
            if (error is null) done++;
            else problems.Add($"{row.Contact.Name}: {error}");
        }
        return new(done, problems);
    }

    /// <summary>Whether each buyer can get a QR in Zalo now (Off when Zalo is not set up); read only for tables up to <see cref="MaxRows"/>.</summary>
    public async Task<IReadOnlyDictionary<Guid, ZaloOaBuyer>> ZaloAsync(IReadOnlyList<RecurringRow> rows, CancellationToken ct)
    {
        var result = new Dictionary<Guid, ZaloOaBuyer>();
        if (services.GetService<ZaloOaChat>() is not { } chat || rows.Count > MaxRows) return result;
        try
        {
            foreach (var row in rows) result[row.Plan.Id] = await chat.BuyerAsync([row.Contact.Zalo, row.Contact.Phone], ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Recurring page: the buyers' Zalo state could not be read.");
            result.Clear();
        }
        return result;
    }
}
