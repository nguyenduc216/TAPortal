using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations;
using TAPortal.Integrations.Notifications;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Controllers;

// Orders with a payment QR. Everyone in the company sees every order (operator decision); creating, re-issuing a QR and
// cancelling need OWNER/ADMIN. Saving and the QR are two steps (operator 2026-11-29): an order is saved as a draft that can
// still be edited, and "Tạo QR" on its page fixes the amount, since the QR carries it.
public sealed class OrdersController(ICurrentCustomerContext customer, IPaymentStore store, ITingeeApi tingee, OrderPayments payments, IProductStore products, TimeProvider clock)
    : CustomerAreaController(customer)
{
    public const int MaxLines = 50;

    public async Task<IActionResult> Index(string? status)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var now = clock.GetUtcNow().UtcDateTime;
        var all = (await store.OrdersAsync(m.CustomerId)).Select(o => o with { Status = OrderMath.EffectiveStatus(o, now) }).ToList();
        var cards = OrderSummary.Cards(all);
        var orders = string.IsNullOrEmpty(status) ? all : all.Where(o => OrderSummary.Matches(o, status)).ToList();
        return View(new OrdersVm(m, CanManage(m), await store.MerchantIdAsync(m.CustomerId) is not null, status, orders, now, cards));
    }

    [HttpGet]
    public async Task<IActionResult> Create(Guid? contactId, [FromServices] IOrderInvoiceStore invoices)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanSell(m)) return Forbid();
        var settings = await store.SettingsAsync(m.CustomerId);
        var banks = (await store.BankAccountsAsync(m.CustomerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        var input = new OrderInput { PricesIncludeTax = settings.PricesIncludeTaxDefault, ContactId = contactId, BankAccountId = banks.FirstOrDefault(b => b.IsDefault)?.Id ?? banks.FirstOrDefault()?.Id, QrExpireMinutes = settings.DefaultQrExpireMinutes, AutoIssueInvoice = settings.AutoIssueInvoiceDefault };
        input.InvoiceMode = OrderInvoiceChoice.Of(input.AutoIssueInvoice, null, (await invoices.SettingsAsync(m.CustomerId)).Mode);
        return await CreateView(m, input);
    }

    /// <summary>Saves the order as a draft, without a QR: the QR is its own step on the order's page ("Tạo QR").</summary>
    [HttpPost]
    public async Task<IActionResult> Create(OrderInput input)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanSell(m)) return Forbid();
        if (await ReadOrderAsync(m, input) is not { } order)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return await CreateView(m, input);
        }
        var created = await store.CreateOrderAsync(m.CustomerId, order.Order, Actor);
        // Prices the user chose to keep for this customer (asked on save when a product's price differs from the usual one).
        if (input.ContactId is Guid buyer && order.Remember.Count > 0) await products.SaveBuyerPricesAsync(m.CustomerId, buyer, order.Remember, Actor);
        Flash($"Đã lưu đơn {created.OrderNo}. Kiểm tra lại rồi bấm \"Tạo QR\" để gửi khách thanh toán; trước khi tạo QR vẫn sửa được đơn.");
        return RedirectToAction(nameof(Details), new { id = created.Id });
    }

    /// <summary>A draft (no QR, no money yet) can be edited; once the QR exists the amount is fixed.</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, [FromServices] IPaymentCollectionStore collections, [FromServices] IOrderInvoiceStore invoices)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanSell(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        if (await NotEditable(m, order, collections) is string reason)
        {
            Flash(reason, error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var includes = order.TypedIncludingTax;
        var input = new OrderInput
        {
            ContactId = order.ContactId, BankAccountId = order.BankAccountId, Description = order.Description, QrExpireMinutes = order.QrExpireMinutes,
            AutoIssueInvoice = order.AutoIssueInvoice, PricesIncludeTax = includes,
            InvoiceMode = OrderInvoiceChoice.Of(order.AutoIssueInvoice, order.InvoiceIssueMode, (await invoices.SettingsAsync(m.CustomerId)).Mode),
            Lines = order.Lines.Select(l => new OrderLineInput
            {
                ItemName = l.ItemName, UnitName = l.UnitName, Quantity = l.Quantity, TaxRate = l.TaxRateCode, ProductId = l.ProductId,
                // Including VAT the customer pays qty × price exactly (OrderMath.LineWithTax), so the typed price is total / qty.
                UnitPrice = includes && l.Quantity > 0 ? Math.Round(l.Total / l.Quantity, 0, MidpointRounding.AwayFromZero) : l.UnitPrice
            }).ToList()
        };
        return await CreateView(m, input, order);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, OrderInput input, [FromServices] IPaymentCollectionStore collections, [FromServices] OrderInvoicer invoicer)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanSell(m)) return Forbid();
        var current = await store.OrderAsync(m.CustomerId, id);
        if (current is null) return NotFound();
        if (await NotEditable(m, current, collections) is string reason)
        {
            Flash(reason, error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        if (await ReadOrderAsync(m, input) is not { } order)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return await CreateView(m, input, current);
        }
        if (!await store.UpdateDraftOrderAsync(m.CustomerId, id, order.Order, Actor))
        {
            Flash($"Đơn {current.OrderNo} đã có mã QR hoặc đã nhận tiền nên không sửa được nữa.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        if (input.ContactId is Guid buyer && order.Remember.Count > 0) await products.SaveBuyerPricesAsync(m.CustomerId, buyer, order.Remember, Actor);
        // The buyer may already have the link of the preview draft: it follows the edited order.
        var draft = PayInvoiceView.IsPreview(current) ? await invoicer.PreviewDraftAsync(m.CustomerId, id, HttpContext.RequestAborted) : null;
        var stale = draft is not null && draft.Status != OrderInvoiceStatus.Draft;
        Flash($"Đã lưu thay đổi đơn {current.OrderNo}." + (draft is null ? "" : stale ? " Hóa đơn nháp chưa cập nhật theo đơn mới, bấm Xuất hóa đơn nháp để thử lại. " + draft.Message : " Hóa đơn nháp đã cập nhật theo."), error: stale);
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<string?> NotEditable(CustomerMembership m, Order order, IPaymentCollectionStore collections)
    {
        if (!order.IsEditable) return $"Đơn {order.OrderNo} đã có mã QR hoặc đã nhận tiền nên không sửa được nữa. Có thể hủy đơn và tạo đơn mới.";
        if ((await collections.OpenCollectionsByOrderAsync(m.CustomerId)).TryGetValue(order.Id, out var inside))
            return $"Đơn {order.OrderNo} đang nằm trong phiếu thu {inside.CollectionNo}; hủy phiếu thu trước khi sửa đơn.";
        return null;
    }

    /// <summary>Checks the posted order (customer, receiving account, lines) and builds it; null when the form has errors.</summary>
    private async Task<(NewOrder Order, Dictionary<Guid, decimal> Remember)?> ReadOrderAsync(CustomerMembership m, OrderInput input)
    {
        input.QrExpireMinutes = QrLifetime.Apply(ModelState, nameof(input.QrExpireMinutes), input.QrExpireMinutes, input.QrExpireDays, input.QrExpireHours, input.QrExpireMins);
        if (await store.MerchantIdAsync(m.CustomerId) is null) ModelState.AddModelError(string.Empty, "Doanh nghiệp chưa được kích hoạt dịch vụ thanh toán.");
        var bank = input.BankAccountId is Guid bankId ? await store.BankAccountAsync(m.CustomerId, bankId) : null;
        if (bank is null || !bank.IsActive || bank.ReceiveAccount is null) ModelState.AddModelError(nameof(input.BankAccountId), "Vui lòng chọn tài khoản nhận tiền đang hoạt động.");
        if (input.ContactId is Guid contactId && await store.ContactAsync(m.CustomerId, contactId) is not { IsActive: true })
            ModelState.AddModelError(nameof(input.ContactId), "Khách hàng không tồn tại hoặc đã ngừng sử dụng.");
        var catalog = (await products.ProductsAsync(m.CustomerId)).ToDictionary(p => p.Id);
        var (lines, remember, typed) = ReadLines(input, catalog);
        if (!ModelState.IsValid || bank is null) return null;
        lines = await LinkProductsAsync(m, lines, typed, input.PricesIncludeTax, catalog.Values);
        // Xuất hóa đơn / xuất hóa đơn nháp / không xuất (operator 2026-12-01); an older form only ticks AutoIssueInvoice.
        string? invoiceMode = null;
        if (InvoiceIssueModes.IsValid(input.InvoiceMode))
        {
            input.AutoIssueInvoice = input.InvoiceMode != InvoiceIssueModes.None;
            invoiceMode = input.AutoIssueInvoice ? input.InvoiceMode : null;
        }
        return (new NewOrder(input.ContactId, bank.Id, string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(), input.QrExpireMinutes,
            input.AutoIssueInvoice, lines, input.PricesIncludeTax, invoiceMode), remember);
    }

    public async Task<IActionResult> Details(Guid id, [FromServices] IOrderInvoiceStore invoices, [FromServices] IOrderPageStore pages, [FromServices] IPaymentCollectionStore collections)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        order = await payments.EnsureLiveQrAsync(m.CustomerId, order, Actor);
        var now = clock.GetUtcNow().UtcDateTime;
        var status = OrderMath.EffectiveStatus(order, now);
        var bank = order.BankAccountId is Guid b ? await store.BankAccountAsync(m.CustomerId, b) : null;
        var contact = order.ContactId is Guid c ? await store.ContactAsync(m.CustomerId, c) : null;
        var qr = order.QrPayload is not null && status is OrderStatus.Awaiting or OrderStatus.Partial ? QrImage.Svg(order.QrPayload) : null;
        var banks = (await store.BankAccountsAsync(m.CustomerId)).Where(x => x.IsActive && x.ReceiveAccount is not null).ToList();
        // The public payment page (/pay/{token}) the customer's own customer scans; the token is created the first time.
        var token = await pages.TokenAsync(m.CustomerId, order.Id);
        // ?v= follows the QR (operator 2026-12-01): a new QR gives a new link, so Zalo shows the new picture, not its cached one.
        // Operator 2026-12-02: links sent to buyers always use app.hoadontudong.vn (PublicPayLinks), whichever address the seller is on.
        var payUrl = token is null ? null : PublicPayLinks.Url(HttpContext.RequestServices.GetService<IConfiguration>(), Url.Action("Index", "Pay", new { token, v = QrPicture.Version(order.QrPayload, status) }));
        var invoiceSettings = await invoices.SettingsAsync(m.CustomerId);
        if (qr is not null)
        {
            var zaloBuyer = await ZaloBuyerAsync(contact);
            ViewData["ZaloBuyer"] = zaloBuyer;
            // Operator 2026-12-05: a buyer the OA cannot chat with may still get the ZNS "Yêu cầu chuyển khoản".
            // Operator 2026-12-10 "Chỉ gửi qua ZNS": with it on, the ZNS goes first even when the OA could chat.
            if (zaloBuyer.State is not (ZaloOaBuyerState.Open or ZaloOaBuyerState.Off) || zaloBuyer.State == ZaloOaBuyerState.Open && await ZaloZnsOnlyAsync(m.CustomerId))
                ViewData["ZaloZnsPhone"] = await ZaloZnsPhoneAsync(m.CustomerId, order.Id);
        }
        var activity = await store.OrderActivityAsync(m.CustomerId, order.Id);
        // Operator 2026-12-02: the order's history (who, when, messages sent to the buyer and their text), folded on the page.
        var historyData = await store.OrderHistoryAsync(m.CustomerId, order.Id);
        ViewData["History"] = OrderHistory.Build(order, activity, historyData);
        // Operator 2026-12-07: "Gửi QR qua Zalo" turns green once the current QR has been sent; pressing it again sends again.
        ViewData["ZaloSentAt"] = OrderHistory.ZaloQrSentAt(historyData);
        // Operator 2026-12-04: the sale page buyer's invoice choice, shown with the order's e-invoice line.
        ViewData["BuyerInvoiceChoice"] = historyData.Events.LastOrDefault(e => e.Kind is OrderEventKinds.BuyerNoInvoice or OrderEventKinds.BuyerWantsInvoice)?.Content;
        return View(new OrderDetailsVm(m, CanManage(m), order, status, bank, contact, qr, now, banks, invoiceSettings.IsReady,
            payUrl, await pages.InvoiceBuyerAsync(m.CustomerId, order.Id),
            (await collections.OpenCollectionsByOrderAsync(m.CustomerId)).TryGetValue(order.Id, out var inside) ? inside : null,
            invoiceSettings.Info.Name, activity, invoiceSettings.SendEmail, invoiceSettings.Mode,
            InvoiceSignsDrafts: !invoiceSettings.Info.ViaPartner));
    }

    /// <summary>Whether the buyer can get the QR in Zalo now (operator 2026-12-02); Off when it cannot be read.</summary>
    private async Task<ZaloOaBuyer> ZaloBuyerAsync(Contact? contact)
    {
        try
        {
            return HttpContext.RequestServices.GetService<ZaloOaChat>() is { } chat
                ? await chat.BuyerAsync([contact?.Zalo, contact?.Phone], HttpContext.RequestAborted) : new(ZaloOaBuyerState.Off);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HttpContext.RequestServices.GetService<ILogger<OrdersController>>()?.LogWarning(ex, "Order page: the buyer's Zalo state could not be read.");
            return new(ZaloOaBuyerState.Off);
        }
    }

    private async Task<bool> ZaloZnsOnlyAsync(Guid customerId)
    {
        try
        {
            return HttpContext.RequestServices.GetService<ZaloOaChat>() is { } chat && await chat.ZnsOnlyAsync(customerId, HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HttpContext.RequestServices.GetService<ILogger<OrdersController>>()?.LogWarning(ex, "Order page: the ZNS-only setting could not be read.");
            return false;
        }
    }

    private async Task<string?> ZaloZnsPhoneAsync(Guid customerId, Guid orderId)
    {
        try
        {
            return HttpContext.RequestServices.GetService<ZaloOaChat>() is { } chat ? await chat.TransferZnsPhoneAsync(customerId, orderId, HttpContext.RequestAborted) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HttpContext.RequestServices.GetService<ILogger<OrdersController>>()?.LogWarning(ex, "Order page: the ZNS transfer request state could not be read.");
            return null;
        }
    }

    /// <summary>"Gửi QR qua Zalo" (operator 2026-12-02): the order's QR picture goes to the buyer's Zalo chat through the OA.</summary>
    [HttpPost]
    public async Task<IActionResult> SendZalo(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        if (order.QrPayload is null || status is not (OrderStatus.Awaiting or OrderStatus.Partial))
        {
            Flash("Đơn không còn mã QR đang chờ thanh toán.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var contact = order.ContactId is Guid c ? await store.ContactAsync(m.CustomerId, c) : null;
        string? error;
        string? znsPhone = null;
        var fellBack = false;
        try
        {
            ZaloOaBuyerState? state = null;
            if (HttpContext.RequestServices.GetService<ZaloOaChat>() is not { } chat) error = "Chưa bật Zalo OA.";
            // Operator 2026-12-05: the OA cannot chat with this buyer, so the ZNS "Yêu cầu chuyển khoản" goes instead when it applies.
            // Operator 2026-12-10 "Chỉ gửi qua ZNS" (default on): the ZNS goes first anyway; the chat only when the ZNS failed.
            else if (((state = (await chat.BuyerAsync([contact?.Zalo, contact?.Phone], HttpContext.RequestAborted)).State) is not (ZaloOaBuyerState.Open or ZaloOaBuyerState.Off)
                    || state == ZaloOaBuyerState.Open && await chat.ZnsOnlyAsync(m.CustomerId, HttpContext.RequestAborted))
                && (znsPhone = await chat.TransferZnsPhoneAsync(m.CustomerId, order.Id, HttpContext.RequestAborted)) is not null)
            {
                error = await chat.SendOrderTransferZnsAsync(m.CustomerId, order.Id, HttpContext.RequestAborted, Actor);
                if (error is not null && state == ZaloOaBuyerState.Open
                    && await chat.SendOrderQrAsync(m.CustomerId, order.Id, [contact?.Zalo, contact?.Phone], QrPicture.Version(order.QrPayload, status), HttpContext.RequestAborted, Actor, tryZns: false) is null)
                {
                    error = null;
                    fellBack = true;
                }
            }
            else error = await chat.SendOrderQrAsync(m.CustomerId, order.Id, [contact?.Zalo, contact?.Phone], QrPicture.Version(order.QrPayload, status), HttpContext.RequestAborted, Actor);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HttpContext.RequestServices.GetService<ILogger<OrdersController>>()?.LogWarning(ex, "SendZalo failed for an order.");
            error = "Không gửi được qua Zalo. Vui lòng thử lại.";
        }
        Flash(error ?? (fellBack ? $"Tin ZNS không gửi được, đã gửi ảnh mã QR đơn {order.OrderNo} qua tin nhắn Zalo OA thay thế."
            : znsPhone is not null ? $"Đã gửi tin ZNS \"Yêu cầu chuyển khoản\" đơn {order.OrderNo} tới Zalo số {znsPhone}." : $"Đã gửi ảnh mã QR đơn {order.OrderNo} vào Zalo của khách."), error: error is not null);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Prices agreed with one customer, by product id: the order form offers them instead of the catalogue price.</summary>
    [HttpGet]
    public async Task<IActionResult> BuyerPrices(Guid contactId)
    {
        if (await Current() is not { } m) return Unauthorized();
        if (await store.ContactAsync(m.CustomerId, contactId) is null) return NotFound();
        return Json((await products.BuyerPricesAsync(m.CustomerId, contactId)).ToDictionary(p => p.Key.ToString(), p => p.Value));
    }

    /// <summary>Lightweight status for the details page to poll while the QR is open.</summary>
    [HttpGet]
    public async Task<IActionResult> Status(Guid id)
    {
        if (await Current() is not { } m) return Unauthorized();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        return Json(new { status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime), paid = order.PaidAmount, amount = order.Amount });
    }

    [HttpPost]
    public async Task<IActionResult> Refresh(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        if (await store.MerchantIdAsync(m.CustomerId) is not long merchantId) return NotFound();
        var result = await payments.RefreshAsync(m.CustomerId, merchantId, order, Actor);
        Flash(result.Error ?? result.Note ?? (result.Order.PartnerDiffers
            ? $"Lệch đối soát: hệ thống đã ghi nhận {PaymentText.Money(result.Order.PaidAmount)}, dịch vụ thanh toán báo {PaymentText.Money(result.Order.PartnerPaidAmount ?? 0)}. Giao dịch sẽ được ghi nhận khi ngân hàng gửi thông báo, hoặc được xử lý tại Đối soát giao dịch."
            : $"Khớp đối soát — đã nhận {PaymentText.Money(result.Order.PaidAmount)}."), error: result.Error is not null);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Issues a new QR for the amount still due: for a draft or expired order, or to replace an open order's QR with a new
    /// lifetime (operator request 2026-11-11). The lifetime (days/hours/minutes, counted from now) defaults to the order's
    /// current one; bankAccountId switches the receiving account. The previous QR is closed once the new one exists.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> IssueQr(Guid id, Guid? bankAccountId, int? qrExpireDays, int? qrExpireHours, int? qrExpireMins)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanSell(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        var now = clock.GetUtcNow().UtcDateTime;
        var status = OrderMath.EffectiveStatus(order, now);
        if (!OrderMath.CanReissueQr(status) || order.Remaining <= 0)
        {
            Flash("Chỉ tạo QR cho đơn đang mở hoặc đã hết hạn và còn tiền phải thu.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        ModelState.Clear();
        var minutes = QrLifetime.Apply(ModelState, nameof(OrderInput.QrExpireMinutes), order.QrExpireMinutes, qrExpireDays, qrExpireHours, qrExpireMins);
        if (!ModelState.IsValid || qrExpireDays is < 0 or > 30 || qrExpireHours is < 0 or > 23 || qrExpireMins is < 0 or > 59)
        {
            Flash(QrLifetime.RangeMessage + " Số giờ từ 0 đến 23, số phút từ 0 đến 59.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var chosen = bankAccountId ?? order.BankAccountId;
        var bank = chosen is Guid b ? await store.BankAccountAsync(m.CustomerId, b) : null;
        if (bank is null || !bank.IsActive || bank.ReceiveAccount is null || await store.MerchantIdAsync(m.CustomerId) is not long merchantId)
        {
            Flash("Tài khoản nhận tiền không còn hoạt động. Vui lòng chọn tài khoản khác.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var replacing = status is OrderStatus.Awaiting or OrderStatus.Partial;
        var result = await payments.ReplaceQrAsync(m.CustomerId, merchantId, order with { Status = status, BankAccountId = bank.Id }, bank, minutes, Actor);
        Flash(result.Error ?? $"Đã tạo QR mới cho số tiền còn lại {PaymentText.Money(order.Remaining)}, hiệu lực đến {PaymentText.VietnamTime(result.Order.ExpiresAt)}."
            + (replacing ? " Mã QR cũ đã được thay; link QR cho khách hàng giữ nguyên." : "") + (result.Note is null ? "" : " " + result.Note), error: result.Error is not null);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Issues the e-invoice of a fully paid order now: an order paid before automatic invoices were on, one without automatic
    /// invoicing, or one whose automatic attempt failed. The invoice code stays the same, so it can never be issued twice.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> IssueInvoice(Guid id, [FromServices] OrderInvoicer invoicer)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Paid || order.InvoiceStatus == OrderInvoiceStatus.Issued)
        {
            Flash("Chỉ xuất hóa đơn cho đơn đã thanh toán đủ và chưa có hóa đơn.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        // A draft is signed and issued as it is (operator 2026-12-01): EasyInvoice signs the unsigned invoice with the same key.
        var fromDraft = order.InvoiceStatus == OrderInvoiceStatus.Draft;
        var result = await invoicer.IssueAsync(m.CustomerId, id, manual: true, HttpContext.RequestAborted, fromDraft ? InvoiceIssueModes.Signed : null);
        var issuedOk = fromDraft ? result.Status == OrderInvoiceStatus.Issued : result.Status is OrderInvoiceStatus.Issued or OrderInvoiceStatus.Draft;
        await store.AddOrderEventAsync(new TAPortal.Integrations.OrderEvent(m.CustomerId, id, TAPortal.Integrations.OrderEventKinds.InvoiceRequested, Actor,
            Content: fromDraft ? "Ký và xuất hóa đơn từ bản nháp" : "Bấm xuất hóa đơn", Ok: issuedOk, Error: issuedOk ? null : result.Message));
        Flash(result.Message, error: fromDraft ? result.Status != OrderInvoiceStatus.Issued : result.Status is not (OrderInvoiceStatus.Issued or OrderInvoiceStatus.Draft));
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// "Xuất hóa đơn nháp" (operator 2026-12-29): an unsigned draft of an order not invoiced yet, to send its link to the buyer.
    /// Nothing is signed or sent to the tax authority, and no message goes to the buyer.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> PreviewInvoiceDraft(Guid id, [FromServices] OrderInvoicer invoicer, [FromServices] IOrderPageStore pages)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (await store.OrderAsync(m.CustomerId, id) is null) return NotFound();
        var result = await invoicer.PreviewDraftAsync(m.CustomerId, id, HttpContext.RequestAborted);
        var ok = result.Status == OrderInvoiceStatus.Draft;
        await store.AddOrderEventAsync(new OrderEvent(m.CustomerId, id, ok ? OrderEventKinds.InvoiceDraft : OrderEventKinds.InvoiceRequested, Actor,
            Content: ok ? "Hóa đơn nháp cho khách xem trước (chưa ký)" : "Bấm xuất hóa đơn nháp", Ok: ok, Error: ok ? null : result.Message));
        // The button opens a new tab: the draft on its own page, or the order with the reason.
        if (ok && await pages.TokenAsync(m.CustomerId, id) is string token)
            return Redirect(Url.Action("Index", "Pay", new { token }) + "#invoice");
        Flash(result.Message, error: !ok);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Deletes the order's invoice draft on SoftDreams EasyInvoice, after the user confirmed it (operator 2026-12-01).</summary>
    [HttpPost]
    public async Task<IActionResult> RemoveInvoiceDraft(Guid id, [FromServices] OrderInvoicer invoicer)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        if (order.InvoiceStatus != OrderInvoiceStatus.Draft || order.InvoiceCode is not string code)
        {
            Flash("Đơn không có hóa đơn nháp để hủy.", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var result = await invoicer.RemoveDraftAsync(m.CustomerId, id, order.OrderNo, code, HttpContext.RequestAborted, PayInvoiceView.IsPreview(order));
        Flash(result.Message, error: result.Status != OrderInvoiceStatus.None);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>PDF of the issued invoice, opened in the browser.</summary>
    [HttpGet]
    public async Task<IActionResult> InvoicePdf(Guid id)
    {
        if (await Current() is not { } m) return SelectCustomer();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null || order.InvoiceStatus is not (OrderInvoiceStatus.Issued or OrderInvoiceStatus.Draft) || order.InvoiceCode is not string code) return NotFound();
        var result = await InvoicePdfs.FetchAsync(HttpContext.RequestServices, store, m.CustomerId, code, HttpContext.RequestAborted);
        if (result.Pdf is { } pdf) return File(pdf, "application/pdf");
        Flash("Chưa tải được hóa đơn. " + result.Error, error: true);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// "Hoàn thành đơn hàng" (operator 2026-12-01): the buyer paid outside the QR (cash or a transfer the QR did not catch).
    /// Staff enter the amount, how it was paid and whether to issue the e-invoice; the order's payment, matching and invoice
    /// steps follow the amount against the order total. Ticked + paid in full + invoicing set up: the invoice is issued now.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Complete(Guid id, CompleteOrderInput input, [FromServices] OrderInvoicer invoicer, [FromServices] IOrderInvoiceStore invoices,
        [FromServices] IPaymentCollectionStore collections)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        var status = OrderMath.EffectiveStatus(order, clock.GetUtcNow().UtcDateTime);
        string? error = null;
        if (!OrderMath.CanComplete(status)) error = "Chỉ hoàn thành đơn đang chờ thanh toán, đã thu một phần hoặc đã hết hạn QR.";
        else if ((await collections.OpenCollectionsByOrderAsync(m.CustomerId)).TryGetValue(order.Id, out var inside))
            error = $"Đơn đang nằm trong phiếu thu gộp {inside.CollectionNo}: hủy phiếu thu đó trước khi hoàn thành đơn.";
        else if (input.Amount is not > 0 || input.Amount > 999_999_999_999 || decimal.Truncate(input.Amount.Value) != input.Amount)
            error = "Nhập số tiền khách đã thanh toán (số đồng, lớn hơn 0).";
        else if (!ManualPaymentMethod.IsKnown(input.Method)) error = "Chọn hình thức thanh toán: tiền mặt hoặc chuyển khoản.";
        else if (input.Note?.Trim().Length > 500) error = "Ghi chú tối đa 500 ký tự.";
        if (error is not null)
        {
            Flash(error, error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var settings = await invoices.SettingsAsync(m.CustomerId);
        // Xuất hóa đơn / xuất hóa đơn nháp / không xuất (operator 2026-12-01); a tick from an older form follows the settings.
        var mode = InvoiceIssueModes.IsValid(input.InvoiceMode) ? input.InvoiceMode!
            : OrderInvoiceChoice.Of(input.IssueInvoice, order.InvoiceIssueMode, settings.Mode);
        var issue = mode != InvoiceIssueModes.None && settings.IsReady;
        var result = await payments.CompleteAsync(m.CustomerId, await store.MerchantIdAsync(m.CustomerId), order with { Status = status },
            new ManualPayment(input.Amount!.Value, input.Method!, input.Note, issue, issue ? mode : null), Actor);
        if (result.Error is not null)
        {
            Flash(result.Error, error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        var done = result.Order;
        var message = $"Đã ghi nhận {PaymentText.Money(input.Amount.Value)} ({ManualPaymentMethod.Label(input.Method!).ToLowerInvariant()}). "
            + (done.Status == OrderStatus.Paid
                ? $"Đơn {done.OrderNo} đã hoàn thành: đã thu {PaymentText.Money(done.PaidAmount)}" + (done.Overpaid > 0 ? $", dư {PaymentText.Money(done.Overpaid)}." : ".")
                : $"Đơn còn thiếu {PaymentText.Money(done.Remaining)}, vẫn chờ thanh toán.");
        var failed = false;
        if (done.Status == OrderStatus.Paid && issue && done.InvoiceStatus != OrderInvoiceStatus.Issued)
        {
            var invoice = await invoicer.IssueAsync(m.CustomerId, id, manual: true, HttpContext.RequestAborted, mode);
            message += " " + invoice.Message;
            failed = invoice.Status is not (OrderInvoiceStatus.Issued or OrderInvoiceStatus.Draft);
        }
        else if (done.Status == OrderStatus.Paid) message += mode != InvoiceIssueModes.None && !settings.IsReady ? " Chưa cài đặt hóa đơn điện tử nên chưa xuất hóa đơn." : " Không xuất hóa đơn điện tử.";
        Flash(message, error: failed);
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid id, string? reason, [FromServices] OrderInvoicer invoicer)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var order = await store.OrderAsync(m.CustomerId, id);
        if (order is null) return NotFound();
        // Operator 2026-12-09: cancelling asks why; the reason is kept in the order history.
        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why) || why.Length < 3)
        {
            Flash("Vui lòng nhập lý do hủy đơn (ít nhất 3 ký tự).", error: true);
            return RedirectToAction(nameof(Details), new { id });
        }
        if (why.Length > 500) why = why[..500];
        var result = await payments.CancelAsync(m.CustomerId, await store.MerchantIdAsync(m.CustomerId), order, Actor, why);
        // The preview draft goes with the order; left at the provider it could be signed by mistake.
        var left = result.Error is null && PayInvoiceView.IsPreview(order) && order.InvoiceCode is string code
            && await invoicer.RemoveDraftAsync(m.CustomerId, id, order.OrderNo, code, HttpContext.RequestAborted, preview: true) is { } removed && removed.Status != OrderInvoiceStatus.None
            ? " Hóa đơn nháp của đơn chưa hủy được: " + removed.Message : "";
        Flash((result.Error ?? $"Đã hủy đơn {order.OrderNo}.") + left, error: result.Error is not null || left.Length > 0);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// The order lines, and the prices (including VAT) to keep for the order's customer by product id. Prices sent including
    /// VAT (PricesIncludeTax) become the price before tax of the invoice. A product id of another company is refused.
    /// </summary>
    private (List<OrderLine> Lines, Dictionary<Guid, decimal> Remember, List<decimal> Typed) ReadLines(OrderInput input, IReadOnlyDictionary<Guid, Product> catalog)
    {
        var lines = new List<OrderLine>();
        var typed = new List<decimal>();
        var remember = new Dictionary<Guid, decimal>();
        var rows = (input.Lines ?? []).Where(l => !string.IsNullOrWhiteSpace(l.ItemName) || l.UnitPrice is not null).ToList();
        if (rows.Count == 0) ModelState.AddModelError("Lines", "Đơn hàng cần ít nhất một dòng hàng hóa/dịch vụ.");
        if (rows.Count > MaxLines) ModelState.AddModelError("Lines", $"Tối đa {MaxLines} dòng.");
        for (var i = 0; i < rows.Count && i < MaxLines; i++)
        {
            var l = rows[i];
            var n = i + 1;
            if (string.IsNullOrWhiteSpace(l.ItemName) || l.ItemName.Trim().Length > 500) ModelState.AddModelError("Lines", $"Dòng {n}: nhập tên hàng hóa/dịch vụ (tối đa 500 ký tự).");
            if (l.UnitName?.Trim().Length > 50) ModelState.AddModelError("Lines", $"Dòng {n}: đơn vị tính tối đa 50 ký tự.");
            if (l.Quantity is not > 0 || l.Quantity > 1_000_000_000) ModelState.AddModelError("Lines", $"Dòng {n}: số lượng phải lớn hơn 0.");
            if (l.UnitPrice is not >= 0 || l.UnitPrice > 100_000_000_000 || decimal.Truncate(l.UnitPrice ?? 0) != l.UnitPrice) ModelState.AddModelError("Lines", $"Dòng {n}: đơn giá là số đồng (không âm, không lẻ).");
            if (!OrderMath.IsTaxRate(l.TaxRate)) ModelState.AddModelError("Lines", $"Dòng {n}: thuế suất không hợp lệ.");
            if (l.ProductId is Guid productId && !catalog.ContainsKey(productId)) ModelState.AddModelError("Lines", $"Dòng {n}: sản phẩm không tồn tại.");
            if (!ModelState.IsValid) continue;
            var price = l.UnitPrice!.Value;
            var line = input.PricesIncludeTax
                ? OrderMath.LineWithTax(n, l.ItemName!, l.UnitName, l.Quantity!.Value, price, l.TaxRate)
                : OrderMath.Line(n, l.ItemName!, l.UnitName, l.Quantity!.Value, price, l.TaxRate);
            lines.Add(line with { ProductId = l.ProductId });
            var priceWithTax = input.PricesIncludeTax ? price : Math.Round(price * (100 + OrderMath.Percent(l.TaxRate)) / 100m, 0, MidpointRounding.AwayFromZero);
            typed.Add(price);
            if (l.RememberPrice && l.ProductId is Guid kept) remember[kept] = priceWithTax;
        }
        if (ModelState.IsValid && lines.Sum(l => l.Total) <= 0) ModelState.AddModelError("Lines", "Tổng tiền đơn hàng phải lớn hơn 0.");
        if (ModelState.IsValid && lines.Sum(l => l.Total) > 999_999_999_999) ModelState.AddModelError("Lines", "Tổng tiền vượt giới hạn.");
        return (lines, remember, typed);
    }

    /// <summary>The key two product names are the same by: trimmed, spaces collapsed, case ignored (accents kept).</summary>
    public static string ProductKey(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>
    /// Typed lines become products (operator 2026-12-01): a line without a product takes the product of the same name (the
    /// catalogue first, active before stopped, then another line of this order); a name found nowhere becomes a new product
    /// at the line's unit, price and tax rate (with or without VAT as the order says), once per order however many lines carry it.
    /// </summary>
    private async Task<List<OrderLine>> LinkProductsAsync(CustomerMembership m, List<OrderLine> lines, List<decimal> typed, bool includesTax, IEnumerable<Product> catalog)
    {
        var byName = new Dictionary<string, Guid>();
        foreach (var p in catalog.OrderBy(p => p.IsActive ? 0 : 1)) byName.TryAdd(ProductKey(p.Name), p.Id);
        foreach (var l in lines) if (l.ProductId is Guid id) byName.TryAdd(ProductKey(l.ItemName), id);
        var linked = new List<OrderLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.ProductId is null)
            {
                var key = ProductKey(l.ItemName);
                if (!byName.TryGetValue(key, out var id))
                {
                    id = await products.SaveProductAsync(m.CustomerId, new Product(Guid.Empty, l.ItemName.Trim(), string.IsNullOrWhiteSpace(l.UnitName) ? null : l.UnitName.Trim(),
                        typed[i], l.TaxRateCode, true, null, PriceIncludesTax: includesTax), null, false, Actor);
                    byName[key] = id;
                }
                if (id != Guid.Empty) l = l with { ProductId = id };
            }
            linked.Add(l);
        }
        return linked;
    }

    private async Task<IActionResult> CreateView(CustomerMembership m, OrderInput input, Order? editing = null)
    {
        var contacts = (await store.ContactsAsync(m.CustomerId)).Where(c => c.IsActive).ToList();
        var banks = (await store.BankAccountsAsync(m.CustomerId)).Where(b => b.IsActive && b.ReceiveAccount is not null).ToList();
        if (input.Lines.Count == 0) input.Lines.Add(new());
        var catalog = await products.ProductsAsync(m.CustomerId);
        var prices = input.ContactId is Guid buyer && contacts.Any(c => c.Id == buyer) ? await products.BuyerPricesAsync(m.CustomerId, buyer) : new Dictionary<Guid, decimal>();
        return View("Create", new OrderCreateVm(m, await store.MerchantIdAsync(m.CustomerId) is not null, tingee.IsConfigured, contacts, banks, input, catalog, prices, editing));
    }
}
