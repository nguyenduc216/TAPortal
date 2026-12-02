using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;

namespace TACustomerPortal.Web.Services;

/// <summary>
/// The picture captcha of the public invoice lookup (/pay, operator 2026-12-02: "bổ sung captcha khi bấm tải hóa đơn để
/// tránh bot"). Drawn here, no outside service: 5 characters that cannot be mistaken for each other on a noisy picture. The
/// answer travels in a protected cookie (expires after <see cref="Lifetime"/>), and each challenge is accepted once.
/// </summary>
public sealed class PayCaptcha(IDataProtectionProvider protection, IMemoryCache used, TimeProvider clock)
{
    public const string Cookie = "cp_pay_captcha";
    public const int Length = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private readonly IDataProtector protector = protection.CreateProtector("TACustomerPortal.PayCaptcha.v1");

    /// <summary>A new challenge: the PNG to show and the protected value for the cookie.</summary>
    public (byte[] Png, string Cookie) Create()
    {
        var answer = new string(Enumerable.Range(0, Length).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var expires = clock.GetUtcNow().Add(Lifetime).ToUnixTimeSeconds();
        return (Draw(answer), protector.Protect($"{id}|{expires}|{Hash(id, answer)}"));
    }

    /// <summary>True once for a right answer within its lifetime; a used or expired challenge never passes again.</summary>
    public bool Check(string? cookie, string? answer)
    {
        if (string.IsNullOrEmpty(cookie) || string.IsNullOrWhiteSpace(answer)) return false;
        string plain;
        try { plain = protector.Unprotect(cookie); }
        catch (CryptographicException) { return false; }
        var parts = plain.Split('|');
        if (parts.Length != 3 || !long.TryParse(parts[1], out var expires)) return false;
        var now = clock.GetUtcNow();
        if (now.ToUnixTimeSeconds() > expires) return false;
        // One try per challenge, right or wrong: a bot cannot keep guessing against the same picture.
        var key = "pay-captcha:" + parts[0];
        if (used.TryGetValue(key, out _)) return false;
        used.Set(key, true, DateTimeOffset.FromUnixTimeSeconds(expires).AddMinutes(1));
        var given = Hash(parts[0], answer.Trim().ToUpperInvariant().Replace(" ", ""));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(given), Encoding.ASCII.GetBytes(parts[2]));
    }

    private static string Hash(string id, string answer) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id + ":" + answer)));

    private static byte[] Draw(string text)
    {
        const int width = 180, height = 60;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var g = surface.Canvas;
        g.Clear(new SKColor(248, 250, 252));
        int R(int max) => RandomNumberGenerator.GetInt32(max);
        using var line = new SKPaint { IsAntialias = true, StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke };
        for (var i = 0; i < 7; i++)
        {
            line.Color = new SKColor((byte)(100 + R(100)), (byte)(110 + R(100)), (byte)(130 + R(100)));
            g.DrawLine(R(width), R(height), R(width), R(height), line);
        }
        using var dot = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 160; i++)
        {
            dot.Color = new SKColor((byte)(120 + R(120)), (byte)(120 + R(120)), (byte)(120 + R(120)));
            g.DrawCircle(R(width), R(height), 1, dot);
        }
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default;
        using var font = new SKFont(typeface, 34);
        using var ink = new SKPaint { IsAntialias = true };
        for (var i = 0; i < text.Length; i++)
        {
            ink.Color = new SKColor((byte)(15 + R(60)), (byte)(23 + R(60)), (byte)(42 + R(90)));
            g.Save();
            var x = 16 + i * 31 + R(6);
            var y = 42 + R(8);
            g.RotateDegrees(R(36) - 18, x + 10, y - 12);
            g.DrawText(text[i].ToString(), x, y, font, ink);
            g.Restore();
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }
}
