using System.Runtime.CompilerServices;

namespace TACustomerPortal.Tests;

internal static class TestDefaults
{
    /// <summary>
    /// The sign-in captcha (LOGIN-CAPTCHA, operator 2026-12-07) is on by default in both portals. The older sign-in tests post
    /// username and password only, so it is turned off here for every test host (environment variables are read by every
    /// WebApplicationFactory); <c>SafeLoginCaptchaTests</c> turns it back on with in-memory configuration, which wins.
    /// </summary>
    [ModuleInitializer]
    internal static void Initialize() => Environment.SetEnvironmentVariable("LoginCaptcha__Required", "false");
}
