using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 6 (operator 2026-12-03): what every company API controller shares: the caller from the key in
/// X-Api-Key (or "Authorization: Bearer"), and errors as {"error": "..."}. Each controller still declares its own
/// [AllowAnonymous], [IgnoreAntiforgeryToken], rate limit and route, so the anonymous-endpoint review sees them.
/// </summary>
public abstract class ApiControllerBase(IApiKeyStore keys) : ControllerBase
{
    private IActionResult denied = new StatusCodeResult(401);

    /// <summary>The answer when <see cref="CallerAsync"/> returned null: 401 (no or bad key) or 403 (plan without API).</summary>
    protected IActionResult Denied => denied;

    protected async Task<ApiCaller?> CallerAsync()
    {
        var header = Request.Headers[ApiKeyRules.Header].FirstOrDefault()
            ?? (Request.Headers.Authorization.FirstOrDefault() is { } auth && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth[7..] : null);
        var (result, caller) = await keys.AuthenticateAsync(header);
        denied = result switch
        {
            ApiAuthResult.NoFeature => Error(403, "Gói dịch vụ hiện tại không có API. Nâng lên gói Doanh nghiệp để dùng API."),
            _ => Error(401, "Khóa API không hợp lệ hoặc đã bị thu hồi (header X-Api-Key).")
        };
        return result == ApiAuthResult.Ok ? caller : null;
    }

    protected ObjectResult Error(int status, string message) => StatusCode(status, new { error = message });
}
