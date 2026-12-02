using Microsoft.Extensions.Configuration;

namespace TAPortal.Integrations.Notifications;

/// <summary>
/// The address of the public payment pages (/pay/…) in every link sent to buyers: Zalo messages, copied links and QR
/// pictures (operator 2026-12-02: always app.hoadontudong.vn, whichever address the seller signed in on).
/// CustomerPortal:PublicBaseUrl overrides it.
/// </summary>
public static class PublicPayLinks
{
    public const string DefaultBase = "https://app.hoadontudong.vn";

    public static string Base(IConfiguration? configuration) =>
        (configuration?["CustomerPortal:PublicBaseUrl"] is { Length: > 0 } u ? u : DefaultBase).TrimEnd('/');

    /// <summary>The base followed by a site path ("/pay/abc"); null stays null.</summary>
    public static string? Url(IConfiguration? configuration, string? path) => path is null ? null : Base(configuration) + path;
}
