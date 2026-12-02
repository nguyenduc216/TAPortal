using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Web.Models;

public static class RecurringTabs
{
    public const string Month = "thang", Debt = "cong-no", Paused = "tam-ngung";
    public static string Normalize(string? tab) => tab is Debt or Paused ? tab : Month;
}

/// <param name="Zalo">Whether each buyer (by plan id) can get a QR in Zalo now; empty when Zalo is off or not read.</param>
public sealed record RecurringVm(CustomerMembership Customer, bool CanManage, bool Linked, string Tab, RecurringBoard Board, int ThisPeriod, DateOnly Today,
    IReadOnlyList<Contact> Contacts, IReadOnlyDictionary<Guid, ZaloOaBuyer> Zalo, int DefaultQrDays)
{
    public IReadOnlyList<RecurringRow> Rows => Tab switch { RecurringTabs.Debt => Board.Debtors, RecurringTabs.Paused => Board.Paused, _ => Board.Month };
    public int Period => Board.Period;
}

/// <summary>A buyer's plan ("thẻ") as typed in the add/edit dialog.</summary>
public sealed class RecurringPlanInput
{
    public Guid? Id { get; set; }
    public Guid? ContactId { get; set; }
    public string? Content { get; set; }
    public decimal? Amount { get; set; }
    public string TaxRate { get; set; } = "-1";
    public int? SendDay { get; set; }
}

public static class RecurringText
{
    /// <summary>The month's send state of a row: label and badge colour.</summary>
    public static (string Label, string Css) Send(RecurringRow row) => row.Run switch
    {
        { SendStatus: RecurringSendStatus.Sent, SentAt: { } at } when row.Current is not null => ($"Đã gửi Zalo {PaymentText.VietnamTime(at)}" + (row.Run.SendCount > 1 ? $" ({row.Run.SendCount} lần)" : ""), "cp-badge--green"),
        { SendStatus: RecurringSendStatus.Failed } when row.Current is not null => ("Gửi lỗi", "cp-badge--red"),
        _ when row.Current is null => ("Chưa tạo QR", "cp-badge--soft"),
        _ => ("Chưa gửi", "cp-badge--gold"),
    };

    public static string Zalo(ZaloOaBuyer buyer) => buyer.State switch
    {
        ZaloOaBuyerState.Open => "Zalo sẵn sàng",
        ZaloOaBuyerState.Closed => "Zalo quá 7 ngày",
        ZaloOaBuyerState.NoPhone => "Chưa có số Zalo",
        _ => "Chưa kết nối Zalo",
    };
}
