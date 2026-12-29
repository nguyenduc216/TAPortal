using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// What the buyer's payment page shows of the order's e-invoice (INVOICE-DRAFT-CONFIRM, operator 2026-12-09): the issued
/// invoice, or a draft made for the buyer to check (dbo.CustomerOrders.InvoiceBuyerCheck set). A draft left only because
/// signing failed has no buyer check and stays with the seller.
/// </summary>
public static class PayInvoiceView
{
    /// <summary>A draft the buyer checks: shown on the payment page, marked as a draft.</summary>
    public static bool ShowsDraft(Order o) => o.InvoiceStatus == OrderInvoiceStatus.Draft && o.InvoiceBuyerCheck is not null
        && !(IsPreview(o) && o.Status is OrderStatus.Cancelled or OrderStatus.CancelledPaid);

    /// <summary>A draft made from the order page only to be looked at (operator 2026-12-29): no answer asked, replaced by the order's invoice.</summary>
    public static bool IsPreview(Order o) => o.InvoiceStatus == OrderInvoiceStatus.Draft && o.InvoiceBuyerCheck == InvoiceBuyerChecks.Preview;

    /// <summary>A preview draft can be made or updated now (the same rule as IOrderInvoiceStore.PreviewClaimAsync).</summary>
    public static bool CanPreview(Order o) =>
        (o.Status is OrderStatus.Draft or OrderStatus.Awaiting or OrderStatus.Partial or OrderStatus.Expired || o.Status == OrderStatus.Paid && !o.AutoIssueInvoice)
        && (o.InvoiceStatus is OrderInvoiceStatus.None or OrderInvoiceStatus.Failed || IsPreview(o));

    /// <summary>The invoice PDF may be read by the payment page: issued, or a draft for the buyer to check.</summary>
    public static bool ShowsPdf(Order o) => o.InvoiceStatus == OrderInvoiceStatus.Issued || ShowsDraft(o);

    /// <summary>The draft still waits for the buyer's answer (also after "chưa đúng": the buyer may still confirm it).</summary>
    public static bool AwaitsBuyer(Order o) =>
        o.InvoiceStatus == OrderInvoiceStatus.Draft && o.InvoiceBuyerCheck is InvoiceBuyerChecks.Waiting or InvoiceBuyerChecks.Disputed;

    /// <summary>The line under "Thông tin xuất hóa đơn" while the invoice is a draft for the buyer.</summary>
    public static string DraftHint(Order o) => o.InvoiceBuyerCheck switch
    {
        InvoiceBuyerChecks.Preview => "Hóa đơn nháp để quý khách xem trước. Hóa đơn chính thức do người bán ký và phát hành sau. Nếu thông tin chưa đúng, vui lòng báo người bán.",
        InvoiceBuyerChecks.Confirmed => "Quý khách đã xác nhận hóa đơn nháp. Hóa đơn đang chờ người bán ký và phát hành.",
        InvoiceBuyerChecks.Expired => "Hóa đơn nháp đã quá thời hạn xác nhận và đang được ký phát hành.",
        InvoiceBuyerChecks.Disputed => "Người bán đang sửa lại hóa đơn theo góp ý của quý khách. Nếu thông tin đã đúng, quý khách vẫn có thể xác nhận.",
        _ => $"Hóa đơn nháp đang chờ quý khách kiểm tra và xác nhận trước khi được ký và phát hành. Sau {InvoiceBuyerChecks.Deadline.TotalDays:0} ngày chưa xác nhận, hóa đơn được tự động phát hành.",
    };
}
