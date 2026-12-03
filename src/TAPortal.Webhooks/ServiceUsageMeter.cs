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
        await ServiceOwnerNotifier.NotifyAsync(usage, services, logger, r.CustomerId, ServiceUsageRules.Subject(threshold),
            ServiceUsageRules.Text(threshold, company, r.Remaining, r.Total, r.OveragePrice), ct);
        logger.LogInformation("SERVICE_USAGE_ALERT customer={Customer} threshold={T} left={Left}/{Total}", r.CustomerId, threshold, r.Remaining, r.Total);
    }
}

/// <summary>Sends a notice to every owner of a company: email (Portal/system email channel) and Zalo OA chat when possible.</summary>
public static class ServiceOwnerNotifier
{
    public static async Task NotifyAsync(IServiceUsageStore usage, IServiceProvider services, ILogger logger, Guid customerId, string subject, string text, CancellationToken ct)
    {
        var mail = services.GetService<NotificationSettings>();
        var zalo = services.GetService<ZaloOaChat>();
        foreach (var owner in await usage.OwnersAsync(customerId, ct))
        {
            if (mail is not null && !string.IsNullOrWhiteSpace(owner.Email))
            {
                var error = await mail.SendSystemEmailAsync(owner.Email, subject, $"Xin chào {owner.Name},\n\n{text}", ct);
                if (error is not null) logger.LogWarning("SERVICE_OWNER_NOTICE_EMAIL customer={Customer}: {Error}", customerId, error);
            }
            if (zalo is not null && !string.IsNullOrWhiteSpace(owner.Phone))
            {
                var error = await zalo.NotifyPhoneAsync(owner.Phone, text, ct);
                if (error is not null) logger.LogInformation("SERVICE_OWNER_NOTICE_ZALO customer={Customer}: {Error}", customerId, error);
            }
        }
    }
}

/// <summary>
/// SERVICE-PACKAGES phase 4: bills the overage of past months (one bill per company and month) and tells the owners.
/// Checked hourly; a month is billed in the first run after it ends (Vietnam time).
/// </summary>
public sealed class ServiceBillingRunner(IServiceBillingStore bills, IServiceUsageStore usage, IServiceProvider services, TimeProvider clock, ILogger<ServiceBillingRunner> logger)
{
    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var issued = await bills.IssueDueAsync(clock.GetUtcNow().UtcDateTime, ct);
        foreach (var bill in issued)
        {
            logger.LogInformation("SERVICE_BILL_ISSUED bill={No} customer={Customer} amount={Amount}", bill.BillNo, bill.CustomerId, bill.Amount);
            try { await ServiceOwnerNotifier.NotifyAsync(usage, services, logger, bill.CustomerId, ServiceBillingRules.NoticeSubject(bill), ServiceBillingRules.NoticeText(bill), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "SERVICE_BILL_NOTICE_FAILED bill={No}", bill.BillNo); }
        }
        return issued.Count;
    }
}

/// <summary>Runs <see cref="ServiceUsageMeter"/> every half minute and <see cref="ServiceBillingRunner"/> every hour in the webhook site.</summary>
public sealed class ServiceUsageWorker(IServiceScopeFactory scopes, ILogger<ServiceUsageWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan BillingInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("SERVICE_USAGE_WORKER_STARTED interval={Interval}", Interval);
        var nextBilling = DateTime.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ServiceUsageMeter>().RunOnceAsync(ct: stoppingToken);
                if (DateTime.UtcNow >= nextBilling)
                {
                    nextBilling = DateTime.UtcNow + BillingInterval;
                    await scope.ServiceProvider.GetRequiredService<ServiceBillingRunner>().RunOnceAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "SERVICE_USAGE_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}

/// <summary>SERVICE-PACKAGES phase 6: plans and sends the companies' webhook deliveries every 15 seconds.</summary>
public sealed class CustomerWebhookWorker(IServiceScopeFactory scopes, ILogger<CustomerWebhookWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("CUSTOMER_WEBHOOK_WORKER_STARTED interval={Interval}", Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TAPortal.Integrations.Billing.CustomerWebhookDispatcher>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "CUSTOMER_WEBHOOK_WORKER_ERROR"); }
            try { await Task.Delay(Interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
