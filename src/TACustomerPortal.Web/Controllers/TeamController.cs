using Microsoft.AspNetCore.Mvc;
using TACustomerPortal.Web.Models;
using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Controllers;

// SERVICE-PACKAGES phase 5 (operator 2026-12-03): "Người dùng" - the users of the selected workspace and, for the owner,
// the workspaces of the service account. The owner and workspace admins add users (temporary password by Zalo/email,
// changed at first sign-in), set role, department and position, lock and reset passwords; the owner creates workspaces.
// The plan of the account limits workspaces and users.
public sealed class TeamController(ICurrentCustomerContext customer, ITeamStore team, IServicePackageStore packages, PasswordService passwords,
    TimeProvider clock, ILogger<TeamController> logger) : CustomerAreaController(customer)
{
    public async Task<IActionResult> Index()
    {
        if (await Current() is not { } m) return SelectCustomer();
        var (account, limits) = await TeamLimitsReader.ReadAsync(packages, m.CustomerId, clock.GetUtcNow().UtcDateTime);
        var isOwner = m.Role == TeamRoles.Owner;
        return View(new TeamVm(m, CanManage(m), isOwner, limits, await team.MembersAsync(m.CustomerId), await team.UsersAsync(account),
            isOwner ? await team.WorkspacesAsync(account) : [], TempData["TeamPassword"] as string, TempData["TeamUser"] as string));
    }

    [HttpPost]
    public async Task<IActionResult> Add([Bind(Prefix = "Member")] TeamMemberInput input, [FromServices] TAPortal.Integrations.Notifications.NotificationSettings? notifications = null)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var error = Validate(input);
        if (error is not null) { Flash(error, error: true); return RedirectToAction(nameof(Index)); }
        var (account, limits) = await TeamLimitsReader.ReadAsync(packages, m.CustomerId, clock.GetUtcNow().UtcDateTime);
        if (await team.UsersAsync(account) >= limits.Users)
        {
            Flash($"Gói hiện tại cho tối đa {TeamLimits.Text(limits.Users)} người dùng (tính cả chủ tài khoản). Nâng gói để thêm người dùng.", error: true);
            return RedirectToAction(nameof(Index));
        }
        var password = PasswordPolicy.GenerateTemporary();
        var (outcome, username) = await team.AddMemberAsync(m.CustomerId, input, passwords.Hash(password), Actor);
        if (outcome != TeamOutcome.Done) { Flash(Text(outcome), error: true); return RedirectToAction(nameof(Index)); }
        var zalo = notifications is null ? "Chưa bật gửi Zalo." : await notifications.SendTemporaryPasswordAsync(input.Phone, input.Name, password, HttpContext.RequestAborted);
        if (zalo is not null) logger.LogInformation("TEAM_MEMBER_PASSWORD_NOT_SENT_BY_ZALO customer {CustomerId}: {Reason}", m.CustomerId, zalo);
        Flash(zalo is null ? $"Đã thêm {input.Name!.Trim()} (tên đăng nhập {username}). Mật khẩu tạm đã gửi qua Zalo tới {input.Phone}."
            : $"Đã thêm {input.Name!.Trim()} (tên đăng nhập {username}). Hãy gửi mật khẩu tạm bên dưới cho người dùng; mật khẩu chỉ hiện một lần.");
        if (zalo is not null) { TempData["TeamPassword"] = password; TempData["TeamUser"] = username; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Update(Guid id, string role, string? department, string? position, bool active)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        if (!TeamRoles.Assignable.Contains(role)) return BadRequest();
        // Reactivating counts against the plan's user limit.
        if (active && (await team.MembersAsync(m.CustomerId)).FirstOrDefault(x => x.MembershipId == id) is { IsActive: false })
        {
            var (account, limits) = await TeamLimitsReader.ReadAsync(packages, m.CustomerId, clock.GetUtcNow().UtcDateTime);
            if (await team.UsersAsync(account) >= limits.Users) { Flash($"Gói hiện tại cho tối đa {TeamLimits.Text(limits.Users)} người dùng.", error: true); return RedirectToAction(nameof(Index)); }
        }
        var outcome = await team.UpdateMemberAsync(m.CustomerId, id, role, department, position, active, Actor);
        if (outcome == TeamOutcome.NotFound) return NotFound();
        Flash(outcome == TeamOutcome.Done ? "Đã lưu người dùng." : Text(outcome), error: outcome != TeamOutcome.Done);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(Guid id, [FromServices] TAPortal.Integrations.Notifications.NotificationSettings? notifications = null)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (!CanManage(m)) return Forbid();
        var password = PasswordPolicy.GenerateTemporary();
        if (await team.ResetPasswordAsync(m.CustomerId, id, passwords.Hash(password), Actor) is not { } member) return NotFound();
        var zalo = notifications is null ? "Chưa bật gửi Zalo." : await notifications.SendTemporaryPasswordAsync(member.Phone, member.Name, password, HttpContext.RequestAborted);
        Flash(zalo is null ? $"Đã đặt lại mật khẩu cho {member.Name}; mật khẩu tạm đã gửi qua Zalo." : $"Đã đặt lại mật khẩu cho {member.Name}. Hãy gửi mật khẩu tạm bên dưới; mật khẩu chỉ hiện một lần.");
        if (zalo is not null) { TempData["TeamPassword"] = password; TempData["TeamUser"] = member.Username; }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> CreateWorkspace([Bind(Prefix = "Workspace")] TeamWorkspaceInput input)
    {
        if (await Current() is not { } m) return SelectCustomer();
        if (m.Role != TeamRoles.Owner) return Forbid();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 200) { Flash("Nhập tên workspace (tối đa 200 ký tự).", error: true); return RedirectToAction(nameof(Index)); }
        if (!string.IsNullOrWhiteSpace(input.TaxCode) && !TaxCodeRules.IsValid(input.TaxCode.Trim())) { Flash("Mã số thuế không hợp lệ.", error: true); return RedirectToAction(nameof(Index)); }
        var (account, limits) = await TeamLimitsReader.ReadAsync(packages, m.CustomerId, clock.GetUtcNow().UtcDateTime);
        if ((await team.WorkspacesAsync(account)).Count >= limits.Workspaces)
        {
            Flash($"Gói hiện tại cho tối đa {TeamLimits.Text(limits.Workspaces)} workspace. Nâng gói để thêm workspace.", error: true);
            return RedirectToAction(nameof(Index));
        }
        var (outcome, _) = await team.CreateWorkspaceAsync(account, input, Actor);
        Flash(outcome == TeamOutcome.Done ? $"Đã tạo workspace {input.Name.Trim()}. Chọn workspace ở menu tài khoản để làm việc trong đó." : Text(outcome), error: outcome != TeamOutcome.Done);
        return RedirectToAction(nameof(Index));
    }

    [NonAction]
    public static string? Validate(TeamMemberInput x)
    {
        if (string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > 200) return "Nhập họ tên người dùng.";
        if (TAPortal.Integrations.Notifications.NotificationCatalog.ZaloPhone(x.Phone) is null) return "Số điện thoại (số Zalo) không hợp lệ.";
        if (!string.IsNullOrWhiteSpace(x.Email) && !TAPortal.Integrations.Notifications.NotificationCatalog.Mail(x.Email.Trim())) return "Email không hợp lệ.";
        if (!string.IsNullOrWhiteSpace(x.Username) && !UsernameRules.IsValid(x.Username.Trim())) return "Tên đăng nhập chỉ gồm chữ không dấu, số, dấu chấm và gạch dưới.";
        if (!TeamRoles.Assignable.Contains(x.Role)) return "Vai trò không hợp lệ.";
        return null;
    }

    private static string Text(TeamOutcome o) => o switch
    {
        TeamOutcome.UsernameTaken => "Tên đăng nhập này đã có người dùng. Chọn tên khác.",
        TeamOutcome.EmailTaken => "Email này đã được dùng cho một tài khoản khác.",
        TeamOutcome.TaxCodeTaken => "Mã số thuế này đã có tài khoản trên Hóa đơn tự động.",
        TeamOutcome.AuditUnavailable => "Hệ thống tạm thời chưa lưu được. Vui lòng thử lại sau.",
        TeamOutcome.NotFound => "Không tìm thấy người dùng.",
        _ => "Chưa thực hiện được. Vui lòng thử lại."
    };
}
