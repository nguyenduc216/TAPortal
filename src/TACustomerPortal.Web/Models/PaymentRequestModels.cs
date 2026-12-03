using TACustomerPortal.Web.Services;

namespace TACustomerPortal.Web.Models;

/// <summary>SERVICE-PACKAGES phase 7: the workspace's payment request templates; CustomLimit is int.MaxValue when unlimited.</summary>
public sealed record PaymentRequestsVm(CustomerMembership Customer, bool CanManage, IReadOnlyList<PaymentRequestTemplate> Templates, int CustomLimit, int CustomUsed, bool AiReady)
{
    public bool CanUpload => CanManage && CustomUsed < CustomLimit;
    public string LimitText => CustomLimit == int.MaxValue ? "không giới hạn" : CustomLimit.ToString();
}

/// <summary>PreviewHtml: the saved template filled with made-up data, shown in a sandboxed srcdoc frame (pages refuse to be framed).</summary>
public sealed record PaymentRequestEditVm(CustomerMembership Customer, PaymentRequestTemplate Template, PaymentRequestInput Input, IReadOnlyList<string> Problems, bool AiReady,
    string PreviewHtml);

/// <summary>A filled payment request page. Choices: templates to switch between (signed-in pages only); Public: opened from the payment link.</summary>
public sealed record PaymentRequestPrintVm(string Title, string Html, IReadOnlyList<PaymentRequestTemplate>? Choices, Guid? Selected, string? BackUrl,
    bool Public = false);
