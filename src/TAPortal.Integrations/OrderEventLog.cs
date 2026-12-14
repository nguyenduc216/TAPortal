using Microsoft.Data.SqlClient;

namespace TAPortal.Integrations;

/// <summary>
/// One entry of an order's history (operator 2026-12-02, dbo.CustomerOrderEvents, migration 088): who did what and when,
/// and for a message to the buyer the channel, recipient and the exact text sent. <paramref name="ActorUserId"/> null and
/// <paramref name="Actor"/> null: done by the system.
/// </summary>
public sealed record OrderEvent(Guid CustomerId, Guid OrderId, string Kind, Guid? ActorUserId = null, string? Actor = null, string? Channel = null,
    string? Recipient = null, string? Content = null, bool Ok = true, string? Error = null);

public static class OrderEventKinds
{
    public const string QrIssued = "QR_ISSUED", QrFailed = "QR_FAILED", Cancelled = "CANCELLED", InvoiceRequested = "INVOICE_REQUEST",
        ZaloQr = "ZALO_QR", ZaloInvoice = "ZALO_INVOICE",
        InvoiceIssued = "INVOICE_ISSUED", InvoiceDraft = "INVOICE_DRAFT", InvoiceFailed = "INVOICE_FAILED", InvoiceEmailed = "INVOICE_EMAILED",
        SalePage = "SALE_PAGE", PackageActivated = "PACKAGE_ACTIVATED",
        // Operator 2026-12-04: the sale page buyer's "Xuất hóa đơn điện tử" choice.
        BuyerWantsInvoice = "BUYER_INVOICE", BuyerNoInvoice = "BUYER_NO_INVOICE",
        // INVOICE-DRAFT-CONFIRM (operator 2026-12-09): the buyer confirmed the draft e-invoice, or said it is wrong.
        InvoiceBuyerConfirmed = "INVOICE_BUYER_OK", InvoiceBuyerDisputed = "INVOICE_BUYER_WRONG", InvoiceBuyerExpired = "INVOICE_BUYER_LATE", ZaloInvoiceDraft = "ZALO_INVOICE_DRAFT";
}

/// <summary>Writes order history entries. A history entry never stops the work it describes: failures are swallowed.</summary>
public static class OrderEventLog
{
    public static async Task<bool> AddAsync(string? connectionString, OrderEvent e, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            await using var cn = new SqlConnection(connectionString);
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("""
IF OBJECT_ID(N'dbo.CustomerOrderEvents', N'U') IS NOT NULL
INSERT dbo.CustomerOrderEvents(CustomerId,OrderId,Kind,ActorUserId,Actor,Channel,Recipient,Content,Ok,Error)
VALUES(@c,@o,@k,@au,@a,@ch,@r,@t,@ok,@e)
""", cn);
            cmd.Parameters.AddWithValue("@c", e.CustomerId);
            cmd.Parameters.AddWithValue("@o", e.OrderId);
            cmd.Parameters.AddWithValue("@k", e.Kind);
            cmd.Parameters.AddWithValue("@au", (object?)e.ActorUserId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a", (object?)Cut(e.Actor, 150) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ch", (object?)Cut(e.Channel, 20) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@r", (object?)Cut(e.Recipient, 200) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@t", (object?)Cut(e.Content, 4000) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ok", e.Ok);
            cmd.Parameters.AddWithValue("@e", (object?)Cut(e.Error, 500) ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }

    private static string? Cut(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
}
