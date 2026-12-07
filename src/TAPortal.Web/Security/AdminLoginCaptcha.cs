using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using TAPortal.Shared;

namespace TAPortal.Web.Security;

/// <summary>The picture captcha of the Admin sign-in page (operator 2026-12-07: "thêm captcha, nhập captcha vào lúc đăng nhập").</summary>
public sealed class AdminLoginCaptcha(IDataProtectionProvider protection, IMemoryCache used, TimeProvider clock)
    : ImageCaptcha(protection.CreateProtector("TAPortal.Web.LoginCaptcha.v1"), used, clock, "admin-login-captcha:");
