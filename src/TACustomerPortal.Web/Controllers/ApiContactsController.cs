using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 6 follow-up (operator 2026-12-03): the company's customers (buyers) for the API, so an order can
/// carry its contactId and be collected later in a payment collection. Read only; buyers are managed in "Khách hàng".
/// </summary>
[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("api/v1/contacts")]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("api")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ApiContactsController(IApiKeyStore keys, IPaymentStore store) : ApiControllerBase(keys)
{
    [HttpGet]
    public async Task<IActionResult> List(string? q, int take = 100)
    {
        if (await CallerAsync() is not { } caller) return Denied;
        var term = q?.Trim();
        var list = (await store.ContactsAsync(caller.CustomerId))
            .Where(c => string.IsNullOrEmpty(term) || Has(c.Code, term) || Has(c.Name, term) || Has(c.TaxCode, term) || Has(c.Phone, term))
            .OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase).Take(Math.Clamp(take, 1, 500))
            .Select(c => new { id = c.Id, code = c.Code, name = c.Name, taxCode = c.TaxCode, isActive = c.IsActive }).ToList();
        return Ok(new { data = list });
    }

    private static bool Has(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}
