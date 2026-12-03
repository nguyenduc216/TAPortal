using TAPortal.Integrations.Notifications;
using TAPortal.Shared;

namespace TAPortal.Webhooks;

/// <summary>
/// SERVICE-PACKAGES phase 2: counts the incoming transactions recorded by the payment processor into the usage ledger
/// (<see cref="IServiceUsageStore.MeterAsync"/>) and alerts the company's owners by email and Zalo OA when the transactions
/// left fall to 20%, 5% and 0 of those bought (once per purchase and threshold). Counting never touches orders or payments.
/// </summary>
public sealed class ServiceUsageMeter(IServiceUsageStore usage, IServiceProvider services, ILogger<ServiceUsageMeter> logger)
{
    public async Task<int> RunOnceAsync(int max = 100, CancellationToken ct = default)
    {
        var counted = 0;
        foreach (var (tx, customer) in await usage.PendingAsync(max, ct))
        {
            var result = await usage.MeterAsync(tx, customer, ct);
            if (result is null) continue;
            counted++;
            logger.LogInformation("SERVICE_USAGE_COUNTED tx={Tx} customer={Customer} kind={Kind} left={Left}/{Total}", tx, customer, result.Kind, result.Remaining, result.Total);
            try { await AlertAsync(result, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "SERVICE_USAGE_ALERT_FAILED customer={Customer}", customer); }
        }
        return counted;
    }

    private async Task AlertAsync(ServiceUsageResult r, CancellationToken ct)
    {
        if (r.Kind == ServiceUsageKind.Unlimited || r.BasisPurchaseId is not Guid basis) return;
        if (ServiceUsageRules.Threshold(r.Remaining, r.Total) is not int threshold) return;
        if (!await usage.ClaimAlertAsync(r.CustomerId, threshold, basis, ct)) return;
        var company = await usage.CustomerNameAsync(r.CustomerId, ct);
        var text = ServiceUsageRules.Text(threshold, company, r.Remaining, r.Total, r.OveragePrice);
        var mail = services.GetService<NotificationSettings>();
        var zalo = services.GetService<ZaloOaChat>();
        foreach (var owner in await usage.OwnersAsync(r.CustomerId, ct))
        {
            if (mail is not null && !string.IsNullOrWhiteSpace(owner.Email))
            {
                var error = await mail.SendSystemEmailAsync(owner.Email, ServiceUsageRules.Subject(threshold), $"Xin chào {owner.Name},\n\n{text}", ct);
                if (error is not null) logger.LogWarning("SERVICE_USAGE_ALERT_EMAIL customer={Customer} threshold={T}: {Error}", r.CustomerId, threshold, error);
            }
            if (zalo is not null && !string.IsNullOrWhiteSpace(owner.Phone))
            {
                var error = await zalo.NotifyPhoneAsync(owner.Phone, text, ct);
                if (error is not null) logger.LogInformation("SERVICE_USAGE_ALERT_ZALO customer={Customer} threshold={T}: {Error}", r.CustomerId, threshold, error);
            }
        }
        logger.LogInformation("SERVICE_USAGE_ALERT customer={Customer} threshold={T} left={Left}/{Total}", r.CustomerId, threshold, r.Remaining, r.Total);
    }
}

/// <summary>Runs <see cref="ServiceUsageMeter"/> every half minute in the webhook site.</summary>
public sealed class ServiceUsageWorker(IServiceScopeFactory scopes, ILogger<ServiceUsageWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("SERVICE_USAGE_WORKER_STARTED interval={Interval}", Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ServiceUsageMeter>().RunOnceAsync(ct: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "SERVICE_USAGE_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
