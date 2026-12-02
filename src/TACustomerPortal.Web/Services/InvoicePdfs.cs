using TAPortal.Integrations.SoftDreams;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Services;

/// <summary>The PDF of an order's e-invoice and, when it could not be read, the reason for the seller.</summary>
public sealed record InvoicePdfResult(byte[]? Pdf, string? Error);

/// <summary>
/// Reads the PDF of an order's e-invoice from the company's invoice software: through the payment partner's invoice service, or
/// straight from EasyInvoice with the company's stored login. Shared by the seller's order page and, since operator 2026-12-02,
/// the buyer's payment page ("Xem hóa đơn", also linked from the Zalo message sent once the invoice is issued).
/// </summary>
public static class InvoicePdfs
{
    public static async Task<InvoicePdfResult> FetchAsync(IServiceProvider services, IPaymentStore store, Guid customerId, string invoiceCode, CancellationToken ct)
    {
        var settings = await services.GetRequiredService<IOrderInvoiceStore>().SettingsAsync(customerId);
        if (!settings.Info.ViaPartner)
        {
            var easyInvoice = services.GetService<IEasyInvoiceApi>();
            var login = OrderInvoicer.EasyInvoiceLogin(settings, services.GetService<IInvoiceSecretProtector>());
            try
            {
                if (easyInvoice is null || login is null) throw new EasyInvoiceNotConnectedException();
                return new(await easyInvoice.GetPdfAsync(login, EasyInvoiceXml.Pattern(settings), invoiceCode, ct), null);
            }
            catch (Exception ex) when (ex is EasyInvoiceApiException or EasyInvoiceNotConnectedException or HttpRequestException or TaskCanceledException)
            {
                return new(null, OrderInvoicer.Reason(ex, settings.Info));
            }
        }
        if (await store.MerchantIdAsync(customerId) is not long merchantId) return new(null, "Doanh nghiệp chưa kết nối dịch vụ thanh toán.");
        try
        {
            var pdf = await services.GetRequiredService<ITingeeInvoiceApi>().DownloadAsync(merchantId, invoiceCode, settings.ProviderAccountId, ct);
            if (string.IsNullOrWhiteSpace(pdf.PdfBase64)) throw new TingeeApiException("EMPTY", "Không nhận được file PDF.");
            return new(Convert.FromBase64String(pdf.PdfBase64), null);
        }
        catch (Exception ex) when (ex is FormatException or TingeeApiException or HttpRequestException or TaskCanceledException or TingeeNotConfiguredException)
        {
            return new(null, ex is FormatException ? "File PDF không đúng định dạng." : OrderInvoicer.Reason(ex));
        }
    }
}
