using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;
using static TACustomerPortal.Tests.SafeCustomerPaymentsTests;

namespace TACustomerPortal.Tests;

// "Thu định kỳ" (operator 2026-12-02): a table of buyers billed every month; the seller updates a buyer's amount or
// description, makes the month's QRs and sends them by Zalo with a send status; buyers still owing money wait in "Công nợ"
// until billed for this month anyway. No SQL: the in-memory store below follows SqlRecurringStore's rules.
public sealed class SafeRecurringTests
{
    [Fact]
    public void TheDescriptionFollowsTheMonthAndTheSendingDayFitsShortMonths()
    {
        Assert.Equal("Học phí tháng 12/2026", RecurringMath.Content("Học phí tháng {thang}/{nam}", 202612));
        Assert.Equal("Phí T1 năm 2027", RecurringMath.Content("Phí T{THÁNG} năm {năm}", 202701));
        Assert.Equal("Phí cố định", RecurringMath.Content("  Phí cố định ", 202701));
        Assert.Equal(new DateOnly(2027, 2, 28), RecurringMath.SendDate(202702, 31));
        Assert.Equal(new DateOnly(2026, 12, 5), RecurringMath.SendDate(202612, 5));
        Assert.Equal(202701, RecurringMath.Add(202612, 1));
        Assert.Equal(202512, RecurringMath.Add(202601, -1));
        Assert.Equal(202612, RecurringMath.Parse("2026-12"));
        Assert.Null(RecurringMath.Parse("2026-13"));
        Assert.Null(RecurringMath.Parse("x"));
        Assert.Equal(202612, RecurringMath.Period(new DateTime(2026, 11, 30, 17, 30, 0, DateTimeKind.Utc)));   // 1/12 00:30 in Vietnam
    }

    [Fact]
    public async Task TheSellerBillsTheMonthFromOneTableAndSeesWhoOwesMoney()
    {
        using var f = WithRecurring(Factory("OWNER", out var store, out var tingee), out var recurring);
        store.Merchants[A] = 9001;
        var bank = Bank("970418", BankStatus.Active, TingeeAccountTypes.Business) with { VaAccountNumber = "VA9", IsDefault = true };
        store.Banks.Add((A, bank));
        var lan = new Contact(Guid.NewGuid(), "KH001", "Nguyễn Thị Lan", null, null, "0912345678", null, null, null, true);
        var minh = new Contact(Guid.NewGuid(), "KH002", "Trần Văn Minh", null, null, "0987654321", null, null, null, true);
        store.Contacts.AddRange([(A, lan), (A, minh)]);
        // Minh still owes last month's fee.
        var old = new Order(Guid.NewGuid(), "DH261105-0001", minh.Id, minh.Name, bank.Id, "Học phí tháng 11", 500_000, 0, OrderStatus.Awaiting, null, null, null, null,
            1440, DateTime.UtcNow.AddDays(-20), true, OrderInvoiceStatus.None, null, DateTime.UtcNow.AddDays(-27), [OrderMath.Line(1, "Học phí", null, 1, 500_000, "-1")]);
        store.Orders.Add((A, old));
        var c = Client(f);
        var period = RecurringMath.Period(DateTime.UtcNow);
        var month = RecurringMath.Label(period);

        // Both buyers are added with the same description; Minh goes to "Công nợ", Lan to the month's table.
        var token = await Token(c, "/recurring");
        foreach (var who in new[] { lan, minh })
            Assert.Equal(HttpStatusCode.Redirect, (await Post(c, "/recurring/saveplan", token, Plan(who.Id, "600000"))).StatusCode);
        Assert.Equal(2, recurring.Plans.Count);
        var table = Table(await c.GetStringAsync("/recurring"));
        Assert.Contains("Nguyễn Thị Lan", table);
        Assert.DoesNotContain("Trần Văn Minh", table);
        Assert.Contains($"Học phí tháng {month}", table);
        var debts = Table(await c.GetStringAsync("/recurring?tab=cong-no"));
        Assert.Contains("Trần Văn Minh", debts);
        Assert.Contains("DH261105-0001", debts);
        Assert.Contains($"/Collections/Create?contactId={minh.Id}", debts);

        // "Cập nhật thẻ": Lan's amount changes before the QR is made.
        var lanPlan = recurring.Plans.Single(p => p.ContactId == lan.Id);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, "/recurring/saveplan", token, Plan(lan.Id, "650000", lanPlan.Id))).StatusCode);
        Assert.Equal(650_000, recurring.Plans.Single(p => p.Id == lanPlan.Id).Amount);

        // Minh is billed for this month only; his old debt stays as it is.
        Assert.Equal(HttpStatusCode.Redirect, (await Post(c, $"/recurring/billthismonth/{recurring.Plans.Single(p => p.ContactId == minh.Id).Id}?value=true", token, [])).StatusCode);
        Assert.Contains("Trần Văn Minh", Table(await c.GetStringAsync("/recurring")));

        // One click makes both QRs: one order per buyer with the month's description, the QR carrying the order number.
        var run = await Post(c, "/recurring/run", token, Run("qr", recurring.Plans.Select(p => p.Id).ToArray()));
        Assert.Equal(HttpStatusCode.Redirect, run.StatusCode);
        var made = store.Orders.Where(o => o.Order.Id != old.Id).Select(o => o.Order).ToList();
        Assert.Equal(2, made.Count);
        Assert.All(made, o => Assert.Equal($"Học phí tháng {month}", o.Description));
        Assert.Equal(650_000, made.Single(o => o.ContactId == lan.Id).Amount);
        Assert.Equal(2, tingee.DynamicQrRequests.Count);
        Assert.All(tingee.DynamicQrRequests, q => Assert.Contains(q.Purpose, made.Select(o => OrderMath.TransferContent(o.OrderNo))));
        Assert.All(made, o => Assert.Equal(OrderStatus.Awaiting, o.Status));
        Assert.Equal(OrderStatus.Awaiting, store.Orders.Single(o => o.Order.Id == old.Id).Order.Status);

        // A second click makes nothing new; a later change of the plan leaves the month's order as it is.
        await Post(c, "/recurring/run", token, Run("qr", lanPlan.Id));
        Assert.Equal(3, store.Orders.Count);
        await Post(c, "/recurring/saveplan", token, Plan(lan.Id, "700000", lanPlan.Id));
        Assert.Equal(650_000, store.Orders.Single(o => o.Order.ContactId == lan.Id && o.Order.Id != old.Id).Order.Amount);

        // Sending by Zalo records the result per buyer (Zalo is not set up in tests: a failure with the reason).
        await Post(c, "/recurring/run", token, Run("zalo", lanPlan.Id));
        var lanRun = recurring.Runs.Single(r => r.PlanId == lanPlan.Id);
        Assert.Equal((RecurringSendStatus.Failed, "Chưa bật Zalo OA."), (lanRun.SendStatus, lanRun.SendError));
        var after = WebUtility.HtmlDecode(await c.GetStringAsync("/recurring"));
        Assert.Contains("Gửi lỗi", after);
        Assert.Contains("data-cp-send=\"FAILED\"", after);

        // Paused buyers leave the month's table.
        await Post(c, $"/recurring/setactive/{lanPlan.Id}?active=false", token, []);
        Assert.Contains("Nguyễn Thị Lan", Table(await c.GetStringAsync("/recurring?tab=tam-ngung")));
        Assert.DoesNotContain("Nguyễn Thị Lan", Table(await c.GetStringAsync("/recurring")));
    }

    [Fact]
    public async Task MembersSeeTheTableButOnlyManagersChangeIt()
    {
        using var f = WithRecurring(Factory("MEMBER", out var store, out _), out var recurring);
        var c = Client(f);
        var page = await c.GetAsync("/recurring");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain("data-cp-plan-new", await page.Content.ReadAsStringAsync());
        var token = await Token(c, "/orders");
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/recurring/saveplan", token, Plan(Guid.NewGuid(), "1000"))).StatusCode);
        Assert.Empty(recurring.Plans);
    }

    // ---- helpers ---------------------------------------------------------------------------------------
    /// <summary>The table of the page (the add dialog lists every customer, so the page as a whole is not enough).</summary>
    [Fact]
    public void ThePageScriptRunsAfterTheShellSwapsThePageIn()
    {
        // Operator 2026-12-02: "Thêm khách định kỳ" did nothing when the page was opened from the menu: an inline script in a
        // page the shell swaps in never runs, so the page's behaviour lives in customer.js (delegated, set up on ta:load).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TAPortal.sln"))) dir = dir.Parent;
        var web = Path.Combine(dir!.FullName, "src", "TACustomerPortal.Web");
        Assert.DoesNotContain("<script", File.ReadAllText(Path.Combine(web, "Views", "Recurring", "Index.cshtml")));
        var js = File.ReadAllText(Path.Combine(web, "wwwroot", "js", "customer.js"));
        Assert.Contains("event.target.closest(\"[data-cp-plan-new]\")", js);
        Assert.Contains("event.target.closest(\"[data-cp-plan-edit]\")", js);
    }

    private static string Table(string html) => WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, @"<table[^>]*id=""recurringTable""[\s\S]*?</table>").Value);

    private static Dictionary<string, string> Plan(Guid contact, string amount, Guid? id = null)
    {
        var data = new Dictionary<string, string> { ["ContactId"] = contact.ToString(), ["Content"] = "Học phí tháng {thang}/{nam}", ["Amount"] = amount, ["TaxRate"] = "-1", ["SendDay"] = "5" };
        if (id is Guid planId) data["Id"] = planId.ToString();
        return data;
    }

    private static Dictionary<string, string> Run(string act, params Guid[] plans)
    {
        var data = new Dictionary<string, string> { ["act"] = act, ["qrDays"] = "7" };
        for (var i = 0; i < plans.Length; i++) data[$"planIds[{i}]"] = plans[i].ToString();
        return data;
    }

    internal static WebApplicationFactory<Program> WithRecurring(WebApplicationFactory<Program> f, out MemoryRecurringStore store)
    {
        var s = store = new MemoryRecurringStore();
        return f.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRecurringStore>();
            services.AddSingleton<IRecurringStore>(s);
        }));
    }

    /// <summary>Follows SqlRecurringStore: one run per plan and month; an order is linked only over the one expected.</summary>
    public sealed class MemoryRecurringStore : IRecurringStore
    {
        public List<RecurringPlan> Plans { get; } = [];
        public List<RecurringRun> Runs { get; } = [];
        private readonly object gate = new();

        public Task<IReadOnlyList<RecurringPlan>> PlansAsync(Guid customerId) => Task.FromResult<IReadOnlyList<RecurringPlan>>(Plans.ToList());
        public Task<RecurringPlan?> PlanAsync(Guid customerId, Guid id) => Task.FromResult(Plans.FirstOrDefault(p => p.Id == id));
        public Task<Guid> SavePlanAsync(Guid customerId, RecurringPlan plan, Guid actor)
        {
            if (plan.Id == Guid.Empty) plan = plan with { Id = Guid.NewGuid() };
            Plans.RemoveAll(p => p.Id == plan.Id);
            Plans.Add(plan);
            return Task.FromResult(plan.Id);
        }
        public Task SetPlanActiveAsync(Guid customerId, Guid id, bool active, Guid actor)
        {
            var i = Plans.FindIndex(p => p.Id == id);
            if (i >= 0) Plans[i] = Plans[i] with { IsActive = active };
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<RecurringRun>> RunsAsync(Guid customerId, int period) => Task.FromResult<IReadOnlyList<RecurringRun>>(Runs.Where(r => r.Period == period).ToList());
        public Task<RecurringRun> EnsureRunAsync(Guid customerId, Guid planId, int period)
        {
            lock (gate)
            {
                if (Runs.FirstOrDefault(r => r.PlanId == planId && r.Period == period) is { } found) return Task.FromResult(found);
                var run = new RecurringRun(Guid.NewGuid(), planId, period, null, false, RecurringSendStatus.None, 0, null, null);
                Runs.Add(run);
                return Task.FromResult(run);
            }
        }
        private void Change(Guid runId, Func<RecurringRun, RecurringRun> change)
        {
            var i = Runs.FindIndex(r => r.Id == runId);
            if (i >= 0) Runs[i] = change(Runs[i]);
        }
        public Task<bool> AttachOrderAsync(Guid customerId, Guid runId, Guid? expected, Guid orderId, Guid actor)
        {
            lock (gate)
            {
                if (Runs.FirstOrDefault(r => r.Id == runId) is not { } run || run.OrderId != expected) return Task.FromResult(false);
                Change(runId, r => r with { OrderId = orderId, SendStatus = RecurringSendStatus.None, SendError = null, SentAt = null });
                return Task.FromResult(true);
            }
        }
        public Task SetBillDespiteDebtAsync(Guid customerId, Guid runId, bool value, Guid actor) { Change(runId, r => r with { BillDespiteDebt = value }); return Task.CompletedTask; }
        public Task RecordSendAsync(Guid customerId, Guid runId, string? error, DateTime atUtc, Guid actor)
        {
            Change(runId, r => error is null ? r with { SendStatus = RecurringSendStatus.Sent, SendError = null, SendCount = r.SendCount + 1, SentAt = atUtc }
                : r with { SendStatus = RecurringSendStatus.Failed, SendError = error });
            return Task.CompletedTask;
        }
    }
}
