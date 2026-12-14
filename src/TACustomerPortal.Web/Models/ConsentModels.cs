using TACustomerPortal.Web.Security;
using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Models;

/// <summary>"Xác nhận pháp lý": the confirmed documents (current version only), the ones ticked for the next code, and an open code form.</summary>
public sealed record ConsentsVm(CustomerMembership Membership, bool CanManage, IReadOnlyList<SellerConsent> Current, IReadOnlyList<string> Pending, string? ChallengeId,
    string? ReturnUrl)
{
    public SellerConsent? Of(string kind) => Current.FirstOrDefault(c => c.Kind == kind);
}
