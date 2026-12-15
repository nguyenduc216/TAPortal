using System.Globalization;
using System.Text;

namespace TAPortal.Integrations.Notifications;

/// <summary>
/// Operator 2026-12-15: a name for a ZNS "customer_name" parameter (Zalo allows 30 characters). A longer name has its common words
/// abbreviated one rule at a time ("CÔNG TY" → "CTY", "TRÁCH NHIỆM HỮU HẠN" → "TNHH", "CÔNG NGHỆ" → "CN" …) until it fits;
/// only when that is not enough is it cut, at a word boundary when one is close. A name that fits is sent as it is.
/// </summary>
public static class ZnsName
{
    public const int Max = 30;

    /// <summary>Phrases (without accents, upper case) and their abbreviation, in the order they are tried: the legal form first.</summary>
    public static readonly IReadOnlyList<(string Phrase, string Short)> Rules =
    [
        ("TRACH NHIEM HUU HAN", "TNHH"),
        ("MOT THANH VIEN", "MTV"),
        ("CO PHAN", "CP"),
        ("CONG TY", "CTY"),
        ("DOANH NGHIEP TU NHAN", "DNTN"),
        ("HO KINH DOANH", "HKD"),
        ("XUAT NHAP KHAU", "XNK"),
        ("THUONG MAI", "TM"),
        ("DICH VU", "DV"),
        ("SAN XUAT", "SX"),
        ("CONG NGHE", "CN"),
        ("DAU TU", "ĐT"),
        ("XAY DUNG", "XD"),
        ("PHAT TRIEN", "PT"),
        ("VAN TAI", "VT"),
        ("KY THUAT", "KT"),
        ("GIAI PHAP", "GP"),
        ("TU VAN", "TV"),
        ("CHI NHANH", "CN"),
        ("VIET NAM", "VN"),
    ];

    public static string Short(string? name, string fallback = "Quý khách", int max = Max)
    {
        var words = (name ?? "").Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0) return fallback;
        foreach (var (phrase, abbreviation) in Rules)
        {
            if (Length(words) <= max) break;
            var parts = phrase.Split(' ');
            for (var i = 0; i + parts.Length <= words.Count; i++)
            {
                if (!parts.Select((p, k) => Plain(words[i + k]) == p).All(x => x)) continue;
                words.RemoveRange(i, parts.Length);
                words.Insert(i, abbreviation);
            }
        }
        var text = string.Join(' ', words);
        if (text.Length <= max) return text;
        var cut = text[..max];
        var space = cut.LastIndexOf(' ');
        return (space >= max / 2 ? cut[..space] : cut).TrimEnd();
    }

    private static int Length(List<string> words) => words.Sum(w => w.Length) + words.Count - 1;

    /// <summary>The word without accents, in upper case ("Công" → "CONG", "Đầu" → "DAU").</summary>
    private static string Plain(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (var ch in word.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }
}
