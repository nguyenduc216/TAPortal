using System.Reflection;
using System.Text.Json;

namespace TAPortal.Web.Services;

// Ready-written articles shipped with the Portal (Content/post-library/*.json, embedded). Staff add them to the website as
// drafts from "Bài viết → Bài soạn sẵn", review, then publish; nothing reaches the public site without that review.
// Sources and Uncertain are for the reviewer only (shown on the library page, never saved to the article).
// "Soạn thêm bài từ tin tức" adds AI-written articles at run time; they are JSON files in <content root>/App_Data/post-library
// (kept by the deploy) with GeneratedAtUtc set, and appear in the same list after the shipped ones.
public sealed record LibraryPost(int Order, string Slug, string Title, string Summary, string Category, string Tags, string SeoTitle, string SeoDescription,
    string BodyHtml, IReadOnlyList<string>? Sources = null, IReadOnlyList<string>? Uncertain = null,
    byte SourceKind = 0, string? SourceName = null, string? SourceUrl = null, string? SourceAuthor = null, DateTime? SourcePublishedOn = null,
    DateTime? GeneratedAtUtc = null)
{
    /// <summary>Written by "Soạn thêm bài từ tin tức" (stored in App_Data), not shipped with the Portal.</summary>
    public bool IsGenerated => GeneratedAtUtc is not null;

    /// <summary>The source shown on the website ("Tổng hợp từ …"); null for T.A's own articles.</summary>
    public TAWebsite.Core.Data.PostSource? Origin => TAWebsite.Core.Data.PostSource.From(SourceKind, SourceName, SourceUrl, SourceAuthor, SourcePublishedOn);
}

public static class PostLibrary
{
    public const string Author = "Ban chuyên môn T.A";
    private const string ResourcePrefix = "TAPortal.postlib.";

    public static readonly IReadOnlyList<(string Slug, string Name)> Categories =
    [
        ("ke-toan-doanh-nghiep", "Kế toán doanh nghiệp"),
        ("thue", "Thuế"),
        ("hoa-don-dien-tu", "Hóa đơn điện tử"),
        ("ho-kinh-doanh", "Hộ kinh doanh"),
        ("doanh-nghiep-moi", "Doanh nghiệp mới")
    ];

    private static readonly Lazy<IReadOnlyList<LibraryPost>> Shipped = new(Load);
    private static readonly object GeneratedGate = new();
    private static PostLibraryFolder? generatedFolder;
    private static IReadOnlyList<LibraryPost>? generated;

    /// <summary>Shipped articles followed by the generated ones, by Order.</summary>
    public static IReadOnlyList<LibraryPost> All
    {
        get
        {
            var extra = Generated();
            return extra.Count == 0 ? Shipped.Value : Shipped.Value.Concat(extra).OrderBy(p => p.Order).ToList();
        }
    }

    /// <summary>Folder of the generated articles (set once at startup); null = none are loaded or saved.</summary>
    public static void UseGeneratedFolder(string? folder)
    {
        lock (GeneratedGate) { generatedFolder = string.IsNullOrWhiteSpace(folder) ? null : new PostLibraryFolder(folder); generated = null; }
    }

    public static int NextOrder => All.Count == 0 ? 1 : All.Max(p => p.Order) + 1;

    /// <summary>Stores a generated article. Order and Slug must be unique in the library.</summary>
    public static void SaveGenerated(LibraryPost post)
    {
        lock (GeneratedGate)
        {
            var folder = generatedFolder ?? throw new InvalidOperationException("Chưa cấu hình thư mục lưu bài soạn sẵn.");
            folder.Save(post, All);
            generated = null;
        }
    }

    /// <summary>Removes a generated article from the library (the website post, if it was added, is not touched).</summary>
    public static bool DeleteGenerated(string slug)
    {
        lock (GeneratedGate)
        {
            if (generatedFolder?.Delete(slug) != true) return false;
            generated = null;
            return true;
        }
    }

    private static IReadOnlyList<LibraryPost> Generated()
    {
        lock (GeneratedGate)
        {
            if (generated is not null) return generated;
            if (generatedFolder is null) return generated = [];
            var shipped = Shipped.Value.Select(p => p.Slug).ToHashSet(StringComparer.Ordinal);
            return generated = generatedFolder.Load().Where(p => !shipped.Contains(p.Slug)).ToList();
        }
    }

    public static string CategoryName(string slug) => Categories.FirstOrDefault(c => c.Slug == slug).Name ?? slug;

    public static LibraryPost? Find(string? slug) => All.FirstOrDefault(p => p.Slug == slug);

    /// <summary>The cover photo shipped for the article (JPEG 960x540), or null.</summary>
    public static byte[]? Cover(int order)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"TAPortal.postcover.{order:00}.jpg");
        if (stream is null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>Version of the shipped cover set; bump it whenever the photos in Content/post-library/covers are replaced.</summary>
    public const int CoverVersion = 2;

    /// <summary>Media-library file name of the shipped cover, e.g. bai-07-slug-v2.jpg (version 1 had no suffix).</summary>
    public static string CoverFileName(LibraryPost post) => $"bai-{post.Order:00}-{post.Slug}-v{CoverVersion}.jpg";

    /// <summary>True when the file name is a cover shipped for this article in an earlier version of the cover set.</summary>
    public static bool IsOldCoverName(LibraryPost post, string fileName)
    {
        var stem = $"bai-{post.Order:00}-{post.Slug}";
        if (string.Equals(fileName, stem + ".jpg", StringComparison.OrdinalIgnoreCase)) return true;
        for (var v = 2; v < CoverVersion; v++)
            if (string.Equals(fileName, $"{stem}-v{v}.jpg", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Publication times spread over the last <paramref name="days"/> days (Vietnam time): working days, office hours, in the
    /// past, and never before the day after the original article for a cited summary. Deterministic for the same input.
    /// </summary>
    public static IReadOnlyDictionary<string, DateTime> Schedule(IReadOnlyList<LibraryPost> posts, DateTime nowVn, int days = 45, int seed = 20261117)
    {
        var random = new Random(seed);
        var end = nowVn.AddHours(-2);
        var start = nowVn.Date.AddDays(-days);
        var workdays = Enumerable.Range(0, days + 1).Select(i => start.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
        DateTime At(DateTime day) => day.AddMinutes(7 * 60 + 45 + random.Next(0, 9 * 60 + 30));   // 07:45 – 17:15
        var slots = posts.Select(_ => At(workdays[random.Next(workdays.Count)])).Where(t => t <= end).ToList();
        while (slots.Count < posts.Count) slots.Add(At(workdays[random.Next(workdays.Count / 2)]));
        var result = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        // Cited summaries with the latest original first, so they get the late slots they need.
        foreach (var post in posts.OrderByDescending(p => p.Origin?.PublishedOn ?? DateTime.MinValue).ThenBy(p => p.Order))
        {
            var earliest = post.Origin?.PublishedOn?.Date.AddDays(1) ?? DateTime.MinValue;
            var fitting = slots.Where(s => s >= earliest).ToList();
            DateTime slot;
            if (fitting.Count > 0) { slot = fitting[random.Next(fitting.Count)]; slots.Remove(slot); }
            else { slot = earliest.AddHours(9).AddMinutes(random.Next(0, 240)); if (slot > end) slot = end; slots.RemoveAt(0); }
            result[post.Slug] = slot;
        }
        return result;
    }

    /// <summary>"Tên nguồn – https://…" → (label, url); url is null unless it is an http(s) link.</summary>
    public static (string Label, string? Url) SplitSource(string source)
    {
        var at = source.LastIndexOf(" – http", StringComparison.Ordinal);
        if (at < 0) at = source.LastIndexOf(" - http", StringComparison.Ordinal);
        if (at < 0) return (source, null);
        var url = source[(at + 3)..].Trim();
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? (source[..at].Trim(), url) : (source, null);
    }

    public static string Host(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : "";

    private static IReadOnlyList<LibraryPost> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var list = new List<LibraryPost>();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = asm.GetManifestResourceStream(name)!;
            list.Add(JsonSerializer.Deserialize<LibraryPost>(stream, options) ?? throw new InvalidDataException(name));
        }
        return list.OrderBy(p => p.Order).ToList();
    }
}

/// <summary>Generated library articles as JSON files in one folder (one file per article, written atomically).</summary>
public sealed class PostLibraryFolder(string path)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Path { get; } = path;

    /// <summary>The articles by Order; unreadable files and repeated slugs are skipped.</summary>
    public IReadOnlyList<LibraryPost> Load()
    {
        if (!Directory.Exists(Path)) return [];
        var list = new List<LibraryPost>();
        foreach (var file in Directory.GetFiles(Path, "*.json").Order(StringComparer.Ordinal))
            if (Read(file) is { } post && list.All(p => p.Slug != post.Slug))
                list.Add(post.GeneratedAtUtc is null ? post with { GeneratedAtUtc = File.GetLastWriteTimeUtc(file) } : post);
        return list.OrderBy(p => p.Order).ToList();
    }

    /// <summary>Writes the article; refuses an Order or Slug already in <paramref name="library"/>.</summary>
    public void Save(LibraryPost post, IEnumerable<LibraryPost> library)
    {
        if (post.Slug.Length == 0 || post.Slug.Any(c => !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')))
            throw new InvalidOperationException("Đường dẫn bài soạn sẵn không hợp lệ.");
        if (library.Any(p => p.Slug == post.Slug || p.Order == post.Order)) throw new InvalidOperationException("Bài soạn sẵn đã có đường dẫn hoặc số thứ tự này.");
        Directory.CreateDirectory(Path);
        var file = System.IO.Path.Combine(Path, $"{post.Order:000}-{post.Slug}.json");
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(post with { GeneratedAtUtc = post.GeneratedAtUtc ?? DateTime.UtcNow }, Json));
        File.Move(temp, file, true);
    }

    public bool Delete(string slug)
    {
        if (!Directory.Exists(Path)) return false;
        foreach (var file in Directory.GetFiles(Path, "*.json"))
        {
            if (Read(file)?.Slug != slug) continue;
            File.Delete(file);
            return true;
        }
        return false;
    }

    private static LibraryPost? Read(string file)
    {
        try { return JsonSerializer.Deserialize<LibraryPost>(File.ReadAllText(file), Json); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}
