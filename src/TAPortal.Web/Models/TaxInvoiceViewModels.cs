using TAPortal.Web.Services.TaxInvoices;

namespace TAPortal.Web.Models;

public sealed record TaxInvoiceOverviewVm(IReadOnlyList<TaxInvoiceCustomerSummary> Customers, bool StoreAvailable);

// Customer Workspace → "Hóa đơn cổng thuế". Rows is empty when the store could not be read (StoreAvailable = false).
public sealed record CustomerTaxInvoicesVm(
    CustomerEditVm Customer, TaxPortalAccount? Account, IReadOnlyList<TaxInvoiceRow> Rows, IReadOnlyList<TaxInvoiceSyncRow> Syncs,
    TaxInvoiceFilter Filter, DateTime? SessionExpiresAt, bool CanSync, bool StoreAvailable, bool SecretsEnabled, bool Truncated)
{
    public const int MaxRows = 2000;
    // Cash-register download in progress for this staff member and customer (null when none).
    public TaxInvoiceSync.ScoProgress? Sco { get; init; }
    public int CashRegisterCount => Rows.Count(r => r.CashRegister);
    public int SoldCount => Rows.Count(r => r.Direction == TaxInvoiceDirections.Sold);
    public int PurchaseCount => Rows.Count(r => r.Direction == TaxInvoiceDirections.Purchase);
    public int XmlCount => Rows.Count(r => r.HasXml);
    public int MissingXmlCount => Rows.Count(r => !r.HasXml && r.XmlError is null);
    public int ProblemCount => Rows.Count(r => TaxInvoiceCheck.Problems(r, Customer.TaxCode).Count > 0);
    public decimal TotalBeforeTax(string direction) => Rows.Where(r => r.Direction == direction && !TaxInvoiceCheck.StatusProblem(r.Status)).Sum(r => r.AmountBeforeTax ?? 0);
    public decimal TotalTax(string direction) => Rows.Where(r => r.Direction == direction && !TaxInvoiceCheck.StatusProblem(r.Status)).Sum(r => r.TaxAmount ?? 0);
}
