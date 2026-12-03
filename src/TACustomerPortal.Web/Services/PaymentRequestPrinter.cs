using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using TAPortal.Integrations.Branding;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// SERVICE-PACKAGES phase 7: what printing a payment request needs (the workspace's usable templates, its details and logo).
/// Until migration 101 runs (or when the table cannot be read) the built-in template is used, so printing never breaks.
/// </summary>
public sealed class PaymentRequestPrinter(IPaymentRequestTemplateStore templates, ILogoStore logos, ILogger<PaymentRequestPrinter> logger)
{
    public async Task<IReadOnlyList<PaymentRequestTemplate>> ChoicesAsync(Guid customerId)
    {
        try
        {
            var ready = (await templates.TemplatesAsync(customerId)).Where(t => t.IsReady).ToList();
            return ready.Count > 0 ? ready : [PaymentRequestTemplate.BuiltIn];
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning(ex, "Payment request templates unavailable; the built-in template is used.");
            return [PaymentRequestTemplate.BuiltIn];
        }
    }

    /// <summary>The chosen template when it is usable, otherwise the workspace's default, otherwise the first one.</summary>
    public static PaymentRequestTemplate Pick(IReadOnlyList<PaymentRequestTemplate> choices, Guid? id) =>
        choices.FirstOrDefault(t => id is Guid g && t.Id == g) ?? choices.FirstOrDefault(t => t.IsDefault) ?? choices[0];

    public async Task<PaymentRequestSeller> SellerAsync(Guid customerId, string fallbackName)
    {
        try { return await templates.SellerAsync(customerId) ?? new(fallbackName, null, null, null, null); }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning(ex, "Seller details unavailable for the payment request.");
            return new(fallbackName, null, null, null, null);
        }
    }

    public async Task<string?> LogoAsync(Guid customerId)
    {
        try { return PaymentRequestRules.LogoDataUri(await logos.LogoAsync(customerId, null)); }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning(ex, "Company logo unavailable for the payment request.");
            return null;
        }
    }
}

/// <summary>Analyses per service account per day (each one is a paid Claude API call); kept in memory, reset at restart.</summary>
public sealed class PaymentRequestAnalysisQuota(TimeProvider clock)
{
    private readonly ConcurrentDictionary<(Guid Account, DateOnly Day), int> counts = new();

    public bool TryTake(Guid account)
    {
        var day = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(7));
        foreach (var key in counts.Keys.Where(k => k.Day < day)) counts.TryRemove(key, out _);
        var n = counts.AddOrUpdate((account, day), 1, (_, v) => v + 1);
        if (n <= PaymentRequestRules.MaxAnalysesPerDay) return true;
        counts.AddOrUpdate((account, day), 0, (_, v) => v - 1);
        return false;
    }
}
