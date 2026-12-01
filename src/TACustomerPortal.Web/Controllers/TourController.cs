using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// Page guides (cp-tour.js) marked as read for the signed-in account (operator 2026-12-01: once marked, a guide never opens by
/// itself again, on any device). Called by cp-tour.js with the page's antiforgery token.
/// </summary>
public sealed partial class TourController(ICurrentCustomerContext customer, ITourReadStore reads) : CustomerAreaController(customer)
{
    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex TourId();

    [HttpGet]
    public async Task<IActionResult> Reads()
    {
        if (await Current() is null) return Unauthorized();
        return Json(await reads.ReadAsync(Actor, HttpContext.RequestAborted));
    }

    [HttpPost]
    public async Task<IActionResult> Read(string? id)
    {
        if (await Current() is null) return Unauthorized();
        if (id is null || !TourId().IsMatch(id)) return BadRequest();
        await reads.MarkAsync(Actor, id, HttpContext.RequestAborted);
        return NoContent();
    }
}
