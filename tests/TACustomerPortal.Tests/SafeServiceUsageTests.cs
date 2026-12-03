extern alias webhooks;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using TAPortal.Integrations.Billing;
using TAPortal.Shared;
using Xunit;
using Meter = webhooks::TAPortal.Webhooks.ServiceUsageMeter;

namespace TACustomerPortal.Tests;

// SERVICE-PACKAGES phase 2 (operator 2026-12-03): every incoming transaction is counted once; alerts at 20%, 5% and 0%.
public sealed class SafeServiceUsageTests
{
    [Theory]
    [InlineData(1000, 1000, null)]
    [InlineData(201, 1000, null)]
    [InlineData(200, 1000, 20)]
    [InlineData(51, 1000, 20)]
    [InlineData(50, 1000, 5)]
    [InlineData(1, 1000, 5)]
    [InlineData(0, 1000, 0)]
    [InlineData(0, 0, null)]
    public void AlertThresholdIsTheLowestReached(int remaining, int total, int? expected) =>
        Assert.Equal(expected, ServiceUsageRules.Threshold(remaining, total));

    [Fact]
    public void AlertTextSaysWhatHappensWhenTransactionsRunOut()
    {
        var basic = ServiceUsageRules.Text(20, "Công ty A", 200, 1000, null);
        Assert.Contains("200/1.000", basic);
        Assert.Contains("tạm dừng đồng bộ", basic);
        var standard = ServiceUsageRules.Text(0, "Công ty A", 0, 2000, 600);
        Assert.Contains("đã dùng hết 2.000 lượt", standard);
        Assert.Contains("phí vượt gói 600đ", standard);
        foreach (var text in new[] { basic, standard, ServiceUsageRules.Subject(5), ServiceUsageRules.Subject(0) })
        {
            Assert.Contains("Hóa đơn tự động", text);
            Assert.DoesNotContain("Tingee", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task MeterCountsEachTransactionAndClaimsEachAlertOnce()
    {
        var c = Guid.NewGuid();
        var basis = Guid.NewGuid();
        var store = new MemoryUsageStore();
        store.Pending.AddRange([(1, c), (2, c), (3, c)]);
        store.Results[1] = new(c, ServiceUsageKind.Quota, 300, 1000, basis, null, "Cơ bản");     // above 20%: no alert
        store.Results[2] = new(c, ServiceUsageKind.Quota, 40, 1000, basis, null, "Cơ bản");      // 5%
        store.Results[3] = new(c, ServiceUsageKind.Quota, 39, 1000, basis, null, "Cơ bản");      // 5% again: already sent
        var meter = new Meter(store, new ServiceCollection().BuildServiceProvider(), NullLogger<Meter>.Instance);
        Assert.Equal(3, await meter.RunOnceAsync());
        Assert.Equal([(c, 5, basis)], store.Claims);
        Assert.Equal(1, store.OwnerReads);
        Assert.Equal(0, await meter.RunOnceAsync());   // nothing pending any more
    }

    [Fact]
    public async Task UnlimitedAndNeverBoughtCompaniesGetNoAlert()
    {
        var c = Guid.NewGuid();
        var store = new MemoryUsageStore();
        store.Pending.AddRange([(1, c), (2, c)]);
        store.Results[1] = new(c, ServiceUsageKind.Unlimited, 0, 0, Guid.NewGuid(), null, null);
        store.Results[2] = new(c, ServiceUsageKind.NoQuota, 0, 0, null, null, null);
        await new Meter(store, new ServiceCollection().BuildServiceProvider(), NullLogger<Meter>.Instance).RunOnceAsync();
        Assert.Empty(store.Claims);
    }

    [Fact]
    public async Task ServicePackagesPageShowsTheUsageLedger()
    {
        var usage = new MemoryUsageStore();
        usage.Entries.Add(new(1, DateTime.UtcNow, 77, ServiceUsageKind.Overage, 600, 0, 150_000, "VQRQ123", "DH0001", null, DateTime.UtcNow));
        usage.Entries.Add(new(2, DateTime.UtcNow, 78, ServiceUsageKind.Quota, 0, 12, 50_000, "VQRQ123", null, "GD0001", DateTime.UtcNow));
        usage.Months.Add(new(2026, 12, 1, 1, 0, 0, 600));
        using var baseFactory = SafeCustomerPaymentsTests.Factory("OWNER", out _, out _);
        using var f = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IServiceUsageStore>();
            s.AddSingleton<IServiceUsageStore>(usage);
        }));
        var html = WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/servicepackages"));
        Assert.Contains("Sổ sử dụng", html);
        Assert.Contains("data-sp-usage-month=\"2026-12\"", html);
        Assert.Contains("data-sp-usage-entry=\"77\"", html);
        Assert.Contains("Vượt gói", html);
        Assert.Contains("Không khớp đơn", html);
        Assert.Contains("GD0001", html);
    }

    // ---- phase 4: overage bills ----------------------------------------------------------------------------
    [Fact]
    public void BillsCoverPastVietnamMonthsAndStopTheSyncThirtyDaysAfterIssue()
    {
        // 2026-12-31 17:30 UTC is already 1 January in Vietnam: December can be billed.
        Assert.Equal(new DateTime(2026, 12, 31, 17, 0, 0, DateTimeKind.Utc), ServiceBillingRules.MonthStartUtc(new DateTime(2026, 12, 31, 17, 30, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2026, 11, 30, 17, 0, 0, DateTimeKind.Utc), ServiceBillingRules.MonthStartUtc(new DateTime(2026, 12, 31, 16, 59, 0, DateTimeKind.Utc)));
        Assert.Equal("PT-202612-KH0001", ServiceBillingRules.BillNo(2026, 12, "KH0001"));
        Assert.Equal(30, ServiceBillingRules.BillNo(2026, 12, new string('X', 40)).Length);

        var issued = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var bill = Bill(ServiceBillStatus.Issued, issued);
        Assert.False(bill.IsOverdue(issued.AddDays(29)));
        Assert.True(bill.IsOverdue(issued.AddDays(30)));
        Assert.False((bill with { Status = ServiceBillStatus.Paid }).IsOverdue(issued.AddDays(60)));
        var debt = new ServiceDebt(1200, 1, issued);
        Assert.Equal(20, debt.DaysLeft(issued.AddDays(10)));
        Assert.Equal(0, debt.DaysLeft(issued.AddDays(45)));
        Assert.Null(ServiceDebt.None.DaysLeft(issued));

        var text = ServiceBillingRules.NoticeText(bill);
        Assert.Contains("1.200đ", text);
        Assert.Contains("không trừ vào phiếu thu", text);
        Assert.Contains("Hóa đơn tự động", text);
    }

    // ---- phase 3 + 4 on the company's pages --------------------------------------------------------------
    [Fact]
    public async Task StoppedSyncAndDebtShowOnEveryPage()
    {
        var sync = new MemorySync { State = new(true, ServiceSyncReason.NoQuota, 3, DateTime.UtcNow) };
        var billing = new MemoryBilling();
        billing.Bills.Add(Bill(ServiceBillStatus.Issued, DateTime.UtcNow.AddDays(-25)));
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), sync, billing);
        var html = WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/orders"));
        Assert.Contains("data-cp-sync-stopped=\"NO_QUOTA\"", html);
        Assert.Contains("3 giao dịch đang chờ", html);
        Assert.Contains("data-cp-debt=\"1200\"", html);
        Assert.Contains("còn 5 ngày trước khi tạm dừng đồng bộ", html);
        Assert.DoesNotContain("data-cp-resync", html);   // nothing to release while stopped
        var page = WebUtility.HtmlDecode(await SafeCustomerPaymentsTests.Client(f).GetStringAsync("/servicepackages"));
        Assert.Contains("data-sp-bill=\"PT-202612-KH0001\"", page);
    }

    [Fact]
    public async Task OwnersReleaseHeldPaymentsWithTheChosenInvoiceMode()
    {
        var sync = new MemorySync { State = new(false, null, 4, DateTime.UtcNow) };
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), sync, new MemoryBilling());
        var c = SafeCustomerPaymentsTests.Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders"));
        Assert.Contains("data-cp-sync-held=\"4\"", html);
        Assert.Contains("data-cp-resync=\"manual\"", html);
        Assert.Contains("data-cp-resync=\"auto\"", html);
        var token = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        var response = await c.PostAsync("/servicepackages/resync", new FormUrlEncodedContent(new Dictionary<string, string> { ["autoInvoice"] = "false", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal([false], sync.Releases);

        sync.State = new(true, ServiceSyncReason.Overdue, 4, DateTime.UtcNow);
        await c.PostAsync("/servicepackages/resync", new FormUrlEncodedContent(new Dictionary<string, string> { ["autoInvoice"] = "true", ["__RequestVerificationToken"] = token }));
        Assert.Equal([false], sync.Releases);   // still stopped: nothing released
    }

    [Fact]
    public async Task ViewersSeeHeldPaymentsButCannotRelease()
    {
        var sync = new MemorySync { State = new(false, null, 2, DateTime.UtcNow) };
        using var f = With(SafeCustomerPaymentsTests.Factory("VIEWER", out _, out _), sync, new MemoryBilling());
        var c = SafeCustomerPaymentsTests.Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/orders"));
        Assert.Contains("data-cp-sync-held=\"2\"", html);
        Assert.DoesNotContain("data-cp-resync", html);
        var token = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        var response = await c.PostAsync("/servicepackages/resync", new FormUrlEncodedContent(new Dictionary<string, string> { ["autoInvoice"] = "true", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(sync.Releases);
    }

    private static ServiceOverageBill Bill(string status, DateTime issuedUtc) =>
        new(Guid.NewGuid(), "PT-202612-KH0001", SafeCustomerPaymentsTests.A, "KH0001", "Công ty A", 2026, 12, 2, 1200, status, issuedUtc, issuedUtc,
            null, null, null, null, null, null);

    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> With(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f, MemorySync sync, MemoryBilling billing) =>
        f.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IServiceSyncStore>();
            s.AddSingleton<IServiceSyncStore>(sync);
            s.RemoveAll<IServiceBillingStore>();
            s.AddSingleton<IServiceBillingStore>(billing);
            s.RemoveAll<IServiceUsageStore>();
            s.AddSingleton<IServiceUsageStore>(new MemoryUsageStore());
        }));

    public sealed class MemorySync : IServiceSyncStore
    {
        public ServiceSyncState State { get; set; } = ServiceSyncState.Open;
        public List<bool> Releases { get; } = [];
        public Task<ServiceSyncState> StateAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult(State);
        public Task<int> ReleaseAsync(Guid customerId, bool autoInvoice, CancellationToken ct = default)
        {
            if (State.Blocked) return Task.FromResult(0);
            Releases.Add(autoInvoice);
            var n = State.Held;
            State = ServiceSyncState.Open;
            return Task.FromResult(n);
        }
    }

    public sealed class MemoryBilling : IServiceBillingStore
    {
        public List<ServiceOverageBill> Bills { get; } = [];
        public Task<IReadOnlyList<ServiceOverageBill>> IssueDueAsync(DateTime nowUtc, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ServiceOverageBill>>([]);
        public Task<IReadOnlyList<ServiceOverageBill>> BillsAsync(Guid? customerId, string? status, int take = 200, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ServiceOverageBill>>(Bills.Where(b => (customerId is null || b.CustomerId == customerId) && (status is null || b.Status == status)).Take(take).ToList());
        public Task<ServiceOverageBill?> BillAsync(Guid id, Guid? customerId = null, CancellationToken ct = default) => Task.FromResult(Bills.FirstOrDefault(b => b.Id == id));
        public Task<ServiceDebt> DebtAsync(Guid customerId, CancellationToken ct = default)
        {
            var open = Bills.Where(b => b.CustomerId == customerId && b.Status == ServiceBillStatus.Issued).ToList();
            return Task.FromResult(open.Count == 0 ? ServiceDebt.None : new ServiceDebt(open.Sum(b => b.Amount), open.Count, open.Min(b => b.DueAtUtc)));
        }
        public Task<ServiceBillOutcome> ConfirmPaidAsync(Guid id, ServiceBillConfirmInput input, Guid actor, CancellationToken ct = default) => Task.FromResult(ServiceBillOutcome.Done);
        public Task<ServiceBillOutcome> CancelAsync(Guid id, string? reason, Guid actor, CancellationToken ct = default) => Task.FromResult(ServiceBillOutcome.Done);
    }

    public sealed class MemoryUsageStore : IServiceUsageStore
    {
        public List<(long, Guid)> Pending { get; } = [];
        public Dictionary<long, ServiceUsageResult> Results { get; } = [];
        public List<(Guid, int, Guid)> Claims { get; } = [];
        public List<ServiceUsageEntry> Entries { get; } = [];
        public List<ServiceUsageMonth> Months { get; } = [];
        public int OwnerReads { get; private set; }

        public Task<IReadOnlyList<(long TransactionId, Guid CustomerId)>> PendingAsync(int max, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<(long, Guid)>>(Pending.Take(max).ToList());

        public Task<ServiceUsageResult?> MeterAsync(long transactionId, Guid customerId, CancellationToken ct = default)
        {
            Pending.RemoveAll(p => p.Item1 == transactionId);
            return Task.FromResult(Results.Remove(transactionId, out var r) ? r : null);
        }

        public Task<bool> ClaimAlertAsync(Guid customerId, int threshold, Guid basisPurchaseId, CancellationToken ct = default)
        {
            if (Claims.Contains((customerId, threshold, basisPurchaseId))) return Task.FromResult(false);
            Claims.Add((customerId, threshold, basisPurchaseId));
            return Task.FromResult(true);
        }

        public Task<string> CustomerNameAsync(Guid customerId, CancellationToken ct = default) => Task.FromResult("Công ty A");

        public Task<IReadOnlyList<ServiceUsageOwner>> OwnersAsync(Guid customerId, CancellationToken ct = default)
        {
            OwnerReads++;
            return Task.FromResult<IReadOnlyList<ServiceUsageOwner>>([new("Chủ A", "a@example.test", "0900000000")]);
        }

        public Task<IReadOnlyList<ServiceUsageEntry>> EntriesAsync(Guid customerId, int take = 50, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ServiceUsageEntry>>(Entries.Take(take).ToList());

        public Task<IReadOnlyList<ServiceUsageMonth>> MonthsAsync(Guid customerId, int months = 6, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ServiceUsageMonth>>(Months.Take(months).ToList());
    }
}
