using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using TACustomerPortal.Web.Services;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// Operator 2026-12-01: "Đánh dấu đã đọc, không hiển thị lại" is kept for the account, so the guide never opens by itself again.
public sealed class SafeTourReadTests
{
    [Fact]
    public async Task AGuideMarkedAsReadIsKeptForTheAccount()
    {
        using var f = Factory("VIEWER", out _, out _);
        var reads = (MemoryTourReadStore)f.Services.GetRequiredService<ITourReadStore>();
        var c = Client(f);
        var page = await c.GetStringAsync("/paymentsettings");
        Assert.Contains("data-cp-tour-reads=\"/Tour/Reads\"", page);
        Assert.Contains("data-cp-tour-read=\"/Tour/Read\"", page);
        Assert.Equal("[]", await c.GetStringAsync("/tour/reads"));

        var token = await Token(c, "/paymentsettings");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(c, "/tour/read", token, new() { ["id"] = "payment-settings" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(c, "/tour/read", token, new() { ["id"] = "payment-settings" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(c, "/tour/read", token, new() { ["id"] = "<script>" })).StatusCode);
        Assert.Equal(["payment-settings"], reads.Rows.Values.Single());
        Assert.Equal("[\"payment-settings\"]", await c.GetStringAsync("/tour/reads"));
        Assert.NotEqual(HttpStatusCode.NoContent, (await Post(c, "/tour/read", "", new() { ["id"] = "orders" })).StatusCode);   // antiforgery
    }

    public sealed class MemoryTourReadStore : ITourReadStore
    {
        public ConcurrentDictionary<Guid, List<string>> Rows { get; } = new();
        public Task<IReadOnlyList<string>> ReadAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Rows.TryGetValue(userId, out var ids) ? [.. ids] : []);
        public Task MarkAsync(Guid userId, string tourId, CancellationToken ct = default)
        {
            var ids = Rows.GetOrAdd(userId, _ => []);
            lock (ids) if (!ids.Contains(tourId)) ids.Add(tourId);
            return Task.CompletedTask;
        }
    }
}
