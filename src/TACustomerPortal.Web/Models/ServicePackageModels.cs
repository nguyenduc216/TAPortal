using TACustomerPortal.Web.Services;
using TAPortal.Shared;

namespace TACustomerPortal.Web.Models;

// "Gói dịch vụ" page: balance of the company selected at sign-in, packages on sale, the company's purchases.
public sealed record ServicePackagesPageVm(CustomerMembership Customer, bool CanManage, ServiceBalance Balance,
    IReadOnlyList<ServicePackage> Packages, IReadOnlyList<ServicePurchase> Purchases, DateTime NowUtc,
    IReadOnlyList<ServiceUsageEntry>? Usage = null, IReadOnlyList<ServiceUsageMonth>? UsageMonths = null,
    IReadOnlyList<ServiceOverageBill>? Bills = null);

// SERVICE-PACKAGES phase 5: "Người dùng" page.
public sealed record TeamVm(CustomerMembership Customer, bool CanManage, bool IsOwner, TeamLimits Limits, IReadOnlyList<TeamMember> Members, int AccountUsers,
    IReadOnlyList<TeamWorkspace> Workspaces, string? NewPassword, string? NewPasswordUser);

// SERVICE-PACKAGES phase 6: "Tích hợp" page (webhook, API keys).
public sealed record IntegrationsVm(CustomerMembership Customer, bool HasWebhook, TAPortal.Integrations.Billing.CustomerWebhookSettings? Webhook,
    IReadOnlyList<TAPortal.Integrations.Billing.CustomerWebhookDelivery> Deliveries, bool HasApi, IReadOnlyList<ApiKeyInfo> Keys,
    string? NewSecret, string? NewKey, string ApiBase);
