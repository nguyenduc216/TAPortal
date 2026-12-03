using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TACustomerPortal.Web.Controllers;

/// <summary>
/// SERVICE-PACKAGES phase 6 follow-up (operator 2026-12-03): the public API and webhook reference ("Tài liệu API"), readable
/// without signing in so a company's developer (or a company choosing a plan) can read it. Static content only.
/// </summary>
[AllowAnonymous]
public sealed class ApiDocsController : Controller
{
    [HttpGet("tai-lieu-api")]
    public IActionResult Index()
    {
        ViewData["ApiBase"] = $"{Request.Scheme}://{Request.Host}/api/v1";
        return View();
    }
}
