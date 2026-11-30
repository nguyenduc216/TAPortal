using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TAPortal.Web.Services.TaxInvoices;

// One invoice from the GDT list, as stored in dbo.CustomerTaxInvoices (migration 078). Direction is "SOLD" (bán ra)
// or "PURCHASE" (mua vào) from the customer's point of view.
public sealed record TaxInvoiceRecord(
    string Direction, string SellerTaxCode, string? SellerName, string? BuyerTaxCode, string? BuyerName,
    string TemplateCode, string Series, string Number, DateOnly InvoiceDate,
    decimal? AmountBeforeTax, decimal? TaxAmount, decimal? TotalAmount, string? Currency,
    int? Status, int? ProcessStatus, string RawJson, string Source = TaxInvoiceSources.Query)
{
    public GdtInvoiceKey Key => new(SellerTaxCode, TemplateCode, Series, Number);
}

public sealed record TaxInvoiceRow(
    Guid Id, string Direction, string SellerTaxCode, string? SellerName, string? BuyerTaxCode, string? BuyerName,
    string TemplateCode, string Series, string Number, DateOnly InvoiceDate,
    decimal? AmountBeforeTax, decimal? TaxAmount, decimal? TotalAmount, string? Currency,
    int? Status, int? ProcessStatus, bool HasXml, string? XmlError, DateTime LastSyncedAt, string Source = TaxInvoiceSources.Query)
{
    public GdtInvoiceKey Key => new(SellerTaxCode, TemplateCode, Series, Number);
    public bool CashRegister => Source == TaxInvoiceSources.Sco;
    public string Symbol => TemplateCode + Series;
}

public sealed record TaxInvoiceSyncRow(Guid Id, DateOnly FromDate, DateOnly ToDate, string Directions, DateTime StartedAt, DateTime? FinishedAt,
    string Status, int ReceivedCount, int NewCount, int XmlCount, string? Message, string? ActorName);

// The customer's hoadondientu.gdt.gov.vn login from Tài khoản hệ thống (SystemType EINVOICE_PORTAL).
public sealed record TaxPortalAccount(Guid AccountId, string? Username, bool HasPassword, string Status);

public sealed record TaxInvoiceCustomerSummary(Guid CustomerId, string Code, string Name, string? TaxCode, bool HasPortalAccount,
    int SoldCount, int PurchaseCount, int ProblemCount, int MissingXmlCount, DateTime? LastSyncAt, string? LastSyncStatus);

public sealed record TaxInvoiceFilter(string? Direction, DateOnly From, DateOnly To, bool ProblemsOnly);

public static class TaxInvoiceSources
{
    public const string Query = "QUERY";
    public const string Sco = "SCO";
    public static string Code(GdtInvoiceSource s) => s == GdtInvoiceSource.Sco ? Sco : Query;
    public static GdtInvoiceSource Of(string? code) => code == Sco ? GdtInvoiceSource.Sco : GdtInvoiceSource.Query;
}

public static class TaxInvoiceDirections
{
    public const string Sold = "SOLD";
    public const string Purchase = "PURCHASE";
    public static string Code(GdtInvoiceDirection d) => d == GdtInvoiceDirection.Sold ? Sold : Purchase;
    public static string Label(string? code) => code == Sold ? "Bán ra" : code == Purchase ? "Mua vào" : "Cả hai";
}

// Status (tthai) and processing status (ttxly) as the GDT lookup page names them, and the "kiểm tra" rules: an
// invoice that was cancelled, replaced or adjusted, or that the tax authority refused, needs an accountant's look;
// so does a purchase invoice whose buyer tax code is not the customer's.
public static class TaxInvoiceCheck
{
    public static string StatusLabel(int? status) => status switch
    {
        1 => "Hóa đơn mới",
        2 => "Hóa đơn thay thế",
        3 => "Hóa đơn điều chỉnh",
        4 => "Đã bị thay thế",
        5 => "Đã bị điều chỉnh",
        6 => "Đã bị hủy",
        null => "—",
        _ => "Trạng thái " + status
    };

    public static string ProcessLabel(int? status) => status switch
    {
        0 => "CQT đã nhận",
        1 => "Đang kiểm tra điều kiện cấp mã",
        2 => "CQT từ chối",
        3 => "Đủ điều kiện cấp mã",
        4 => "Không đủ điều kiện cấp mã",
        5 => "Đã cấp mã",
        6 => "CQT đã nhận (không mã)",
        7 => "Đã kiểm tra định kỳ (không mã)",
        8 => "CQT đã nhận (máy tính tiền)",
        null => "—",
        _ => "Xử lý " + status
    };

    public static bool StatusProblem(int? status) => status is 4 or 5 or 6;
    public static bool ProcessProblem(int? status) => status is 2 or 4;

    public static IReadOnlyList<string> Problems(TaxInvoiceRow row, string? customerTaxCode)
    {
        var list = new List<string>();
        if (StatusProblem(row.Status)) list.Add(StatusLabel(row.Status));
        if (ProcessProblem(row.ProcessStatus)) list.Add(ProcessLabel(row.ProcessStatus));
        var own = Normalize(customerTaxCode);
        if (own.Length > 0)
        {
            if (row.Direction == TaxInvoiceDirections.Purchase && Normalize(row.BuyerTaxCode) is { Length: > 0 } buyer && buyer != own)
                list.Add("MST người mua khác MST khách hàng");
            if (row.Direction == TaxInvoiceDirections.Sold && Normalize(row.SellerTaxCode) != own)
                list.Add("MST người bán khác MST khách hàng");
        }
        return list;
    }

    // SQL filter equivalent of StatusProblem/ProcessProblem (the tax-code rule is checked on the page).
    public const string ProblemSql = "(i.Status IN (4,5,6) OR i.ProcessStatus IN (2,4))";

    private static string Normalize(string? taxCode) => (taxCode ?? "").Replace(" ", "").Trim();
}

public static class GdtInvoiceMapper
{
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    public static TaxInvoiceRecord? FromListItem(JsonElement e, GdtInvoiceDirection direction, GdtInvoiceSource source = GdtInvoiceSource.Query)
    {
        var seller = Text(e, "nbmst");
        var template = Text(e, "khmshdon");
        var series = Text(e, "khhdon");
        var number = Text(e, "shdon");
        var date = ParseDate(Text(e, "tdlap"));
        if (seller is null || template is null || series is null || number is null || date is null) return null;
        return new(TaxInvoiceDirections.Code(direction), Cut(seller, 20)!, Cut(Text(e, "nbten"), 400), Cut(Text(e, "nmmst"), 20), Cut(Text(e, "nmten"), 400),
            Cut(template, 10)!, Cut(series, 20)!, Cut(number, 20)!, date.Value,
            Number(e, "tgtcthue"), Number(e, "tgtthue"), Number(e, "tgtttbso"), Cut(Text(e, "dvtte"), 10),
            Int(e, "tthai"), Int(e, "ttxly"), e.GetRawText(), TaxInvoiceSources.Code(source));
    }

    // GDT writes the issue date as UTC midnight of the Vietnamese day, e.g. "2026-10-31T17:00:00.000+0000" = 01/11/2026.
    public static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = Regex.Replace(value.Trim(), @"([+-]\d{2})(\d{2})$", "$1:$2");
        if (DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return DateOnly.FromDateTime(dto.ToOffset(Vietnam).DateTime);
        return DateOnly.TryParseExact(value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static string? Text(JsonElement e, string name) => GdtInvoicePortal.Text(e, name)?.Trim() is { Length: > 0 } s ? s : null;

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    private static decimal? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d
        : decimal.TryParse(Text(e, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) ? p : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i
        : int.TryParse(Text(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : null;
}

// Calendar-month chunks: GDT answers one query per month far more reliably than one long range.
public static class TaxInvoicePeriods
{
    public const int MaxDays = 93;   // one sync covers at most about a quarter, so a request ends in reasonable time

    // Cash-register invoices: GDT accepts at most 10 days per query (sometimes fewer), never across a month.
    public static IReadOnlyList<(DateOnly From, DateOnly To)> Chunks(DateOnly from, DateOnly to, int maxDays) =>
        Months(from, to).SelectMany(m => Split(m.From, m.To, maxDays)).ToList();

    private static IEnumerable<(DateOnly, DateOnly)> Split(DateOnly from, DateOnly to, int maxDays)
    {
        for (var start = from; start <= to;)
        {
            var end = start.AddDays(Math.Max(1, maxDays) - 1);
            if (end > to) end = to;
            yield return (start, end);
            start = end.AddDays(1);
        }
    }

    public static IReadOnlyList<(DateOnly From, DateOnly To)> Months(DateOnly from, DateOnly to)
    {
        var list = new List<(DateOnly, DateOnly)>();
        for (var start = from; start <= to;)
        {
            var monthEnd = new DateOnly(start.Year, start.Month, DateTime.DaysInMonth(start.Year, start.Month));
            var end = monthEnd < to ? monthEnd : to;
            list.Add((start, end));
            start = end.AddDays(1);
        }
        return list;
    }
}
