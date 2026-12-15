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

    // Operator 2026-12-15: a buyer name over 30 characters (Zalo's limit for customer_name) has its common words abbreviated
    // instead of losing its end; a name that fits is sent as it is.
    [Theory]
    [InlineData("CONG TY TNHH CONG NGHỆ APPTECH", "CONG TY TNHH CONG NGHỆ APPTECH")]   // 30: fits
    [InlineData("CONG TY TNHH CONG NGHỆ APPTECH VN", "CTY TNHH CONG NGHỆ APPTECH VN")]
    [InlineData("CÔNG TY TRÁCH NHIỆM HỮU HẠN APPTECH", "CÔNG TY TNHH APPTECH")]
    [InlineData("Công ty Cổ phần Thương mại Dịch vụ Minh Anh", "CTY CP TM Dịch vụ Minh Anh")]
    [InlineData("Công ty TNHH An Phú", "Công ty TNHH An Phú")]
    [InlineData("  ", "Quý khách")]
    [InlineData("CONG TY TNHH MOT THANH VIEN DAU TU XAY DUNG PHAT TRIEN NHA HOANG GIA", "CTY TNHH MTV ĐT XD PT NHA")]
    public void LongBuyerNamesAreAbbreviatedForZns(string name, string expected)
    {
        var got = ZnsName.Short(name);
        Assert.Equal(expected, got);
        Assert.True(got.Length <= ZnsName.Max);
    }

    [Fact]
    public void TheTransferRequestSendsTheAbbreviatedName()
    {
        var o = new ZaloOaTransferOrder(Guid.NewGuid(), Guid.NewGuid(), "DH261210-0001", "0", 21_200_000, 0, "CONG TY TNHH CONG NGHỆ APPTECH VN", "0911222333", null, null, null, null, null);
        Assert.Equal("CTY TNHH CONG NGHỆ APPTECH VN", TransferRequestZns.Data(o, "0911222333", DateTime.UtcNow, content: true)["customer_name"]);
    }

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
        Assert.Equal("0912345678", ZaloOaChatText.PhoneIn("Số tôi: 0912 345 678 nhé"));
        Assert.Equal("+84912345678", ZaloOaChatText.PhoneIn("+84 912.345.678"));
        Assert.Null(ZaloOaChatText.PhoneIn("DH2612010002"));                                  // a transfer note is no phone
        Assert.Null(ZaloOaChatText.PhoneIn("091234567"));
        // Operator 2026-12-02: the syntax shown to customers is HD-<Zalo phone>; it is a phone, not a link code.
        Assert.Equal("0888578074", ZaloOaChatText.PhoneIn("HD-0888578074"));
        Assert.Equal("0888578074", ZaloOaChatText.PhoneIn("hd 0888578074"));
        Assert.Null(ZaloOaChatText.LinkCodeIn("HD-0888578074"));
        Assert.Equal("123456", ZaloOaChatText.OtpIn(" 123 456 "));
        Assert.Null(ZaloOaChatText.OtpIn("mã 123456"));
        Assert.Null(ZaloOaChatText.OtpIn("1234567"));
        Assert.True(ZaloOaChatText.Verifier("ABcd12EF34gh_-x"));
        Assert.False(ZaloOaChatText.Verifier("<script>"));
        Assert.Contains("content=\"ABcd12\"", ZaloOaChatText.VerifierPage("ABcd12"));
        Assert.Contains("Mã xác thực domain Zalo chỉ gồm", string.Join(" ", NotificationCatalog.Validate(NotificationChannelKind.ZaloOa,
            new Dictionary<string, string> { ["zaloVerifier"] = "a b" }, new Dictionary<string, string>(), false, NotificationScope.System)));
        var fields = NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.System).ToDictionary(f => f.Key);
        Assert.True(fields["oaSecretKey"].Secret);
        Assert.False(fields["zaloVerifier"].Secret);
        // Operator 2026-12-05: a company with its own OA may set its webhook key, OTP template and verifier; one sharing T.A's OA sets only its template.
        var company = NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer).ToDictionary(f => f.Key);
        Assert.True(company["oaSecretKey"].Secret && !company["oaSecretKey"].Required);
        Assert.False(company["otpTemplateId"].Required || company["zaloVerifier"].Required);
        Assert.DoesNotContain(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.Customer, sharedOa: true), f => f.Key is "oaSecretKey" or "zaloVerifier" or "otpTemplateId");
    }

    private sealed class ChatTransport : INotificationTransport
    {
        public List<(string User, string Text, string? Image)> Chats { get; } = [];
        /// <summary>ZNS sent (the OTP): phone, template, data.</summary>
        public List<(string Phone, string? Template, IReadOnlyDictionary<string, string>? Data)> Zns { get; } = [];
        /// <summary>Zalo refusing every ZNS (operator 2026-12-10: "Chỉ gửi qua ZNS" then falls back to the chat).</summary>
        public bool FailZns { get; set; }
        public Task<SendResult> SendAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, OutboxMessage message, CancellationToken ct)
        {
            if (FailZns) return Task.FromResult(new SendResult(false, "Zalo -124: no balance"));
            Zns.Add((message.Recipient, channel.Settings.GetValueOrDefault("templateId"), message.TemplateData));
            return Task.FromResult(new SendResult(true));
        }
        public Task<SendResult> SendZaloChatAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl, CancellationToken ct)
        {
            Chats.Add((userId, text, imageUrl));
            Buttons.Add([]);
            // Refreshed tokens: the OA's other secrets (its own OA Secret Key) are kept, as the real transport does.
            return Task.FromResult(new SendResult(true, null, new(secrets) { ["refreshToken"] = "refresh-2", ["accessToken"] = "a2" }));
        }
        /// <summary>Operator 2026-12-03: pictures uploaded to Zalo first (null id: not uploaded, the link is sent).</summary>
        public string? UploadId { get; set; }
        public List<string> Uploaded { get; } = [];
        public Task<(SendResult Result, string? AttachmentId)> UploadZaloImageAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string imageUrl, CancellationToken ct)
        {
            Uploaded.Add(imageUrl);
            return Task.FromResult<(SendResult, string?)>(UploadId is null ? (new SendResult(false, "no"), null) : (new SendResult(true), UploadId));
        }
        /// <summary>The buttons of each chat message (same order as <see cref="Chats"/>).</summary>
        public List<IReadOnlyList<ZaloOaButton>> Buttons { get; } = [];
        /// <summary>Zalo refusing messages with buttons: the plain fallback must follow.</summary>
        public bool RefuseButtons { get; set; }
        public Task<SendResult> SendZaloChatAsync(NotificationChannel channel, IReadOnlyDictionary<string, string> secrets, string userId, string text, string? imageUrl,
            IReadOnlyList<ZaloOaButton> buttons, CancellationToken ct)
        {
            if (buttons.Count == 0) return SendZaloChatAsync(channel, secrets, userId, text, imageUrl, ct);
            if (RefuseButtons) return Task.FromResult(new SendResult(false, "Zalo -201: buttons"));
            Chats.Add((userId, text, imageUrl));
            Buttons.Add(buttons);
            return Task.FromResult(new SendResult(true));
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
            Task.FromResult<IReadOnlyList<ZaloOaPendingEvent>>(Events.Where(x => x.Result is null).Select(x => new ZaloOaPendingEvent(x.Id, x.E.EventName, x.E.UserId, x.E.Text, Now, x.E.CustomerId)).ToList());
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
            Task.FromResult(NotificationCatalog.ZaloPhone(phone) is string p && Users.Any(u => System(u.Key) && u.Value.Phone == TemporaryPasswordZns.LocalPhone(p)));
        /// <summary>Operator 2026-12-05: the company whose own OA each Zalo user follows (absent: T.A's SYSTEM OA).</summary>
        public Dictionary<string, Guid> Owners { get; } = [];
        private bool System(string user) => !Owners.ContainsKey(user);
        public Dictionary<string, Guid> CompanyApps { get; } = [];
        public Dictionary<Guid, (string Name, string? TaxCode)> Companies { get; } = [];
        public Task<IReadOnlyList<Guid>> CompaniesByAppIdAsync(string appId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(CompanyApps.TryGetValue(appId, out var id) ? [id] : []);
        public Task<(string Name, string? TaxCode)?> CompanyAsync(Guid customerId, CancellationToken ct = default) =>
            Task.FromResult<(string, string?)?>(Companies.TryGetValue(customerId, out var c) ? c : null);
        public List<(long Id, string User, string Phone, string Hash, DateTime Expires, int Tries, bool Done, DateTime At)> Checks { get; } = [];
        public Task<(int ByUser, int ToPhone)> RecentChecksAsync(string userId, string phone, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult((Checks.Count(c => c.User == userId && c.At >= sinceUtc), Checks.Count(c => c.Phone == phone && c.At >= sinceUtc)));
        public Task AddCheckAsync(string userId, string phone, string codeHash, DateTime expiresAtUtc, CancellationToken ct = default)
        {
            Checks.Add((Checks.Count + 1, userId, phone, codeHash, expiresAtUtc, 0, false, Now));
            return Task.CompletedTask;
        }
        public Task<ZaloOaPhoneCheck?> PendingCheckAsync(string userId, DateTime nowUtc, int maxTries, CancellationToken ct = default) =>
            Task.FromResult(Checks.Where(c => c.User == userId && !c.Done && c.Expires > nowUtc && c.Tries < maxTries).OrderByDescending(c => c.Id)
                .Select(c => new ZaloOaPhoneCheck(c.Id, c.Phone, c.Hash)).FirstOrDefault());
        public Task<ZaloOaPhoneCheck?> PortalCheckAsync(string codeHash, DateTime nowUtc, CancellationToken ct = default) =>
            Task.FromResult(Checks.Where(c => c.User == ZaloOaChatText.PortalUser && c.Hash == codeHash && !c.Done && c.Expires > nowUtc).OrderByDescending(c => c.Id)
                .Select(c => new ZaloOaPhoneCheck(c.Id, c.Phone, c.Hash)).FirstOrDefault());
        public Task FailCheckAsync(long id, CancellationToken ct = default)
        {
            var i = Checks.FindIndex(c => c.Id == id);
            Checks[i] = Checks[i] with { Tries = Checks[i].Tries + 1 };
            return Task.CompletedTask;
        }
        public Task PassCheckAsync(long id, CancellationToken ct = default)
        {
            var i = Checks.FindIndex(c => c.Id == id);
            Checks[i] = Checks[i] with { Done = true };
            return Task.CompletedTask;
        }
        public Task<bool> AskedSinceAsync(string userId, DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult(Events.Any(x => x.E.UserId == userId && x.Result == ZaloOaChatText.AskedResult));
        public Task<string?> UserPhoneAsync(string userId, CancellationToken ct = default) => Task.FromResult(Users.TryGetValue(userId, out var u) ? u.Phone : null);
        public Task TouchUserAsync(string userId, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null)
        {
            if (!Users.ContainsKey(userId) && customerId is Guid owner) Owners[userId] = owner;
            Users[userId] = (Users.TryGetValue(userId, out var u) ? u.Phone : null, atUtc);
            return Task.CompletedTask;
        }
        public Task LinkUserAsync(string userId, string phone, DateTime atUtc, CancellationToken ct = default, Guid? customerId = null)
        {
            if (!Users.ContainsKey(userId) && customerId is Guid owner) Owners[userId] = owner;
            Users[userId] = (phone, Users.TryGetValue(userId, out var u) ? u.Last : atUtc);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<ZaloOaOrder>> OpenOrdersAsync(string orderNo, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaOrder>>(Orders.Where(o => o.OrderNo == orderNo).ToList());
        public Task<IReadOnlyList<ZaloOaOrder>> NewOrdersAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaOrder>>(Orders.Where(o => !Sent.ContainsKey(o.OrderId)).ToList());
        public Task<IReadOnlyDictionary<string, string>> ChatUsersAsync(DateTime sinceUtc, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(Users.Where(u => System(u.Key) && u.Value.Phone is not null && u.Value.Last >= sinceUtc).ToDictionary(u => u.Value.Phone!, u => u.Key));
        public Task<bool> MarkOrderSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default) => Task.FromResult(Sent.TryAdd(orderId, userId));
        public Task<(string UserId, DateTime LastInteractionUtc)?> PhoneUserAsync(string phone, CancellationToken ct = default) =>
            Task.FromResult(Users.Where(u => System(u.Key) && u.Value.Phone == phone).OrderByDescending(u => u.Value.Last).Select(u => ((string, DateTime)?)(u.Key, u.Value.Last)).FirstOrDefault());
        public Task<ZaloOaOrder?> OrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default) =>
            Task.FromResult(Orders.FirstOrDefault(o => o.CustomerId == customerId && o.OrderId == orderId));
        public List<ZaloOaInvoice> Invoices { get; } = [];
        public List<ZaloOaMenuProduct> Menu { get; } = [new(Guid.NewGuid(), "Kiểm tra nhanh - phát hiện rủi ro", 700_000m, null, "tok_kt"),
            new(Guid.NewGuid(), "Gói Doanh nghiệp", 1_799_000m, "Gói", "tok_dn", SellsPackage: true)];
        public Dictionary<string, string> Invites { get; } = [];
        public List<ZaloOaStorefront> Stores { get; } = [];
        public Task<IReadOnlyList<ZaloOaStorefront>> StorefrontsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaStorefront>>(Stores);
        public Task<IReadOnlyList<ZaloOaMenuProduct>> MenuProductsAsync(IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaMenuProduct>>(Menu);
        public Task<string?> IssueInviteAsync(string phone, string userId, DateTime expiresUtc, CancellationToken ct = default)
        {
            var token = "inv" + Invites.Count;
            Invites[token] = phone;
            return Task.FromResult<string?>(token);
        }
        public Dictionary<Guid, string> InvoiceSent { get; } = [];
        public Task<IReadOnlyList<ZaloOaInvoice>> IssuedInvoicesAsync(DateTime sinceUtc, IReadOnlySet<string> taxCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ZaloOaInvoice>>(Invoices.Where(i => !InvoiceSent.ContainsKey(i.OrderId)).ToList());
        public Task<bool> MarkInvoiceSentAsync(Guid orderId, string userId, string result, CancellationToken ct = default) => Task.FromResult(InvoiceSent.TryAdd(orderId, userId));
        /// <summary>Companies with "Chỉ gửi qua ZNS" on (operator 2026-12-10).</summary>
        public HashSet<Guid> ZnsOnly { get; } = [];
        public Task<bool> ZnsOnlyAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult(ZnsOnly.Contains(customerId));
        public Task SetZnsOnlyAsync(Guid customerId, bool znsOnly, CancellationToken ct = default)
        {
            if (znsOnly) ZnsOnly.Add(customerId); else ZnsOnly.Remove(customerId);
            return Task.CompletedTask;
        }
        public List<ZaloOaTransferOrder> TransferOrders { get; } = [];
        public Task<ZaloOaTransferOrder?> TransferOrderAsync(Guid customerId, Guid orderId, CancellationToken ct = default) =>
            Task.FromResult(TransferOrders.FirstOrDefault(o => o.CustomerId == customerId && o.OrderId == orderId));
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task AnIssuedInvoiceGoesAsTheApprovedZnsToABuyerTheOaCannotChatWith()
    {
        // Operator 2026-12-09: template 678643 "Thanh toán thành công và hóa đơn điện tử" is approved; a buyer who never chatted
        // with the OA (or is outside the 7-day window) gets it on their phone, once; a buyer in the chat still gets the free chat.
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CustomerPortal:PublicBaseUrl"] = "https://app.example.vn/" }).Build(),
            NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["invoiceTemplateId"] = "678643",
            ["sharedTaxCodes"] = "4020032682", ["oaSecretKey"] = OaKey
        }, [], Actor));
        chats.Users["881"] = ("0912345678", chats.Now.AddHours(-1));
        var inChat = new ZaloOaInvoice(Guid.NewGuid(), Guid.NewGuid(), "DH261209-0001", "Công ty A", "tok_1", "0912345678", "00000125", "A1B2C3D4E5",
            new DateTime(2026, 12, 9, 2, 30, 0, DateTimeKind.Utc), 2_160_000m, "Nguyễn Văn An");
        var noChat = inChat with { OrderId = Guid.NewGuid(), OrderNo = "DH261209-0002", Token = "tok_2", BuyerPhone = "0900000000", BuyerName = null, LookupCode = null };
        chats.Invoices.Add(inChat);
        chats.Invoices.Add(noChat);

        Assert.Equal(2, await chat.ProcessAsync());
        Assert.Equal("881", Assert.Single(transport.Chats).User);
        var zns = Assert.Single(transport.Zns);
        Assert.Equal("84900000000", zns.Phone);
        Assert.Equal("678643", zns.Template);
        Assert.Equal("Quý khách", zns.Data!["customer_name"]);
        Assert.Equal("Công ty A", zns.Data["shop_name"]);
        Assert.Equal("DH261209-0002", zns.Data["order_code"]);
        Assert.Equal("2160000", zns.Data["amount"]);
        Assert.Equal("00000125", zns.Data["invoice_no"]);
        Assert.Equal("Xem qua nút bên dưới", zns.Data["lookup_code"]);
        Assert.Equal("09:30:00 09/12/2026", zns.Data["issued_time"]);
        Assert.Equal("tok_2", zns.Data["pay_token"]);
        Assert.Equal("zns:0900000000", chats.InvoiceSent[noChat.OrderId]);
        Assert.Equal(0, await chat.ProcessAsync());                                    // once only
        Assert.Single(transport.Zns);
    }

    [Fact]
    public async Task AnIssuedInvoiceIsSentOnceToTheBuyersChatWithTheViewLink()
    {
        // Operator 2026-12-02: once an order's e-invoice is issued, the buyer's linked chat gets its number, lookup code and link.
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CustomerPortal:PublicBaseUrl"] = "https://hoadon.example.vn/" }).Build(),
            NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["sharedTaxCodes"] = "4020032682", ["oaSecretKey"] = OaKey
        }, [], Actor));
        chats.Users["881"] = ("0912345678", chats.Now.AddHours(-1));
        chats.Users["882"] = ("0987654321", chats.Now.AddDays(-8));            // outside Zalo's 7-day window
        var mine = new ZaloOaInvoice(Guid.NewGuid(), Guid.NewGuid(), "DH261202-0002", "Công ty A", "tok_9", "0912 345 678", "00000125", "A1B2C3D4E5",
            new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc), 2_160_000m);
        chats.Invoices.Add(mine);
        chats.Invoices.Add(mine with { OrderId = Guid.NewGuid(), BuyerPhone = "0987654321" });
        chats.Invoices.Add(mine with { OrderId = Guid.NewGuid(), BuyerPhone = "0900000000" });   // no linked chat

        Assert.Equal(1, await chat.ProcessAsync());
        var sent = Assert.Single(transport.Chats);
        Assert.Equal("881", sent.User);
        Assert.Null(sent.Image);
        Assert.Contains("Hóa đơn điện tử đơn hàng DH261202-0002 của Công ty A đã được xuất.", sent.Text);
        Assert.Contains("Số hóa đơn: 00000125", sent.Text);
        Assert.Contains("Ngày xuất: 01/12/2026", sent.Text);
        Assert.Contains("Mã tra cứu: A1B2C3D4E5", sent.Text);
        // Operator 2026-12-03: buttons open the invoice through the order's own link (no lookup code to type).
        // The invoice is shown in the payment page; its PDF download there asks for a captcha.
        Assert.Equal(new ZaloOaButton("Xem hóa đơn", "https://hoadon.example.vn/pay/tok_9#invoice"), Assert.Single(transport.Buttons[^1]));
        Assert.Equal(0, await chat.ProcessAsync());                                    // once only
        Assert.Single(transport.Chats);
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
        // Order codes are guessable: an unlinked user naming one is invited to send the Zalo phone, and gets no QR.
        Assert.Equal(0, await chat.ProcessAsync());
        var ask = Assert.Single(transport.Chats);
        Assert.Equal(("881", ZaloOaChatText.AskText, (string?)null), ask);
        Assert.Null(chats.Users["881"].Phone);

        // Operator 2026-12-01: a first message without an order code (just signed up) also brings the card, once per 7 days.
        string Text(string user, string id, string text) => "{\"app_id\":\"2950270753869364218\",\"event_name\":\"user_send_text\",\"timestamp\":\"1764560000500\",\"sender\":{\"id\":\"" + user + "\"},\"message\":{\"text\":\"" + text + "\",\"msg_id\":\"" + id + "\"}}";
        foreach (var (id, words) in new[] { ("h1", "Xin chào"), ("h2", "Cảm ơn") })
        {
            var hello = Text("992", id, words);
            Assert.True(await chat.ReceiveAsync(hello, "mac=" + ZaloOaSignature.Mac(AppId, hello, "1764560000500", OaKey)));
        }
        Assert.Equal(0, await chat.ProcessAsync());
        Assert.Single(transport.Chats, c => c.User == "992" && c.Text == ZaloOaChatText.AskText);
        var follow = """{"app_id":"2950270753869364218","event_name":"follow","timestamp":"1764560000600","oa_id":"4423143745160052600","follower":{"id":"993"}}""";
        Assert.True(await chat.ReceiveAsync(follow, "mac=" + ZaloOaSignature.Mac(AppId, follow, "1764560000600", OaKey)));
        await chat.ProcessAsync();
        Assert.Single(transport.Chats, c => c.User == "993" && c.Text == ZaloOaChatText.AskText);
        // Following again (after an unfollow) invites again, even within the 7 days.
        var again = follow.Replace("1764560000600", "1764560000700");
        Assert.True(await chat.ReceiveAsync(again, "mac=" + ZaloOaSignature.Mac(AppId, again, "1764560000700", OaKey)));
        await chat.ProcessAsync();
        Assert.Equal(2, transport.Chats.Count(c => c.User == "993" && c.Text == ZaloOaChatText.AskText));

        // Operator 2026-12-01: the user sends the phone in the chat; a ZNS OTP goes to that phone and is not linked yet.
        async Task Say(string user, string id, string words)
        {
            var json = Text(user, id, words);
            Assert.True(await chat.ReceiveAsync(json, "mac=" + ZaloOaSignature.Mac(AppId, json, "1764560000500", OaKey)));
        }
        await Say("881", "p1", "Số của tôi là 0912 345 678");
        Assert.Equal(0, await chat.ProcessAsync());
        var otp = Assert.Single(transport.Zns);
        Assert.Equal(("0912345678", "674675"), (otp.Phone, otp.Template));
        var code = otp.Data!["otp"];
        Assert.Matches("^[0-9]{6}$", code);
        Assert.Equal(ZaloOaChatText.CodeSent("0912345678"), transport.Chats[^1].Text);
        Assert.Contains("0912***678", transport.Chats[^1].Text);
        Assert.Null(chats.Users["881"].Phone);
        Assert.DoesNotContain(code, string.Join(" ", chats.Checks.Select(c => c.Hash)));     // only a hash is stored

        // A wrong code is refused; the right one links the phone and that phone's open order goes to the chat.
        await Say("881", "p2", code == "000000" ? "111111" : "000000");
        await chat.ProcessAsync();
        Assert.Equal(ZaloOaChatText.CodeWrong, transport.Chats[^1].Text);
        Assert.Null(chats.Users["881"].Phone);
        await Say("881", "p3", code[..3] + " " + code[3..]);
        Assert.Equal(1, await chat.ProcessAsync());
        Assert.Contains("BƯỚC 2", transport.Chats[^2].Text);                                 // then the step-2 menu, two groups (operator 2026-12-03)
        Assert.Contains("Gói tư vấn kế toán - thuế", transport.Chats[^1].Text);
        var (user, text, image) = transport.Chats[^3];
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

        // Operator 2026-12-07: a new order for the linked phone is NOT sent on its own once its QR is made; the seller presses
        // "Gửi QR qua Zalo" on the order (TheSellerSendsTheOrderQrToALinkedBuyersZalo).
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0003", Token = "tok_2", BuyerPhone = "84912345678" });
        chats.Orders.Add(order with { OrderId = Guid.NewGuid(), OrderNo = "DH261201-0004", Token = "tok_3", BuyerPhone = "0987654321" });   // nobody linked
        var before = transport.Chats.Count;
        Assert.Equal(0, await chat.ProcessAsync());
        Assert.Equal(before, transport.Chats.Count);

        // Any other message (T.A's own consultation chats) is not answered, and it sends no waiting order either.
        // (Not "hỗ trợ / tư vấn / xin chào": those bring the menu again, operator 2026-12-03.)
        var other = body.Replace("Cho mình mã QR đơn DH2612010002", "Cho mình hỏi về thuế").Replace("m1", "m2");
        Assert.True(await chat.ReceiveAsync(other, "mac=" + ZaloOaSignature.Mac(AppId, other, "1764560000000", OaKey)));
        Assert.Equal(0, await chat.ProcessAsync());
        Assert.Equal(before, transport.Chats.Count);

        // Hóa đơn tự động reads the follow state by phone; unfollowing the OA forgets the phone.
        Assert.True(await chats.PhoneLinkedAsync("84912345678"));
        var unfollow = """{"app_id":"2950270753869364218","event_name":"unfollow","timestamp":"1764560009000","oa_id":"4423143745160052600","follower":{"id":"881"}}""";
        Assert.True(await chat.ReceiveAsync(unfollow, "mac=" + ZaloOaSignature.Mac(AppId, unfollow, "1764560009000", OaKey)));
        await chat.ProcessAsync();
        Assert.False(await chats.PhoneLinkedAsync("0912345678"));
    }

    // Operator 2026-12-05 (any company): a company's own OA, set up on Hóa đơn tự động with its App ID and OA Secret Key, runs
    // the same flow on the same webhook: its welcome, XM<phone>, the ZNS code (through T.A's OA when the company has no OTP
    // template), then the link to its own storefront. Its followers stay apart from T.A's OA.
    [Fact]
    public async Task ACompanysOwnOaWelcomesVerifiesAndOpensItsStorefront()
    {
        const string CompanyApp = "1111222233334444555", CompanyKey = "company-oa-key";
        var companyId = Guid.Parse("a4dade88-66c8-4eec-a0e0-f886ec003c99");
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        chats.CompanyApps[CompanyApp] = companyId;
        chats.Companies[companyId] = ("Cà phê Phố Biển", "4201234567");
        chats.Stores.Add(new("Cà phê Phố Biển", "ca-phe-pho-bien"));
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey
        }, [], Actor));
        Assert.Empty(await settings.SaveAsync(NotificationScope.Customer, companyId, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = CompanyApp, ["appSecret"] = "cs", ["refreshToken"] = "cr", ["templateId"] = "111", ["templateData"] = "{\"order_code\":\"{order_no}\"}",
            ["oaSecretKey"] = CompanyKey
        }, [], Actor));
        async Task<bool> Send(string json, string key) => await chat.ReceiveAsync(json, "mac=" + ZaloOaSignature.Mac(CompanyApp, json, "1", key));
        string Say(string id, string words) =>
            "{\"app_id\":\"" + CompanyApp + "\",\"event_name\":\"user_send_text\",\"timestamp\":\"1\",\"sender\":{\"id\":\"771\"},\"message\":{\"text\":\"" + words + "\",\"msg_id\":\"" + id + "\"}}";

        var follow = "{\"app_id\":\"" + CompanyApp + "\",\"event_name\":\"follow\",\"timestamp\":\"1\",\"oa_id\":\"9\",\"follower\":{\"id\":\"771\"}}";
        Assert.False(await Send(follow, OaKey));                                                 // signed with T.A's key: refused
        Assert.True(await Send(follow, CompanyKey));
        Assert.Equal(companyId, chats.Events.Single().E.CustomerId);
        await chat.ProcessAsync();
        var welcome = Assert.Single(transport.Chats);
        Assert.Equal("771", welcome.User);
        Assert.StartsWith("Cảm ơn bạn đã quan tâm Zalo OA Cà phê Phố Biển!", welcome.Text);
        Assert.Contains("XM0912345678", welcome.Text);
        Assert.DoesNotContain("T.A", welcome.Text);
        Assert.Empty(transport.Buttons[^1]);                                                     // no Hóa đơn tự động link code button

        Assert.True(await Send(Say("c1", "XM0912345678"), CompanyKey));
        await chat.ProcessAsync();
        var otp = Assert.Single(transport.Zns);
        Assert.Equal(("0912345678", "674675"), (otp.Phone, otp.Template));                      // the company has no OTP template: T.A's
        Assert.True(await Send(Say("c2", otp.Data!["otp"]), CompanyKey));
        await chat.ProcessAsync();

        Assert.Contains("BƯỚC 2 - XEM GIAN HÀNG VÀ ĐẶT MUA", transport.Chats[^1].Text);
        var button = Assert.Single(transport.Buttons[^1]);
        Assert.Equal(("Xem gian hàng", "https://app.hoadontudong.vn/gian-hang/ca-phe-pho-bien?z=" + chats.Invites.Keys.Last()), (button.Title, button.Url));
        Assert.Equal("0912345678", chats.Users["771"].Phone);
        Assert.Equal(companyId, chats.Owners["771"]);
        // T.A's OA never writes to the company's follower.
        Assert.False(await chats.PhoneLinkedAsync("0912345678"));
        Assert.Null(await chats.PhoneUserAsync("0912345678"));
    }

    // Operator 2026-12-05: the phone is sent as XM + phone written together; a dash, a space or the bare number still works.
    [Theory]
    [InlineData("XM0912345678", "0912345678")]
    [InlineData("xm0912345678", "0912345678")]
    [InlineData("XM-0912345678", "0912345678")]
    [InlineData("XM 0912 345 678", "0912345678")]
    [InlineData("HD-0912345678", "0912345678")]
    [InlineData("0912345678", "0912345678")]
    [InlineData("XM091234567", null)]
    public void ThePhoneIsReadFromXmAndOtherForms(string text, string? phone) => Assert.Equal(phone, ZaloOaChatText.PhoneIn(text));

    // Operator 2026-12-05: once verified, step 2 is the link to the storefront of the company sharing the OA (not a product
    // list); the link carries the verified phone; MENU or a number sends the link again.
    [Fact]
    public async Task OnceVerifiedTheBuyerGetsTheStorefrontLinkCarryingThePhone()
    {
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        chats.Stores.Add(new("Tư vấn giải pháp T.A", "tu-van-giai-phap-ta"));
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["sharedTaxCodes"] = "4202032682", ["oaSecretKey"] = OaKey
        }, [], Actor));
        async Task Say(string id, string words)
        {
            var json = "{\"app_id\":\"" + AppId + "\",\"event_name\":\"user_send_text\",\"timestamp\":\"1\",\"sender\":{\"id\":\"881\"},\"message\":{\"text\":\"" + words + "\",\"msg_id\":\"" + id + "\"}}";
            Assert.True(await chat.ReceiveAsync(json, "mac=" + ZaloOaSignature.Mac(AppId, json, "1", OaKey)));
        }
        Assert.Contains("XM0912345678", ZaloOaChatText.AskText);
        Assert.DoesNotContain("HD-0912345678", ZaloOaChatText.AskText);

        await Say("s1", "XM0912345678");
        await chat.ProcessAsync();
        var code = Assert.Single(transport.Zns).Data!["otp"];
        await Say("s2", code);
        await chat.ProcessAsync();

        var step2 = transport.Chats[^1];
        Assert.StartsWith("Đã xác thực số 0912***678.", step2.Text);
        Assert.Contains("BƯỚC 2 - XEM GIAN HÀNG VÀ ĐẶT MUA", step2.Text);
        Assert.Contains("Tư vấn giải pháp T.A", step2.Text);
        Assert.DoesNotContain("CHỌN GÓI", string.Join(" | ", transport.Chats.Select(c => c.Text)));   // no product list
        var button = Assert.Single(transport.Buttons[^1]);
        Assert.Equal("Xem gian hàng", button.Title);
        Assert.Equal("https://app.hoadontudong.vn/gian-hang/tu-van-giai-phap-ta?z=" + chats.Invites.Keys.Last(), button.Url);
        Assert.Equal("0912345678", chats.Invites.Values.Last());

        foreach (var (id, words) in new[] { ("s3", "menu"), ("s4", "1") })
        {
            var before = transport.Chats.Count;
            await Say(id, words);
            await chat.ProcessAsync();
            Assert.Equal(before + 1, transport.Chats.Count);
            Assert.Contains("BƯỚC 2 - XEM GIAN HÀNG", transport.Chats[^1].Text);
            Assert.Equal("Xem gian hàng", Assert.Single(transport.Buttons[^1]).Title);
        }
    }

    [Theory]
    [InlineData("HD-7K3Q9P", "HD-7K3Q9P")]
    [InlineData("mã của tôi: hd 7k3q9p", "HD-7K3Q9P")]
    [InlineData("HD7K3Q9P", "HD-7K3Q9P")]
    [InlineData("HD-7K3Q9", null)]
    [InlineData("HD-7K3Q9PX", null)]
    [InlineData("HD-0O1IAB", null)]                                                        // letters that are never issued
    [InlineData("DH261201-0002", null)]
    public void ALinkCodeIsReadFromTheChatText(string text, string? code) => Assert.Equal(code, ZaloOaChatText.LinkCodeIn(text));

    // Operator 2026-12-02: a signed-in user gets a link code for the account's phone and sends it to the OA: one message links it,
    // no phone and no ZNS code.
    [Fact]
    public async Task ALinkCodeFromHoaDonTuDongLinksTheAccountPhoneInOneMessage()
    {
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey
        }, [], Actor));
        async Task Say(string user, string id, string words)
        {
            var json = "{\"app_id\":\"" + AppId + "\",\"event_name\":\"user_send_text\",\"timestamp\":\"1\",\"sender\":{\"id\":\"" + user + "\"},\"message\":{\"text\":\"" + words + "\",\"msg_id\":\"" + id + "\"}}";
            Assert.True(await chat.ReceiveAsync(json, "mac=" + ZaloOaSignature.Mac(AppId, json, "1", OaKey)));
        }

        var code = (await ZaloOaChat.IssueLinkCodeAsync(chats, "0912345678", chats.Now))!;
        Assert.Matches("^HD-[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{6}$", code);
        Assert.DoesNotContain(code[3..], string.Join(" ", chats.Checks.Select(c => c.Hash)));      // only a hash is stored

        await Say("881", "w1", "HD-" + (code[3..] == "222222" ? "333333" : "222222"));             // a wrong code links nothing
        await chat.ProcessAsync();
        Assert.Equal(ZaloOaChatText.LinkCodeWrong, transport.Chats[^1].Text);
        Assert.False(await chats.PhoneLinkedAsync("0912345678"));

        await Say("881", "w2", "Mã liên kết " + code.ToLowerInvariant());
        await chat.ProcessAsync();
        // Operator 2026-12-03: once linked, step 2: the menu with links carrying the verified phone.
        // Operator 2026-12-03: no sign-up line (buying a package opens the account); two groups, one message each with its buttons.
        var menu = transport.Chats[^2];
        Assert.Equal("881", menu.User);
        Assert.StartsWith("Đã xác thực số 0912***678.", menu.Text);
        Assert.Contains("BƯỚC 2 - CHỌN GÓI DỊCH VỤ BẠN QUAN TÂM", menu.Text);
        Assert.Contains("Gói sử dụng Hóa đơn tự động:\n1. Gói Doanh nghiệp - 1.799.000 ₫/Gói", menu.Text);
        Assert.DoesNotContain("Đăng ký", menu.Text);
        var menuButtons = transport.Buttons[^2];
        Assert.Equal(["Mua Gói Doanh nghiệp"], menuButtons.Select(b => b.Title));
        Assert.StartsWith("https://app.hoadontudong.vn/sp/tok_dn?z=", menuButtons[0].Url);
        Assert.StartsWith("Gói tư vấn kế toán - thuế:\n2. Kiểm tra nhanh - phát hiện rủi ro - 700.000 ₫", transport.Chats[^1].Text);
        Assert.EndsWith("Nhắn MENU để xem lại danh sách này.", transport.Chats[^1].Text);
        Assert.Equal(["Mua Kiểm tra nhanh - phát hiện rủi ro"], transport.Buttons[^1].Select(b => b.Title));
        Assert.Equal("0912345678", chats.Invites.Values.Last());
        Assert.True(await chats.PhoneLinkedAsync("0912345678"));
        Assert.Empty(transport.Zns);                                                             // no ZNS code was needed

        // A number picks a line; MENU sends the list again.
        await Say("881", "m1", "1");
        await chat.ProcessAsync();
        Assert.Contains("Gói Doanh nghiệp - 1.799.000", transport.Chats[^1].Text);
        Assert.Equal("Mua ngay", Assert.Single(transport.Buttons[^1]).Title);
        Assert.StartsWith("https://app.hoadontudong.vn/sp/tok_dn?z=", transport.Buttons[^1][0].Url);
        await Say("881", "m2", "menu");
        await chat.ProcessAsync();
        Assert.Contains("BƯỚC 2", transport.Chats[^2].Text);

        await Say("882", "w3", code);                                                            // used once only
        await chat.ProcessAsync();
        Assert.Equal(("882", ZaloOaChatText.LinkCodeWrong), (transport.Chats[^1].User, transport.Chats[^1].Text));
        Assert.Null(await chats.UserPhoneAsync("882"));

        // An expired code links nothing; a phone asking for too many codes gets none.
        var late = (await ZaloOaChat.IssueLinkCodeAsync(chats, "0987654321", chats.Now.AddMinutes(-11)))!;
        await Say("883", "w4", late);
        await chat.ProcessAsync();
        Assert.Null(await chats.UserPhoneAsync("883"));
        for (var i = 1; i < ZaloOaChat.LinkCodesPerHour; i++) Assert.NotNull(await ZaloOaChat.IssueLinkCodeAsync(chats, "0987654321", chats.Now));
        Assert.Null(await ZaloOaChat.IssueLinkCodeAsync(chats, "0987654321", chats.Now));
    }

    // Operator 2026-12-02: "Gửi QR qua Zalo" on an order sends the QR picture to the buyer's chat; greyed out with the reason while
    // the buyer has not linked the phone, or has not chatted with the OA in Zalo's 7 days.
    [Fact]
    public async Task TheSellerSendsTheOrderQrToALinkedBuyersZalo()
    {
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, TimeProvider.System);
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CustomerPortal:PublicBaseUrl"] = "https://hoadon.example.vn" }).Build(),
            NullLogger<ZaloOaChat>.Instance);
        var order = new ZaloOaOrder(Guid.NewGuid(), Guid.NewGuid(), "DH261202-0001", "Công ty A", 500_000m, 0m, "tok_9", "0912345678");
        chats.Orders.Add(order);

        Assert.Equal(ZaloOaBuyerState.Off, (await chat.BuyerAsync(["0912345678"])).State);        // no OA set up: no button
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey
        }, [], Actor));

        Assert.Equal(ZaloOaBuyerState.NoPhone, (await chat.BuyerAsync([null, " "])).State);
        var notLinked = await chat.BuyerAsync([null, "0912 345 678"]);
        Assert.Equal(ZaloOaBuyerState.NotLinked, notLinked.State);
        Assert.Contains("chưa kết nối Zalo", ZaloOaChatText.BuyerNote(notLinked));
        Assert.Equal(ZaloOaChatText.BuyerNote(notLinked), await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));
        Assert.Empty(transport.Chats);

        // Linked but quiet for more than 7 days: Zalo would refuse, so the button stays grey.
        await chats.LinkUserAsync("881", "0912345678", chats.Now.AddDays(-9));
        Assert.Equal(ZaloOaBuyerState.Closed, (await chat.BuyerAsync(["0912345678"])).State);
        Assert.NotNull(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));
        Assert.Empty(transport.Chats);

        // Chatted lately (the contact's Zalo number counts first): the QR picture goes to that chat, also a second time.
        await chats.TouchUserAsync("881", chats.Now.AddHours(-1));
        var open = await chat.BuyerAsync(["84912345678", "0900000000"]);
        Assert.Equal((ZaloOaBuyerState.Open, "881", "0912345678"), (open.State, open.UserId, open.Phone));
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0900000000", "0912345678"], "v1"));
        Assert.Equal(("881", "https://hoadon.example.vn/pay/tok_9/qr.png?v=v1"), (transport.Chats[^1].User, transport.Chats[^1].Image));
        Assert.Contains("DH261202-0001", transport.Chats[^1].Text);
        Assert.Equal(new ZaloOaButton("Mở trang thanh toán", "https://hoadon.example.vn/pay/tok_9"), Assert.Single(transport.Buttons[^1]));
        // Operator 2026-12-03: the picture is uploaded to Zalo first and sent by its attachment id (sharp).
        Assert.Equal("https://hoadon.example.vn/pay/tok_9/qr.png?v=v1", transport.Uploaded[^1]);
        transport.UploadId = "att_1";
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));
        Assert.Equal("attachment:att_1", transport.Chats[^1].Image);
        transport.UploadId = null;
        transport.Chats.RemoveAt(transport.Chats.Count - 1);
        transport.Buttons.RemoveAt(transport.Buttons.Count - 1);
        // Zalo refusing the buttons: the same message again with the address written out.
        transport.RefuseButtons = true;
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], null));
        Assert.Contains("Mở trang thanh toán: https://hoadon.example.vn/pay/tok_9", transport.Chats[^1].Text);
        Assert.Empty(transport.Buttons[^1]);
        transport.RefuseButtons = false;
        transport.Chats.RemoveAt(transport.Chats.Count - 1);
        transport.Buttons.RemoveAt(transport.Buttons.Count - 1);
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], null));
        Assert.Equal(2, transport.Chats.Count);
        Assert.NotNull(await chat.SendOrderQrAsync(Guid.NewGuid(), order.OrderId, ["0912345678"], null));   // another company's order

        // The order page shows the button above the QR picture options, greyed out with the note when it cannot send.
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Orders", "Details.cshtml"));
        Assert.Contains("asp-action=\"SendZalo\"", view);
        Assert.Contains("disabled=\"@(!zaloOpen)\"", view);
        Assert.Contains("ZaloOaChatText.BuyerNote(zaloBuyer)", view);
        Assert.True(view.IndexOf("data-cp-qr-zalo", StringComparison.Ordinal) < view.IndexOf("Gửi ảnh QR cho khách", StringComparison.Ordinal));
    }

    // Operator 2026-12-05: ZNS template 676990 "Yêu cầu chuyển khoản" on T.A's OA. A buyer the OA cannot chat with gets it instead of
    // the chat picture, only for a company sharing the OA, an order receiving on the template's account and an amount Zalo accepts.
    [Fact]
    public async Task ABuyerTheOaCannotChatWithGetsTheTransferRequestZnsWhenItApplies()
    {
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, new FixedClock(chats.Now));
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        var order = new ZaloOaOrder(Guid.NewGuid(), Guid.NewGuid(), "DH261205-0001", "Tư vấn giải pháp T.A", 2_500_000m, 500_000m, "tok_t", "0912345678");
        chats.Orders.Add(order);
        var transfer = new ZaloOaTransferOrder(order.OrderId, order.CustomerId, order.OrderNo, "4202032682", 2_500_000m, 500_000m, "Nguyễn Văn An Có Một Cái Tên Rất Dài Quá",
            "0912345678", null, "VQRQANIFW1102", new DateTime(2026, 12, 8, 5, 0, 0, DateTimeKind.Utc));
        chats.TransferOrders.Add(transfer);
        var fields = new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey,
            ["sharedTaxCodes"] = "4202032682", ["transferContentTemplateId"] = "683523"
        };
        // Admin: the account may be left empty: then the OA owner's (first shared tax code) default receive account is the template's.
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], fields, [], Actor));
        Assert.Null(await chat.TransferZnsPhoneAsync(order.CustomerId, order.OrderId));                  // no default account known
        chats.TransferOrders[0] = transfer with { DefaultReceiveAccount = "VQRQANIFW1102" };
        Assert.Equal("0912345678", await chat.TransferZnsPhoneAsync(order.CustomerId, order.OrderId));
        chats.TransferOrders[0] = transfer with { DefaultReceiveAccount = "VQRQAOCZX9500" };              // order on a non-default account
        Assert.Null(await chat.TransferZnsPhoneAsync(order.CustomerId, order.OrderId));
        chats.TransferOrders[0] = transfer;
        fields["transferAccount"] = "VQRQANIFW1102";
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], fields, [], Actor));

        Assert.Equal("0912345678", await chat.TransferZnsPhoneAsync(order.CustomerId, order.OrderId));
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));   // not linked: the ZNS goes
        Assert.Empty(transport.Chats);
        var (phone, template, data) = Assert.Single(transport.Zns);
        Assert.Equal(("84912345678", "683523"), (phone, template));
        Assert.True(data!["customer_name"].Length <= 30);                                              // ZBS limit
        Assert.StartsWith("Nguyễn Văn An", data["customer_name"]);
        Assert.Equal(("2500000", "2000000", "DH2612050001", "0912345678", "DH261205-0001", "12:00:00 08/12/2026"),
            (data["price"], data["transfer_amount"], data["bank_transfer_note"], data["phone_number"], data["order_code"], data["due_date"]));
        Assert.Equal("zns:0912345678", chats.Sent[order.OrderId]);

        // Not for: another account, an amount under 2.000 đ, a company not sharing the OA, a buyer without a mobile number.
        foreach (var other in new[]
                 {
                     transfer with { ReceiveAccount = "VQRQAOCZX9500" }, transfer with { PaidAmount = 2_499_000m },
                     transfer with { TaxCode = "0101234567" }, transfer with { BuyerPhone = "02838123456" }
                 })
        {
            chats.TransferOrders[0] = other;
            Assert.Null(await chat.TransferZnsPhoneAsync(order.CustomerId, order.OrderId));
            Assert.NotNull(await chat.SendOrderTransferZnsAsync(order.CustomerId, order.OrderId));
        }
        Assert.Single(transport.Zns);
        chats.TransferOrders[0] = transfer with { BuyerZalo = "0987654321", ExpiresAtUtc = null };
        Assert.Null(await chat.SendOrderTransferZnsAsync(order.CustomerId, order.OrderId));
        Assert.Equal(("84987654321", "10:00:00 02/12/2026"), (transport.Zns[^1].Phone, transport.Zns[^1].Data!["due_date"]));   // Zalo number first; no end: 24 h

        // A buyer who chatted lately still gets the chat picture (free), not the ZNS.
        await chats.LinkUserAsync("881", "0912345678", chats.Now.AddHours(-1));
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));
        Assert.Single(transport.Chats);
        Assert.Equal(2, transport.Zns.Count);

        // Admin "Gửi thử yêu cầu chuyển khoản": the sample order TEST of 2.000 đ.
        Assert.StartsWith("Gửi thử yêu cầu chuyển khoản thành công", await settings.TestTransferAsync("0911222333"));
        Assert.Equal(("84911222333", "2000", "TEST"), (transport.Zns[^1].Phone, transport.Zns[^1].Data!["transfer_amount"], transport.Zns[^1].Data!["bank_transfer_note"]));
        Assert.Equal("Đơn thử gửi mẫu yêu cầu chuyển khoản", transport.Zns[^1].Data!["payment_content"]);

        // Operator 2026-12-15: template 683523 (the "Nội dung" row) carries what the order is for; an order without a description
        // says "Thanh toán đơn hàng DH…". The first template 676990 is gone: an old setting is ignored and dropped on the next save.
        Assert.DoesNotContain(NotificationCatalog.Fields(NotificationChannelKind.ZaloOa, NotificationScope.System, false), f => f.Key == "transferTemplateId");
        chats.TransferOrders[0] = transfer with { Description = "  Nghiệm thu hợp đồng   gia công phần mềm số 012025/TA-GCPM " };
        Assert.Null(await chat.SendOrderTransferZnsAsync(order.CustomerId, order.OrderId));
        Assert.Equal(("683523", "Nghiệm thu hợp đồng gia công phần mềm số 012025/TA-GCPM", "DH2612050001"),
            (transport.Zns[^1].Template, transport.Zns[^1].Data!["payment_content"], transport.Zns[^1].Data!["bank_transfer_note"]));
        chats.TransferOrders[0] = transfer;
        Assert.Null(await chat.SendOrderTransferZnsAsync(order.CustomerId, order.OrderId));
        Assert.Equal("Thanh toán đơn hàng DH261205-0001", transport.Zns[^1].Data!["payment_content"]);
        Assert.Equal(200, TransferRequestZns.PaymentContent(transfer with { Description = new string('a', 300) }).Length);   // ZBS limit
        Assert.StartsWith("Gửi thử yêu cầu chuyển khoản thành công", await settings.TestTransferAsync("0911222333"));
        Assert.Equal(("683523", "Đơn thử gửi mẫu yêu cầu chuyển khoản"), (transport.Zns[^1].Template, transport.Zns[^1].Data!["payment_content"]));

        // The order page enables the button with the ZNS note; Admin has the test button.
        var view = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Orders", "Details.cshtml"));
        Assert.Contains("ZaloOaChatText.TransferZnsNote(zaloZnsPhone)", view);
        Assert.Contains("value=\"transfer\"", File.ReadAllText(Path.Combine(Root(), "src", "TAPortal.Web", "Views", "NotificationSettings", "Index.cshtml")));
    }

    [Fact]
    public async Task ZnsOnlySkipsTheOaChatAndFallsBackToItWhenTheZnsFails()
    {
        // Operator 2026-12-10: "Chỉ gửi qua ZNS" (default on for every company): the payment request and the e-invoice go by
        // ZNS even to a buyer who chatted with the OA lately; the chat is used only when the ZNS fails.
        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, new FixedClock(chats.Now));
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey,
            ["sharedTaxCodes"] = "4202032682", ["transferContentTemplateId"] = "683523", ["transferAccount"] = "VQRQANIFW1102", ["invoiceTemplateId"] = "678643"
        }, [], Actor));
        var company = Guid.NewGuid();
        await chat.SetZnsOnlyAsync(company, true);
        Assert.True(await chat.ZnsOnlyAsync(company));
        await chats.LinkUserAsync("881", "0912345678", chats.Now.AddHours(-1));                      // inside the 7-day window
        var order = new ZaloOaOrder(Guid.NewGuid(), company, "DH261210-0001", "Công ty A", 2_500_000m, 0m, "tok_q", "0912345678");
        chats.Orders.Add(order);
        chats.TransferOrders.Add(new ZaloOaTransferOrder(order.OrderId, company, order.OrderNo, "4202032682", 2_500_000m, 0m, "An",
            "0912345678", null, "VQRQANIFW1102", new DateTime(2026, 12, 12, 5, 0, 0, DateTimeKind.Utc)));

        // Payment request: the ZNS, no chat.
        Assert.Null(await chat.SendOrderQrAsync(company, order.OrderId, ["0912345678"], "v1"));
        Assert.Equal(("84912345678", "683523"), (Assert.Single(transport.Zns).Phone, transport.Zns[0].Template));
        Assert.Empty(transport.Chats);

        // The ZNS fails: the chat picture goes instead.
        transport.FailZns = true;
        Assert.Null(await chat.SendOrderQrAsync(company, order.OrderId, ["0912345678"], "v2"));
        Assert.Equal("881", Assert.Single(transport.Chats).User);
        // The ZNS fails for a buyer the OA cannot chat with: nothing else to try, the error comes back.
        chats.Users["881"] = ("0912345678", chats.Now.AddDays(-8));
        Assert.NotNull(await chat.SendOrderQrAsync(company, order.OrderId, ["0912345678"], "v3"));
        Assert.Single(transport.Chats);
        chats.Users["881"] = ("0912345678", chats.Now.AddHours(-1));

        // Off: the free chat first again.
        transport.FailZns = false;
        await chat.SetZnsOnlyAsync(company, false);
        Assert.Null(await chat.SendOrderQrAsync(company, order.OrderId, ["0912345678"], "v4"));
        Assert.Equal(2, transport.Chats.Count);
        Assert.Single(transport.Zns);
        chats.Orders.Clear();                                                                         // no auto QR in the invoice runs below

        // Issued invoice, on: the ZNS to the buyer in the chat; failing: the chat.
        await chat.SetZnsOnlyAsync(company, true);
        var invoice = new ZaloOaInvoice(Guid.NewGuid(), company, "DH261210-0002", "Công ty A", "tok_i", "0912345678", "00000126", "A1B2C3D4E5",
            new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc), 1_000_000m, "An");
        chats.Invoices.Add(invoice);
        Assert.Equal(1, await chat.ProcessAsync());
        Assert.Equal(("84912345678", "678643"), (transport.Zns[^1].Phone, transport.Zns[^1].Template));
        Assert.Equal(2, transport.Chats.Count);
        Assert.Equal("zns:0912345678", chats.InvoiceSent[invoice.OrderId]);
        transport.FailZns = true;
        var second = invoice with { OrderId = Guid.NewGuid(), OrderNo = "DH261210-0003", Token = "tok_j" };
        chats.Invoices.Add(second);
        Assert.Equal(1, await chat.ProcessAsync());
        Assert.Equal(3, transport.Chats.Count);
        Assert.Contains("DH261210-0003", transport.Chats[^1].Text);
        Assert.Equal(0, await chat.ProcessAsync());                                                  // once only

        // Settings page: the "Chỉ gửi qua ZNS" box, ticked by default; the migration defaults every company to on.
        var card = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Notifications", "_ZaloOaCards.cshtml"));
        Assert.Contains("asp-action=\"ZnsOnly\"", card);
        Assert.Contains("Chỉ gửi qua ZNS", card);
        Assert.Contains("DEFAULT (1)", File.ReadAllText(Path.Combine(Root(), "database", "migrations", "108-zalo-zns-only.sql")));
    }

    // Operator 2026-12-09: a buyer's more Zalo numbers, per kind of message: each gets its own ZNS, once, besides the buyer's own number.
    [Fact]
    public async Task MoreZaloNumbersOfTheBuyerEachGetThePaymentAndInvoiceZns()
    {
        Assert.Equal(("0912345678, 0987654321", (string?)null), ZaloExtraPhones.Normalize(" 0912 345 678 ; +84987654321, 0912345678 "));
        Assert.NotNull(ZaloExtraPhones.Normalize("0912345678, abc").Error);
        Assert.NotNull(ZaloExtraPhones.Normalize("0911111111,0911111112,0911111113,0911111114,0911111115,0911111116").Error);
        Assert.Equal(["84912345678", "84987654321"], ZaloExtraPhones.Parse("0912345678, 0987654321"));

        var store = new SafeNotificationTests.MemoryNotificationStore();
        var transport = new ChatTransport();
        var chats = new MemoryChatStore();
        var settings = new NotificationSettings(store, new SafeNotificationTests.PlainProtector(), transport, new FixedClock(chats.Now));
        var chat = new ZaloOaChat(store, new SafeNotificationTests.PlainProtector(), transport, chats, new FixedClock(chats.Now),
            new ConfigurationBuilder().Build(), NullLogger<ZaloOaChat>.Instance);
        Assert.Empty(await settings.SaveAsync(NotificationScope.System, null, NotificationChannelKind.ZaloOa, true, [], new Dictionary<string, string?>
        {
            ["appId"] = AppId, ["appSecret"] = "s", ["refreshToken"] = "r", ["otpTemplateId"] = "674675", ["oaSecretKey"] = OaKey,
            ["sharedTaxCodes"] = "4202032682", ["transferContentTemplateId"] = "683523", ["transferAccount"] = "VQRQANIFW1102", ["invoiceTemplateId"] = "678643"
        }, [], Actor));
        var order = new ZaloOaOrder(Guid.NewGuid(), Guid.NewGuid(), "DH261209-0003", "Tư vấn giải pháp T.A", 1_000_000m, 0m, "tok_m", "0912345678");
        chats.Orders.Add(order);
        chats.TransferOrders.Add(new ZaloOaTransferOrder(order.OrderId, order.CustomerId, order.OrderNo, "4202032682", 1_000_000m, 0m, "An", "0912345678", null,
            "VQRQANIFW1102", null, ExtraPhones: "0987654321, 0912345678, 0933444555"));

        // Payment link: the buyer's number and each more number (the buyer's own number listed again is sent once).
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v1"));
        Assert.Equal(["84912345678", "84987654321", "84933444555"], transport.Zns.Select(z => z.Phone));
        Assert.All(transport.Zns, z => Assert.Equal("683523", z.Template));

        // A buyer in the OA chat gets the free chat picture; the more numbers still get the ZNS.
        transport.Zns.Clear();
        await chats.LinkUserAsync("881", "0912345678", chats.Now.AddHours(-1));
        Assert.Null(await chat.SendOrderQrAsync(order.CustomerId, order.OrderId, ["0912345678"], "v2"));
        Assert.Single(transport.Chats);
        Assert.Equal(["84987654321", "84933444555"], transport.Zns.Select(z => z.Phone));

        // E-invoice link: the chat for the buyer, the invoice ZNS to each more number; an unlinked buyer: ZNS to all; once per order.
        transport.Zns.Clear();
        var invoice = new ZaloOaInvoice(order.OrderId, order.CustomerId, order.OrderNo, "Tư vấn giải pháp T.A", "tok_m", "0912345678", "00000009", "L9",
            chats.Now, 1_000_000m, "An", null, "0987654321");
        chats.Invoices.Add(invoice);
        chats.Invoices.Add(invoice with { OrderId = Guid.NewGuid(), BuyerPhone = "0900000000", ExtraPhones = "0900000000, 0977000111" });
        Assert.Equal(4, await chat.ProcessAsync());
        Assert.Equal(2, transport.Chats.Count);
        Assert.Equal(["84987654321", "84900000000", "84977000111"], transport.Zns.Select(z => z.Phone));
        Assert.All(transport.Zns, z => Assert.Equal("678643", z.Template));
        Assert.Equal(0, await chat.ProcessAsync());
        Assert.Equal(3, transport.Zns.Count);

        var form = File.ReadAllText(Path.Combine(Root(), "src", "TACustomerPortal.Web", "Views", "Contacts", "Edit.cshtml"));
        Assert.Contains("asp-for=\"ZaloPaymentPhones\"", form);
        Assert.Contains("asp-for=\"ZaloInvoicePhones\"", form);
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
