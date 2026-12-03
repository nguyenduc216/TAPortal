using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TACustomerPortal.Web.Services;
using TAPortal.Integrations.Tingee;
using TAPortal.Shared;
using Xunit;

namespace TACustomerPortal.Tests;

// SERVICE-PACKAGES phase 5 (operator 2026-12-03): one service account shares its plan with its workspaces; the plan limits
// workspaces, users and bank accounts per workspace; roles Chủ tài khoản / Quản trị workspace / Nhân viên.
public sealed class SafeServiceTeamTests
{
    private static readonly Guid A = SafeCustomerPaymentsTests.A;

    [Fact]
    public void LimitsComeFromThePlanOfTheAccount()
    {
        Assert.Equal(TeamLimits.NoPlan, TeamLimits.Of(null, false));
        Assert.Equal(new TeamLimits(3, 3, 2, false), TeamLimits.Of(new ServicePlanTier(1_200_000, 3, 2, 3, 3, true, false, 600), false));
        Assert.True(TeamLimits.Of(null, true).Unlimited);
        Assert.Equal("không giới hạn", TeamLimits.Text(TeamLimits.None.Users));
        Assert.Equal("Nhân viên", TeamRoles.Label(TeamRoles.Staff));
        Assert.DoesNotContain(TeamRoles.Owner, TeamRoles.Assignable);
    }

    [Theory]
    [InlineData("", "0912345678", null, "Nhập họ tên")]
    [InlineData("Lê An", "12", null, "Số điện thoại")]
    [InlineData("Lê An", "0912345678", "x@", "Email")]
    [InlineData("Lê An", "0912345678", null, null)]
    public void MemberInputIsChecked(string name, string phone, string? email, string? error)
    {
        var result = TACustomerPortal.Web.Controllers.TeamController.Validate(new TeamMemberInput { Name = name, Phone = phone, Email = email });
        if (error is null) Assert.Null(result); else Assert.StartsWith(error, result);
    }

    [Fact]
    public async Task OwnerSeesWorkspacesAndAddsUsersWithinThePlan()
    {
        var team = new MemoryTeam();
        var packages = Plan(users: 3, workspaces: 3);
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _, packages), team);
        var c = SafeCustomerPaymentsTests.Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/team"));
        Assert.Contains("data-team-workspace-list", html);
        Assert.Contains("data-team-create-workspace", html);
        Assert.Contains("data-team-add", html);
        Assert.Contains("1 / 3", html);
        var response = await Post(c, "/team/add", html, new() { ["Member.Name"] = "Lê Văn An", ["Member.Phone"] = "0912345678", ["Member.Role"] = TeamRoles.Staff });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Single(team.Added);
        Assert.Equal(TeamRoles.Staff, team.Added[0].Role);
        var after = WebUtility.HtmlDecode(await c.GetStringAsync("/team"));
        Assert.Contains("data-team-password", after);   // no Zalo in tests: the temporary password is shown once
    }

    [Fact]
    public async Task WithoutAPlanTheOwnerIsTheOnlyUserAndOneWorkspace()
    {
        var team = new MemoryTeam();
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out _, out _), team);
        var c = SafeCustomerPaymentsTests.Client(f);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/team"));
        Assert.DoesNotContain("data-team-add", html);
        Assert.Contains("data-team-workspace-full", html);
        await Post(c, "/team/add", html, new() { ["Member.Name"] = "Lê Văn An", ["Member.Phone"] = "0912345678", ["Member.Role"] = TeamRoles.Staff });
        await Post(c, "/team/createworkspace", html, new() { ["Workspace.Name"] = "Chi nhánh 2" });
        Assert.Empty(team.Added);
        Assert.Empty(team.CreatedWorkspaces);
    }

    [Fact]
    public async Task StaffCreateOrdersButCannotManageUsersOrCancel()
    {
        var team = new MemoryTeam();
        using var f = With(SafeCustomerPaymentsTests.Factory("STAFF", out var store, out _), team);
        var c = SafeCustomerPaymentsTests.Client(f);
        Assert.Contains("Tạo đơn hàng", WebUtility.HtmlDecode(await c.GetStringAsync("/orders")));
        Assert.NotEqual(HttpStatusCode.Forbidden, (await c.GetAsync("/orders/create")).StatusCode);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/team"));
        Assert.DoesNotContain("data-team-add", html);
        Assert.DoesNotContain("data-team-workspace-list", html);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/team/add", html, new() { ["Member.Name"] = "X", ["Member.Phone"] = "0912345678" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, $"/orders/cancel/{Guid.NewGuid()}", html, [])).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(c, "/servicepackages/buy", html, new() { ["packageId"] = Guid.NewGuid().ToString() })).StatusCode);
    }

    [Fact]
    public async Task ViewersStillCannotCreateOrders()
    {
        using var f = With(SafeCustomerPaymentsTests.Factory("VIEWER", out _, out _), new MemoryTeam());
        Assert.Equal(HttpStatusCode.Forbidden, (await SafeCustomerPaymentsTests.Client(f).GetAsync("/orders/create")).StatusCode);
    }

    [Fact]
    public async Task ThePlanLimitsBankAccountsPerWorkspace()
    {
        using var f = With(SafeCustomerPaymentsTests.Factory("OWNER", out var store, out _), new MemoryTeam());
        store.Banks.Add((A, SafeCustomerPaymentsTests.Bank("970418", BankStatus.Active)));
        var response = await SafeCustomerPaymentsTests.Client(f).GetAsync("/banks/add");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);   // no plan: 1 bank account per workspace
    }

    private static MemoryServicePackageStore Plan(int users, int workspaces)
    {
        var packages = new MemoryServicePackageStore(TimeProvider.System);
        var p = packages.Add("TIEU-CHUAN", ServicePackageTypes.Transaction, 0, 2000, 899_000, 365);
        packages.Packages[^1] = p = p with { Plan = new ServicePlanTier(1_200_000, workspaces, 2, users, 3, true, false, 600) };
        var bought = packages.AddPurchase(A, p);
        packages.ConfirmPaidAsync(bought.Id, 899_000, "CASH", null, Guid.NewGuid()).GetAwaiter().GetResult();
        return packages;
    }

    private static async Task<HttpResponseMessage> Post(HttpClient c, string path, string page, Dictionary<string, string> data)
    {
        data["__RequestVerificationToken"] = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        return await c.PostAsync(path, new FormUrlEncodedContent(data));
    }

    private static WebApplicationFactory<Program> With(WebApplicationFactory<Program> f, MemoryTeam team) =>
        f.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<ITeamStore>();
            s.AddSingleton<ITeamStore>(team);
        }));

    public sealed class MemoryTeam : ITeamStore
    {
        public List<TeamMemberInput> Added { get; } = [];
        public List<TeamWorkspaceInput> CreatedWorkspaces { get; } = [];
        private readonly List<TeamMember> members = [new(Guid.NewGuid(), Guid.NewGuid(), "Chủ A", "chua", null, "0900000000", TeamRoles.Owner, null, null, true, null)];

        public Task<IReadOnlyList<TeamWorkspace>> WorkspacesAsync(Guid accountId) =>
            Task.FromResult<IReadOnlyList<TeamWorkspace>>([new(accountId, "KH-A", "Công ty A", null, members.Count, 0, true), .. CreatedWorkspaces.Select(w => new TeamWorkspace(Guid.NewGuid(), "WS1", w.Name!, null, 1, 0, false))]);
        public Task<IReadOnlyList<TeamMember>> MembersAsync(Guid customerId) => Task.FromResult<IReadOnlyList<TeamMember>>(members.ToList());
        public Task<int> UsersAsync(Guid accountId) => Task.FromResult(members.Count(m => m.IsActive));
        public Task<int> BanksAsync(Guid customerId) => Task.FromResult(0);
        public Task<(TeamOutcome Outcome, Guid Id)> CreateWorkspaceAsync(Guid accountId, TeamWorkspaceInput input, Guid actor) { CreatedWorkspaces.Add(input); return Task.FromResult((TeamOutcome.Done, Guid.NewGuid())); }
        public Task<(TeamOutcome Outcome, string? Username)> AddMemberAsync(Guid customerId, TeamMemberInput input, string passwordHash, Guid actor)
        {
            Added.Add(input);
            members.Add(new(Guid.NewGuid(), Guid.NewGuid(), input.Name!, "anlv", input.Email, input.Phone, input.Role, input.Department, input.Position, true, null));
            return Task.FromResult<(TeamOutcome, string?)>((TeamOutcome.Done, "anlv"));
        }
        public Task<TeamOutcome> UpdateMemberAsync(Guid customerId, Guid membershipId, string role, string? department, string? position, bool active, Guid actor) => Task.FromResult(TeamOutcome.Done);
        public Task<TeamMember?> ResetPasswordAsync(Guid customerId, Guid membershipId, string passwordHash, Guid actor) => Task.FromResult(members.FirstOrDefault(m => m.MembershipId == membershipId));
    }
}
