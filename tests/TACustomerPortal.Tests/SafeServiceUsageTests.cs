extern alias webhooks;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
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
