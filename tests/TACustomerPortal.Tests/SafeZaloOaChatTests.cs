using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TAPortal.Integrations.Notifications;

namespace TACustomerPortal.Tests;

// Operator 2026-12-01: T.A's Zalo OA answers a buyer who sends an order code with the order's QR picture, and sends later orders
// of the same phone to that chat while Zalo allows it (7 days). No SQL, no Zalo.
public sealed class SafeZaloOaChatTests
{
    private static readonly Guid Actor = Guid.Parse("c0000000-0000-0000-0000-00000000000e");
    private const string AppId = "2950270753869364218", OaKey = "oa-secret-key";

    [Theory]
    [InlineData("DH261201-0002", "DH261201-0002")]
    [InlineData("mã đơn dh2612010002 nhé", "DH261201-0002")]
    [InlineData("DH 261201 - 0002", "DH261201-0002")]
    [InlineData("XDH261201-0002", null)]
    [InlineData("DH26120-0002", null)]
    [InlineData("xin chào", null)]
    public void AnOrderCodeIsReadFromTheChatText(string text, string? code) => Assert.Equal(code, ZaloOaChatText.OrderCode(text));

    [Fact]
    public void TheSignatureAndTheEventAreReadAsZaloSendsThem()
    {
        const string body = """{"app_id":"2950270753869364218","user_id_by_app":"1","event_name":"user_send_text","timestamp":"1764560000000","sender":{"id":"8812345678901234567"},"recipient":{"id":"4423143745160052600"},"message":{"text":"DH261201-0002","msg_id":"abc123"}}""";
        var mac = ZaloOaSignature.Mac(AppId, body, "1764560000000", OaKey);
        Assert.True(ZaloOaSignature.Verify(AppId, body, "1764560000000", OaKey, "mac=" + mac));
        Assert.False(ZaloOaSignature.Verify(AppId, body, "1764560000000", "other", "mac=" + mac));
        Assert.False(ZaloOaSignature.Verify(AppId, body + " ", "1764560000000", OaKey, "mac=" + mac));
        var e = ZaloOaEvent.Parse(body)!;
        Assert.Equal(("user_send_text", "8812345678901234567", "abc123", "DH261201-0002"), (e.EventName, e.UserId, e.MessageId, e.Text));
        Assert.NotEqual("4423143745160052600", e.UserId);                                  // the user, never the OA

        var follow = ZaloOaEvent.Parse("""{"app_id":"1","event_name":"follow","timestamp":"2","oa_id":"3","follower":{"id":"777"}}""")!;
        Assert.Equal(("follow", "777", null), (follow.EventName, follow.UserId, follow.Text));
        Assert.Null(ZaloOaEvent.Parse("not json"));
        Assert.Null(ZaloOaEvent.Parse("""{"event_name":"user_send_text"}"""));
    }

    [Fact]
    public void TheDomainVerifierPageCarriesOnlyAValidCode()
    {
        Assert.True(ZaloOaChatText.Interaction("user_send_text") && ZaloOaChatText.Interaction("follow") && ZaloOaChatText.Interaction("user_submit_info"));
        Assert.False(ZaloOaChatText.Interaction("user_received_message") || ZaloOaChatText.Interaction("user_seen_message") || ZaloOaChatText.Interaction("unfollow"));
        Assert.True(ZaloOaChatText.Verifier("ABcd12EF34gh_-x"));
        Assert.False(ZaloOaChatText.Verifier("<script>"));
        Assert.Contains("content=\"ABcd12\"", ZaloOaChatText.VerifierPage("ABcd12"));
        Assert.Contains("Mã xác thực domain Zalo chỉ gồm", string.Join(" ", NotificationCatalog.Validate(NotificationChannelKind.ZaloOa,
            new Dictionary<string, string> { ["zaloVerifier"] = "a b" }, new Dictionary<string, string>(), false, NotificationScope.System)));
        var fields = NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.System).ToDictionary(f => f.Key);
        Assert.True(fields["oaSecretKey"].Secret);
        Assert.False(fields["zaloVerifier"].Secret);
        Assert.DoesNotContain(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer), f => f.Key is "oaSecretKey" or "zaloVerifier");
    }

    private sealed class ChatTransport : INotificationTransport
    {
        public List<(string User, string Text, string? Image)> Chats { get; } = [];
        public Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct) => Task.FromResult(new SendResult(true));
        public Task<SendResult> SendZaloChatAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl, CancellationToken ct)
        {
            Chats.Add((userId, text, imageUrl));
            return Task.FromResult(new SendResult(true, null, new() { ["appSecret"] = "s", ["refreshToken"] = "refresh-2", ["accessToken"] = "a2", ["oaSecretKey"] = OaKey }));
        }
        public Task<SendResult> RequestZaloUserInfoAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string title, string subtitle, string imageUrl, CancellationToken ct)
        {
            Chats.Add((userId, "ASK:" + title, imageUrl));
            return Task.FromResult(new SendResult(true));
        }
    }

    private sealed class MemoryChatStore : IZaloOaChatStore
    {
        public List<(long Id, ZaloOaEvent E, string? Result)> Events { get; } = [];
        public Dictionary<string, (string? Phone, DateTime Last)> Users { get; } = [];
        public List<ZaloOaOrder> Orders { get; } = [];
        public Dictionary<Guid, string> Sent { get; } = [];
        public DateTime Now { get; set; } = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

        public Task<bool> AddEventAsync(ZaloOaEvent e, CancellationToken ct = default)
        {
            if (e.MessageId is not null && Events.Any(x => x.E.MessageId == e.MessageId)) return Task.FromResult(false);
            Events.Add((Events.Count + 1, e, null));
            return Task.FromResult(true);
        }
        public Task<IReadOnlyList<ZaloOaPendingEvent>> PendingEventsAsync(int max, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaPendingEvent>>(Events.Where(x => x.Result is null).Select(x => new ZaloOaPendingEvent(x.Id, x.E.EventName, x.E.UserId, x.E.Text, Now)).ToList());
        public Task MarkEventAsync(long id, string result, CancellationToken ct = default)
        {
            var i = Events.FindIndex(x => x.Id == id);
            Events[i] = Events[i] with { Result = result };
            return Task.CompletedTask;
        }
        public Task UnlinkUserAsync(string userId, CancellationToken ct = default)
        {
            if (Users.TryGetValue(userId, out var u)) Users[userId] = (null, u.Last);
            return Task.CompletedTask;
        }
        public Task<bool> PhoneLinkedAsync(string phone, CancellationToken ct = default) =>
            Task.FromResult(NotificationCatalog.ZaloPhone(phone) is string p && Users.Values.Any(u => u.Phone == TemporaryPasswordZns.LocalPhone(p)));
        public Task<bool> AskedSinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult(Events.Any(x => x.E.UserId == userId && x.Result == ZaloOaChatText.AskedResult));
        public Task<string?> UserPhoneAsync(string userId, CancellationToken ct = default) => Task.FromResult(Users.TryGetValue(userId, out var u) ? u.Phone : null);
        public Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default)
        {
            Users[userId] = (Users.TryGetValue(userId, out var u) ? u.Phone : null, atUtc);
            return Task.CompletedTask;
        }
        public Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default)
        {
            Users[userId] = (phone, Users.TryGetValue(userId, out var u) ? u.Last : atUtc);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<ZaloOaOrder>> OpenOrdersAsync(string orderNo, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaOrder>>(Orders.Where(o => o.OrderNo == orderNo).ToList());
        public Task<IReadOnlyList<ZaloOaOrder>> NewOrdersAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaOrder>>(Orders.Where(o => !Sent.ContainsKey(o.OrderId)).ToList());
        public Task<IReadOnlyDictionary<string, string>> ChatUsersAsync(DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(Users.Where(u => u.Value.Phone is not null && u.Value.Last >= sinceUtc).ToDictionary(u => u.Value.Phone!, u => u.Key));
        public Task<bool> MarkOrderSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default) => Task.FromResult(Sent.TryAdd(orderId, userId));
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task AnOrderCodeIsAnsweredWithItsQrAndTheNextOrderGoesToTheSameChat()
    {
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CustomerPortal:PublicBaseUrl"] = "https://hoadon.example.vn/" }).Build(),
            NullLogger<ZaloOaChat>.Instance);

        const string body = """{"app_id":"2950270753869364218","event_name":"user_send_text","timestamp":"1764560000000","sender":{"id":"881"},"message":{"text":"Cho mình mã QR đơn DH2612010002","msg_id":"m1"}}""";
        var mac = "mac=" + ZaloOaSignature.Mac(AppId, body, "1764560000000", OaKey);
        Assert.False(await chat.ReceiveAsync(body, mac));                              // the OA Secret Key is not set yet

        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["sharedTaxCodes"] = "4020032682", ["oaSecretKey"] = OaKey, ["zaloVerifier"] = "ABcd12"
        }, [], Actor));
        Assert.Equal("ABcd12", (await chat.SettingsAsync())!.Verifier);
        Assert.False(await chat.ReceiveAsync(body, "mac=" + new string('0', 64)));
        Assert.True(await chat.ReceiveAsync(body, mac));
        Assert.True(await chat.ReceiveAsync(body, mac));                              // Zalo's retry is stored once
        Assert.Single(chats.Events);

        var order = new ZaloOaOrder(Guid.NewGuid(), Guid.NewGuid(), "DH261201-0002", "Tư vấn giải pháp T.A", 345_600m, 45_600m, "tok_1", "0912 345 678");
        chats.Orders.Add(order);
        // Order codes are guessable: an unlinked user naming one is asked to share their Zalo phone, and gets no QR.
        Assert.Equal(0, await chat.ProcessAsync());
        var ask = Assert.Single(transport.Chats);
        Assert.Equal(("881", "https://hoadon.example.vn/images/og-share.png"), (ask.User, ask.Image));
        Assert.StartsWith("ASK:", ask.Text);
        Assert.Null(chats.Users["881"].Phone);

        // Operator 2026-12-01: a first message without an order code (just signed up) also brings the card, once per 7 days.
        string Text(string user, string id, string text) => "{\"app_id\":\"2950270753869364218\",\"event_name\":\"user_send_text\",\"timestamp\":\"1764560000500\",\"sender\":{\"id\":\"" + user + "\"},\"message\":{\"text\":\"" + text + "\",\"msg_id\":\"" + id + "\"}}";
        foreach (var (id, words) in new[] { ("h1", "Xin chào"), ("h2", "Cảm ơn") })
        {
            var hello = Text("992", id, words);
            Assert.True(await chat.ReceiveAsync(hello, "mac=" + ZaloOaSignature.Mac(AppId, hello, "1764560000500", OaKey)));
        }
        Assert.Equal(0, await chat.ProcessAsync());
        Assert.Single(transport.Chats, c => c.User == "992" && c.Text.StartsWith("ASK:"));
        var follow = """{"app_id":"2950270753869364218","event_name":"follow","timestamp":"1764560000600","oa_id":"4423143745160052600","follower":{"id":"993"}}""";
        Assert.True(await chat.ReceiveAsync(follow, "mac=" + ZaloOaSignature.Mac(AppId, follow, "1764560000600", OaKey)));
        await chat.ProcessAsync();
        Assert.Single(transport.Chats, c => c.User == "993" && c.Text.StartsWith("ASK:"));

        // Zalo reports the phone the user shared: linked, and that phone's open order goes to the chat.
        var submit = """{"app_id":"2950270753869364218","event_name":"user_submit_info","timestamp":"1764560001000","sender":{"id":"881"},"info":{"name":"An","phone":"84912345678"}}""";
        Assert.True(await chat.ReceiveAsync(submit, "mac=" + ZaloOaSignature.Mac(AppId, submit, "1764560001000", OaKey)));
        Assert.Equal(1, await chat.ProcessAsync());
        var (user, text, image) = transport.Chats[^1];
        Assert.Equal(("881", "https://hoadon.example.vn/pay/tok_1/qr.png"), (user, image));
        Assert.Contains("DH261201-0002", text);
        Assert.Contains("300.000 ₫", text);                                                  // what is left to pay
        Assert.Equal("0912345678", chats.Users["881"].Phone);
        Assert.Equal("refresh-2", new SafeNotificationTests.PlainProtector().Unprotect(store.Rows[(NotificationScope.System, null, NotificationChannelKind.ZaloOa)].Secret)["refreshToken"]);
        Assert.Equal(0, await chat.ProcessAsync());                                         // the order is never sent again

        // A linked user naming another phone's order gets no QR.
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0009", Token = "tok_x", BuyerPhone = "0911111111" });
        var guess = body.Replace("DH2612010002", "DH261201-0009").Replace("m1", "m9");
        Assert.True(await chat.ReceiveAsync(guess, "mac=" + ZaloOaSignature.Mac(AppId, guess, "1764560000000", OaKey)));
        await chat.ProcessAsync();
        Assert.Equal((ZaloOaChatText.NotFound, (string?)null), (transport.Chats[^1].Text, transport.Chats[^1].Image));
        chats.Orders.RemoveAt(chats.Orders.Count - 1);

        // A new order for the same phone goes to the chat, once.
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0003", Token = "tok_2", BuyerPhone = "84912345678" });
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0004", Token = "tok_3", BuyerPhone = "0987654321" });   // nobody linked
        Assert.Equal(1, await chat.ProcessAsync());
        Assert.Equal("https://hoadon.example.vn/pay/tok_2/qr.png", transport.Chats[^1].Image);
        Assert.Equal(0, await chat.ProcessAsync());

        // Past Zalo's 7 days the chat is closed: nothing is sent.
        chats.Users["881"] = (chats.Users["881"].Phone, chats.Now.AddDays(-8));
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0005", Token = "tok_4" });
        Assert.Equal(0, await chat.ProcessAsync());

        // Any other message (T.A's own consultation chats) is not answered, but it reopens the chat: the waiting order's QR goes now.
        var other = body.Replace("Cho mình mã QR đơn DH2612010002", "Tư vấn thuế giúp tôi").Replace("m1", "m2");
        Assert.True(await chat.ReceiveAsync(other, "mac=" + ZaloOaSignature.Mac(AppId, other, "1764560000000", OaKey)));
        var count = transport.Chats.Count;
        Assert.Equal(1, await chat.ProcessAsync());
        Assert.Equal(count + 1, transport.Chats.Count);
        Assert.Equal("https://hoadon.example.vn/pay/tok_4/qr.png", transport.Chats[^1].Image);

        // Hóa đơn tự động reads the follow state by phone; unfollowing the OA forgets the phone.
        Assert.True(await chats.PhoneLinkedAsync("84912345678"));
        var unfollow = """{"app_id":"2950270753869364218","event_name":"unfollow","timestamp":"1764560009000","oa_id":"4423143745160052600","follower":{"id":"881"}}""";
        Assert.True(await chat.ReceiveAsync(unfollow, "mac=" + ZaloOaSignature.Mac(AppId, unfollow, "1764560009000", OaKey)));
        await chat.ProcessAsync();
        Assert.False(await chats.PhoneLinkedAsync("0912345678"));
    }

    // Operator 2026-12-01: "Quan tâm Zalo OA" is step 1 of the overview's first setup, once Hóa đơn tự động has an OA.
    [Fact]
    public async Task FollowingTheOaIsTheFirstSetupStepOnceThereIsAnOa()
    {
        Assert.DoesNotContain(TACustomerPortal.Web.Models.SetupProgress.Build(true, true, true, true, true, true, true, true).Steps, s => s.Key == "zalo");
        var todo = TACustomerPortal.Web.Models.SetupProgress.Build(true, true, true, true, true, true, true, true, zaloFollowed: false);
        Assert.Equal(("zalo", "Notifications"), (todo.Steps[0].Key, todo.Steps[0].Controller));
        Assert.Same(todo.Steps[0], todo.Next);
        Assert.True(TACustomerPortal.Web.Models.SetupProgress.Build(true, true, true, true, true, true, true, true, zaloFollowed: true).AllDone);

        var store = new SafeNotificationTests.MemoryNotificationStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), new ChatTransport(), TimeProvider.System);
        Assert.Null(await settings.SystemOaIdAsync());
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaId"] = "4423143745160052600"
        }, [], Actor));
        Assert.Equal("4423143745160052600", await settings.SystemOaIdAsync());
        Assert.Equal("https://zalo.me/4423143745160052600", TACustomerPortal.Web.Controllers.ZaloOaController.OaLink("4423143745160052600"));
        Assert.Contains("ID Zalo OA chỉ gồm chữ số.", NotificationCatalog.Validate(NotificationChannelKind.ZaloOa,
            new Dictionary<string, string> { ["oaId"] = "abc" }, new Dictionary<string, string>(), false, NotificationScope.System));

        // The page never names the company behind the OA (Hóa đơn tự động brand rule).
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Notifications", "_ZaloOaCards.cshtml"));
        Assert.DoesNotContain("T.A", view);
        Assert.Contains("data-cp-oa-copy", view);
        // One "Zalo" section in "Cài đặt thông báo", no menu entry of its own.
        Assert.Contains("_ZaloOaCards", File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Notifications", "Index.cshtml")));
        Assert.DoesNotContain("\"ZaloOa\", \"Index\"", File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Shared", "_Layout.cshtml")));
        // "Ứng dụng trên Zalo" shows the account's link with the OA too.
        var account = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Zalo", "Index.cshtml"));
        Assert.Contains("data-cp-zalo-oa-state", account);
        Assert.DoesNotContain("T.A", account);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
