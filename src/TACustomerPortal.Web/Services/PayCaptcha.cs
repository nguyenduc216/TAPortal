using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// The picture captcha of the public invoice lookup (/pay, operator 2026-12-02: "bổ sung captcha khi bấm tải hóa đơn để
/// tránh bot"). The drawing and checking live in <see cref="ImageCaptcha"/> (shared with the sign-in captcha since 2026-12-07);
/// the protector purpose and cookie name are unchanged, so challenges issued before that move still pass.
/// </summary>
public sealed class PayCaptcha(IDataProtectionProvider protection, IMemoryCache used, TimeProvider clock)
    : ImageCaptcha(protection.CreateProtector("TACustomerPortal.PayCaptcha.v1"), used, clock, "pay-captcha:")
{
    public const string Cookie = "cp_pay_captcha";
}

/// <summary>The picture captcha of the sign-in page (operator 2026-12-07: "thêm captcha, nhập captcha vào lúc đăng nhập").</summary>
public sealed class LoginCaptcha(IDataProtectionProvider protection, IMemoryCache used, TimeProvider clock)
    : ImageCaptcha(protection.CreateProtector("TACustomerPortal.LoginCaptcha.v1"), used, clock, "login-captcha:");
