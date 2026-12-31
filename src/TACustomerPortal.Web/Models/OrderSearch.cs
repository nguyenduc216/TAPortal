using System.Globalization;
using System.Text;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;

namespace TACustomerPortal.Web.Models;

/// <summary>
/// Operator 2026-12-31: "Tìm kiếm nâng cao" on the order list, one condition per column; customers, statuses and invoice
/// states take several values (any of them matches), and different conditions must all match. Bound from the query string, so
/// a search can be reloaded or shared. The summary cards are the same filter with a single status.
/// </summary>
public sealed class OrderSearch
{
    /// <summary>The value of <see cref="Customer"/> for orders without a customer ("Khách lẻ").</summary>
    public const string WalkIn = "none";

    public string? Q { get; set; }
    public string[]? Customer { get; set; }
    public string[]? Status { get; set; }
    public string[]? Invoice { get; set; }
    public string? InvoiceNo { get; set; }
    /// <summary>Money boxes as typed: thousands dots are allowed.</summary>
    public string? AmountFrom { get; set; }
    public string? AmountTo { get; set; }
    public string? PaidFrom { get; set; }
    public string? PaidTo { get; set; }
    /// <summary>Vietnam dates, both ends included.</summary>
    public DateOnly? CreatedFrom { get; set; }
    public DateOnly? CreatedTo { get; set; }
    public DateOnly? ExpiresFrom { get; set; }
    public DateOnly? ExpiresTo { get; set; }

    public static readonly IReadOnlyList<string> InvoiceStates =
        [OrderInvoiceStatus.None, OrderInvoiceStatus.Draft, OrderInvoiceStatus.Pending, OrderInvoiceStatus.Issued, OrderInvoiceStatus.Failed];

    public static string CustomerKey(Order o) => o.ContactId?.ToString() ?? WalkIn;

    /// <summary>Drops blank and unknown values and puts reversed ranges in order.</summary>
    public OrderSearch Clean()
    {
        static string[] Known(string[]? values, Func<string, bool> known) => (values ?? []).Where(v => !string.IsNullOrWhiteSpace(v) && known(v)).Distinct().ToArray();
        static (T?, T?) Ordered<T>(T? from, T? to) where T : struct, IComparable<T> => from is { } a && to is { } b && a.CompareTo(b) > 0 ? (to, from) : (from, to);
        var (amountFrom, amountTo) = Ordered(Money(AmountFrom), Money(AmountTo));
        var (paidFrom, paidTo) = Ordered(Money(PaidFrom), Money(PaidTo));
        var (createdFrom, createdTo) = Ordered(CreatedFrom, CreatedTo);
        var (expiresFrom, expiresTo) = Ordered(ExpiresFrom, ExpiresTo);
        return new()
        {
            Q = Text(Q), InvoiceNo = Text(InvoiceNo),
            Customer = Known(Customer, v => v == WalkIn || Guid.TryParse(v, out _)),
            Status = Known(Status, v => OrderSummary.Label(v) is not null),
            Invoice = Known(Invoice, InvoiceStates.Contains),
            AmountFrom = Show(amountFrom), AmountTo = Show(amountTo), PaidFrom = Show(paidFrom), PaidTo = Show(paidTo),
            CreatedFrom = createdFrom, CreatedTo = createdTo, ExpiresFrom = expiresFrom, ExpiresTo = expiresTo
        };
    }

    /// <summary>The status of the summary card this search equals: null for no condition at all, "" when it is more than one card.</summary>
    public string? Card => HasFieldConditions || Status is { Length: > 1 } ? "" : Status is [var one] ? one : null;

    private bool HasFieldConditions => Q is not null || InvoiceNo is not null || Customer is { Length: > 0 } || Invoice is { Length: > 0 }
        || AmountFrom is not null || AmountTo is not null || PaidFrom is not null || PaidTo is not null
        || CreatedFrom is not null || CreatedTo is not null || ExpiresFrom is not null || ExpiresTo is not null;

    /// <summary>Orders (statuses already effective) that match every condition. Call on a cleaned search.</summary>
    public IReadOnlyList<Order> Apply(IEnumerable<Order> orders)
    {
        decimal? amountFrom = Money(AmountFrom), amountTo = Money(AmountTo), paidFrom = Money(PaidFrom), paidTo = Money(PaidTo);
        return orders.Where(o =>
            (Q is null || Has(o.OrderNo, Q) || Has(o.Description, Q))
            && (Customer is not { Length: > 0 } || Customer.Contains(CustomerKey(o), StringComparer.OrdinalIgnoreCase))
            && (Status is not { Length: > 0 } || Status.Any(s => OrderSummary.Matches(o, s)))
            && (Invoice is not { Length: > 0 } || Invoice.Contains(o.InvoiceStatus))
            && (InvoiceNo is null || Has(o.InvoiceNumber, InvoiceNo))
            && Between(o.Amount, amountFrom, amountTo) && Between(o.PaidAmount, paidFrom, paidTo)
            && Within(o.CreatedAt, CreatedFrom, CreatedTo) && Within(o.ExpiresAt, ExpiresFrom, ExpiresTo)).ToList();
    }

    /// <summary>The conditions in words, for the line above the list.</summary>
    public IReadOnlyList<string> Describe(IReadOnlyList<OrderCustomerOption> customers)
    {
        var list = new List<string>();
        if (Q is not null) list.Add($"Mã đơn, nội dung: {Q}");
        if (Customer is { Length: > 0 }) list.Add("Khách hàng: " + string.Join(", ", Customer.Select(k => customers.FirstOrDefault(c => string.Equals(c.Key, k, StringComparison.OrdinalIgnoreCase))?.Name ?? "không còn đơn hàng")));
        if (Status is { Length: > 0 }) list.Add("Trạng thái: " + string.Join(", ", Status.Select(OrderSummary.Label)));
        if (Invoice is { Length: > 0 }) list.Add("Hóa đơn: " + string.Join(", ", Invoice.Select(s => InvoiceText.Status(s).Label)));
        if (InvoiceNo is not null) list.Add($"Số hóa đơn: {InvoiceNo}");
        Range("Số tiền", AmountFrom, AmountTo, " ₫");
        Range("Đã thu", PaidFrom, PaidTo, " ₫");
        Range("Tạo lúc", CreatedFrom?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), CreatedTo?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "");
        Range("Hết hạn QR", ExpiresFrom?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), ExpiresTo?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "");
        return list;

        void Range(string label, string? from, string? to, string unit)
        {
            if (from is null && to is null) return;
            list.Add($"{label}: " + (from == to ? from + unit : from is null ? $"đến {to}{unit}" : to is null ? $"từ {from}{unit}" : $"{from} – {to}{unit}"));
        }
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? Money(string? typed)
    {
        var digits = new string((typed ?? "").Where(char.IsAsciiDigit).ToArray());
        return digits.Length is > 0 and <= 18 ? decimal.Parse(digits, CultureInfo.InvariantCulture) : null;
    }

    private static string? Show(decimal? value) => value?.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN"));

    private static bool Between(decimal value, decimal? from, decimal? to) => (from is null || value >= from) && (to is null || value <= to);

    private static bool Within(DateTime? utc, DateOnly? from, DateOnly? to)
    {
        if (from is null && to is null) return true;
        if (utc is not { } v) return false;
        var day = DateOnly.FromDateTime(v.AddHours(7));
        return (from is null || day >= from) && (to is null || day <= to);
    }

    /// <summary>Contains, ignoring case and Vietnamese accents (like the quick search box).</summary>
    private static bool Has(string? text, string query) => text is not null && Fold(text).Contains(Fold(query), StringComparison.Ordinal);

    private static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch));
        return sb.ToString();
    }
}

/// <summary>A customer that has orders, offered by the advanced search.</summary>
public sealed record OrderCustomerOption(string Key, string Name, int Orders)
{
    public static IReadOnlyList<OrderCustomerOption> From(IEnumerable<Order> orders) =>
        orders.GroupBy(OrderSearch.CustomerKey).Select(g => new OrderCustomerOption(g.Key, g.First().ContactName ?? "Khách lẻ", g.Count()))
            .OrderBy(c => c.Key == OrderSearch.WalkIn).ThenBy(c => c.Name, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true)).ToList();
}
