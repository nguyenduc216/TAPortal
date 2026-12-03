using TAPortal.Shared;

namespace TAPortal.Webhooks;

/// <summary>
/// Operator 2026-12-03: every 10 minutes links T.A Portal's customers and the buyers of T.A's account on Hóa đơn tự động that are
/// not linked yet (new sign-ups, imports, a save whose sync failed), creating the missing side; nothing is overwritten.
/// </summary>
public sealed class TaCustomerSyncWorker(IConfiguration configuration, ILogger<TaCustomerSyncWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (configuration["Database:ConnectionString"] is { Length: > 0 } cs)
                {
                    var (buyers, customers) = await TaCustomerSync.ReconcileAsync(cs, TaCustomerSync.SellerCode(configuration), AuditPolicy.RequireDurable(configuration), stoppingToken);
                    if (buyers + customers > 0) logger.LogInformation("TA_CUSTOMER_SYNC buyers={Buyers} customers={Customers}", buyers, customers);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "TA_CUSTOMER_SYNC_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
