extern alias admin;

using S = admin::TAPortal.Web.Services;

namespace TACustomerPortal.Tests;

// "Bài soạn sẵn → Soạn thêm bài từ tin tức": the news plan, the library entry built from an AI article and the App_Data folder.
public sealed class SafePostLibraryAiTests
{
    [Fact]
    public void NewsPlanKeepsSummariesOnlyWithALinkAndValidCategories()
    {
        var topics = S.WebsiteAiPrompt.ParsePlan("""
            Đây là kết quả: {"topics": [
              {"kind":"summary","topic":"Nghị định mới về hóa đơn","angle":"Doanh nghiệp cần làm gì","category":"hoa-don-dien-tu",
               "sourceUrl":"https://baochinhphu.vn/bai-1.htm","sourceName":"Báo Chính phủ","sourcePublishedOn":"2026-11-20"},
              {"kind":"summary","topic":"Tin không có đường dẫn","angle":"","category":"khong-co","sourceUrl":"javascript:alert(1)","sourceName":"","sourcePublishedOn":"x"},
              {"kind":"own","topic":"  ","angle":"","category":"thue","sourceUrl":"","sourceName":"","sourcePublishedOn":""}
            ]}
            """);
        Assert.Equal(2, topics.Count);
        var first = topics[0];
        Assert.Equal(TAWebsite.Core.Data.PostSource.Summary, first.Kind);
        Assert.Equal("https://baochinhphu.vn/bai-1.htm", first.SourceUrl);
        Assert.Equal(new DateTime(2026, 11, 20), first.SourcePublishedOn);
        Assert.Equal("hoa-don-dien-tu", first.Category);
        var second = topics[1];
        Assert.Equal(TAWebsite.Core.Data.PostSource.Own, second.Kind);                 // summary without a usable link → own article
        Assert.Null(second.SourceUrl);
        Assert.Null(second.SourcePublishedOn);
        Assert.Equal(S.WebsiteAiPrompt.Categories[0], second.Category);
        Assert.Throws<S.WebsiteAiException>(() => S.WebsiteAiPrompt.ParsePlan("không có JSON"));
        Assert.Throws<S.WebsiteAiException>(() => S.WebsiteAiPrompt.ParsePlan("{\"x\": 1}"));
    }

    [Fact]
    public void NewsPlanPromptListsExistingTitlesAndAsksForTheCount()
    {
        var user = S.WebsiteAiPrompt.PlanUser(5, ["Bài A", "Bài A", " ", "Bài B"]);
        Assert.Contains("đúng 5 chủ đề", user);
        Assert.Single(user.Split('\n'), l => l.Trim() == "- Bài A");
        Assert.Contains("- Bài B", user);
        Assert.Contains("30/11/2026", S.WebsiteAiPrompt.PlanSystem(new DateTime(2026, 11, 30)));
        Assert.True(S.WebsiteAiPrompt.PlanSchema().ContainsKey("properties"));
    }

    [Fact]
    public void AiArticleBecomesALibraryEntryWithAFreeSlugAndItsSource()
    {
        var article = new S.WebsiteAiArticle("Hóa đơn điện tử 2027", "hoa-don-dien-tu-2027", "Tóm tắt", "hoa-don-dien-tu", "hóa đơn", "SEO", "Mô tả",
            "<p class=\"lead\">Nội dung</p>", null, "Tác giả", null, ["Nguồn – https://a.vn/x"], ["Điểm cần rà"]);
        var at = new DateTime(2026, 11, 30, 3, 0, 0, DateTimeKind.Utc);
        var summaryTopic = new S.LibraryTopic(TAWebsite.Core.Data.PostSource.Summary, "Chủ đề", "https://baochinhphu.vn/bai-1.htm", "Báo Chính phủ",
            new DateTime(2026, 11, 20), "hoa-don-dien-tu", null);
        var post = S.WebsiteAiWriter.ToLibraryPost(article, summaryTopic, 31, ["hoa-don-dien-tu-2027"], at);
        Assert.Equal(31, post.Order);
        Assert.Equal("hoa-don-dien-tu-2027-2", post.Slug);
        Assert.Equal("Báo Chính phủ", post.SourceName);
        Assert.Equal("https://baochinhphu.vn/bai-1.htm", post.SourceUrl);
        Assert.Equal(new DateTime(2026, 11, 20), post.SourcePublishedOn);
        Assert.Equal("Tác giả", post.SourceAuthor);
        Assert.NotNull(post.Origin);
        Assert.True(post.IsGenerated);
        Assert.Equal(["Điểm cần rà"], post.Uncertain);

        var own = S.WebsiteAiWriter.ToLibraryPost(article, summaryTopic with { Kind = TAWebsite.Core.Data.PostSource.Own }, 32, [], at);
        Assert.Equal("hoa-don-dien-tu-2027", own.Slug);
        Assert.Null(own.Origin);
        Assert.Null(own.SourceUrl);
    }

    [Fact]
    public void GeneratedArticlesAreStoredLoadedAndDiscardedInTheirFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ta-postlib-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new S.PostLibraryFolder(dir);
            Assert.Empty(folder.Load());
            var at = new DateTime(2026, 11, 30, 3, 0, 0, DateTimeKind.Utc);
            var post = new S.LibraryPost(31, "bai-moi", "Bài mới có dấu tiếng Việt", "Tóm tắt", "thue", "thuế", "SEO", "Mô tả", "<p>Nội dung</p>",
                ["Nguồn – https://a.vn/x"], ["Cần rà"], TAWebsite.Core.Data.PostSource.Summary, "Báo A", "https://a.vn/x", null, new DateTime(2026, 11, 20), at);
            folder.Save(post, []);
            Assert.True(File.Exists(Path.Combine(dir, "031-bai-moi.json")));
            Assert.Contains("Bài mới có dấu tiếng Việt", File.ReadAllText(Path.Combine(dir, "031-bai-moi.json")));   // readable on the server
            var loaded = Assert.Single(folder.Load());
            Assert.Equal(post.Title, loaded.Title);
            Assert.Equal(at, loaded.GeneratedAtUtc);
            Assert.Equal("https://a.vn/x", loaded.Origin?.Url);
            Assert.Equal(["Cần rà"], loaded.Uncertain);

            Assert.Throws<InvalidOperationException>(() => folder.Save(post with { Order = 40 }, folder.Load()));        // same slug
            Assert.Throws<InvalidOperationException>(() => folder.Save(post with { Slug = "khac" }, folder.Load()));      // same order
            Assert.Throws<InvalidOperationException>(() => folder.Save(post with { Order = 41, Slug = "../x" }, []));     // never outside the folder

            File.WriteAllText(Path.Combine(dir, "099-hong.json"), "{ không phải json");
            Assert.Single(folder.Load());                                                                                 // broken file skipped
            Assert.False(folder.Delete("khong-co"));
            Assert.True(folder.Delete("bai-moi"));
            Assert.Empty(folder.Load());
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void LibraryBatchesRunOneAtATimeWithAllowedCounts()
    {
        var jobs = new S.PostLibraryAiJobs();
        var actor = Guid.NewGuid();
        var first = jobs.Enqueue(actor, 7);
        Assert.Equal(5, first.Count);                                     // only 3, 5 or 10
        Assert.Same(first, jobs.Enqueue(Guid.NewGuid(), 10));            // a running batch is returned, not a second one
        Assert.Same(first, jobs.Running);
        first.State = S.PostLibraryAiJobState.Done;
        var second = jobs.Enqueue(actor, 10);
        Assert.NotSame(first, second);
        Assert.Equal(10, second.Count);
        Assert.Same(second, jobs.Find(second.Id));
    }
}
