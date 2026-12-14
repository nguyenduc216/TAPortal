using System.Globalization;
using TAWebsite.Core.Content;

namespace TAWebsite.Core.Tools;

// Công cụ "So sánh cách tính thuế": estimates the yearly tax of one business under the four ways open to a household
// business (hộ kinh doanh) or an enterprise with revenue up to about 10 tỷ, so the visitor can compare them.
// Legal basis (12/2026): Luật Thuế TNCN 109/2025/QH15 + NĐ 68/2026/NĐ-CP as amended by NĐ 141/2026/NĐ-CP (threshold 1 tỷ),
// Luật Thuế TNDN 67/2025/QH15 + NĐ 320/2025/NĐ-CP (15% / 17% / 20%, % of revenue when costs cannot be determined,
// exemption up to 1 tỷ added by NĐ 141/2026), Luật Thuế GTGT 48/2024/QH15: a household always pays VAT by the direct method on
// revenue; an enterprise with yearly revenue from 1 tỷ must use the credit method (Điều 12.2a: output VAT − input VAT on VAT
// invoices), below it the direct method unless it registers for the credit method voluntarily (Điều 12.2b, 13.2a1).
// Every rate and threshold comes from the section content (editable in TA Portal), so a change of law needs no deploy.
public static class TaxCompare
{
    public const string HkdRevenue = "hkd-revenue";
    public const string HkdIncome = "hkd-income";
    public const string DnProfit = "dn-profit";
    public const string DnRevenue = "dn-revenue";

    public const decimal MaxRevenue = 1_000_000_000_000m; // 1 000 tỷ: anything above is a typing mistake

    // Rates read from the "tax-compare" section. Percent fields hold "1,5" or "1.5" (meaning 1.5%); money fields hold đồng.
    public static TaxRates Rates(SectionContent c)
    {
        var industries = c.List("industries")
            .Select(i => new IndustryRate(i["code"].Trim(), i["label"].Trim(), Pct(i["vat"]), Pct(i["pit"]), Pct(i["cit"])))
            .Where(i => i.Code.Length > 0 && i.Label.Length > 0)
            .ToList();
        return new TaxRates(industries)
        {
            TaxFreeRevenue = Money(c["taxFreeRevenue"], 1_000_000_000m),
            HkdRevenueMethodCap = Money(c["hkdRevenueMethodCap"], 3_000_000_000m),
            PitIncomeLow = Pct(c["pitIncomeLow"], 0.15m),
            PitIncomeHigh = Pct(c["pitIncomeHigh"], 0.17m),
            CitExemptRevenue = Money(c["citExemptRevenue"], 1_000_000_000m),
            CitLowCap = Money(c["citLowCap"], 3_000_000_000m),
            CitMidCap = Money(c["citMidCap"], 50_000_000_000m),
            CitLow = Pct(c["citLow"], 0.15m),
            CitMid = Pct(c["citMid"], 0.17m),
            CitStandard = Pct(c["citStandard"], 0.20m),
            DividendRate = Pct(c["dividendRate"], 0.05m),
            VatCreditRevenue = Money(c["vatCreditRevenue"], 1_000_000_000m)
        };
    }

    public static TaxResult Compute(TaxInput input, TaxRates rates)
    {
        var lines = Normalize(input, rates);
        var revenue = lines.Sum(l => l.Revenue);
        var cost = Clamp(input.Cost, 0, MaxRevenue);
        var deductible = Math.Round(cost * Clamp(input.InvoicedCostPercent, 0, 100) / 100m);
        var scenarios = Scenarios(input, rates, lines, revenue, cost, deductible);
        // CIT as % of revenue applies only when costs cannot be determined: shown for reference, never recommended.
        var best = scenarios.Where(s => s.Available && s.Key != DnRevenue).OrderByDescending(s => s.OwnerNet).ThenBy(s => s.TotalTax).FirstOrDefault();
        var vat = DnVat(input, rates, lines, cost, deductible);
        return new TaxResult(revenue, cost, deductible, revenue - cost, scenarios, best?.Key, BreakEven(rates, lines, revenue), Chart(input, rates, lines, revenue),
            new DnVatMethod(vat.Credit ? "credit" : "direct", vat.Mandatory, vat.BaseRevenue, rates.VatCreditRevenue, vat.Output, vat.Input, vat.Payable, vat.Carry, vat.Status));
    }

    private static List<Scenario> Scenarios(TaxInput input, TaxRates rates, IReadOnlyList<RevenueLine> lines, decimal revenue, decimal cost, decimal deductible)
    {
        var taxableProfit = Math.Max(0, revenue - deductible);
        var aboveThreshold = revenue > rates.TaxFreeRevenue;
        // VAT of a household business: direct method on the whole revenue once it exceeds the threshold.
        var hkdVat = aboveThreshold ? Round(lines.Sum(l => l.Revenue * l.Rate.Vat)) : 0;
        var list = new List<Scenario>();

        // 1. Hộ – theo doanh thu: (revenue − threshold) × industry rate, the deduction shared out by revenue weight.
        {
            var notes = new List<string>();
            string? reason = null;
            decimal pit = 0;
            if (revenue > rates.HkdRevenueMethodCap)
                reason = $"Doanh thu trên {Ty(rates.HkdRevenueMethodCap)} phải tính theo lợi nhuận (từ năm sau năm vượt mốc).";
            else if (aboveThreshold)
                pit = Round(lines.Sum(l => (l.Revenue - rates.TaxFreeRevenue * l.Revenue / revenue) * l.Rate.Pit));
            else
                notes.Add($"Doanh thu từ {Ty(rates.TaxFreeRevenue)} trở xuống: không nộp thuế GTGT, TNCN.");
            notes.Add("Chỉ cần sổ doanh thu; không phải chứng minh chi phí.");
            list.Add(Make(HkdRevenue, "Hộ kinh doanh – thuế theo doanh thu", reason, revenue, cost, hkdVat, pit, 0, 0, notes));
        }

        // 2. Hộ – theo lợi nhuận: (revenue − deductible costs) × 15% (17% above 3 tỷ).
        {
            var notes = new List<string>();
            var rate = revenue > rates.HkdRevenueMethodCap ? rates.PitIncomeHigh : rates.PitIncomeLow;
            var pit = aboveThreshold ? Round(taxableProfit * rate) : 0;
            if (!aboveThreshold) notes.Add($"Doanh thu từ {Ty(rates.TaxFreeRevenue)} trở xuống: không nộp thuế GTGT, TNCN.");
            notes.Add($"Thuế suất {Pct(rate)} trên lợi nhuận; chi phí phải có hóa đơn, chứng từ hợp lệ.");
            notes.Add("Đã chọn thì phải giữ cách này 2 năm liên tục.");
            if (revenue > rates.HkdRevenueMethodCap) notes.Add($"Doanh thu trên {Ty(rates.HkdRevenueMethodCap)}: bắt buộc cách này.");
            list.Add(Make(HkdIncome, "Hộ kinh doanh – thuế theo lợi nhuận", null, revenue, cost, hkdVat, pit, 0, Clamp(input.HkdBookkeepingCost, 0, MaxRevenue), notes));
        }

        // Enterprise: VAT by the method its revenue requires (credit from 1 tỷ, see DnVat), CIT exemption, dividend tax when profit is withdrawn.
        var dnCompliance = Clamp(input.DnComplianceCost, 0, MaxRevenue);
        var v = DnVat(input, rates, lines, cost, deductible);
        var priorRevenue = input.PriorYearRevenue is decimal p && p >= 0 ? p : v.RevenueEx;
        string? exemption = priorRevenue <= rates.CitExemptRevenue
            ? $"Doanh thu năm trước từ {Ty(rates.CitExemptRevenue)} trở xuống: miễn thuế TNDN."
            : input.NewSmeExemption ? "Doanh nghiệp nhỏ và vừa mới thành lập đủ điều kiện: miễn thuế TNDN 3 năm đầu." : null;
        var withdraw = Clamp(input.WithdrawPercent, 0, 100) / 100m;

        // 3. Doanh nghiệp – TNDN theo lợi nhuận: (revenue − deductible costs − compliance), both without the VAT that is credited.
        {
            var notes = new List<string>(v.Notes);
            var rate = v.RevenueEx <= rates.CitLowCap ? rates.CitLow : v.RevenueEx <= rates.CitMidCap ? rates.CitMid : rates.CitStandard;
            var profit = Math.Max(0, v.RevenueEx - v.DeductibleEx - dnCompliance);
            var cit = exemption is null ? Round(profit * rate) : 0;
            notes.Add(exemption ?? $"Thuế suất TNDN {Pct(rate)} trên lợi nhuận.");
            var dividend = Round(Math.Max(0, v.Profit - dnCompliance - cit) * withdraw * rates.DividendRate);
            if (dividend > 0) notes.Add($"Thuế TNCN {Pct(rates.DividendRate)} khi rút lợi nhuận về chủ sở hữu.");
            notes.Add("Phải lập báo cáo tài chính năm.");
            list.Add(Make(DnProfit, "Doanh nghiệp – thuế TNDN theo lợi nhuận", null, revenue, cost, v.Payable, cit, dividend, dnCompliance, notes, v));
        }

        // 4. Doanh nghiệp – TNDN theo % doanh thu (revenue ≤ 3 tỷ, only when costs cannot be determined).
        {
            var notes = new List<string>(v.Notes);
            string? reason = v.RevenueEx > rates.CitLowCap ? $"Chỉ áp dụng cho doanh nghiệp có doanh thu năm từ {Ty(rates.CitLowCap)} trở xuống." : null;
            var cit = reason is null && exemption is null ? Round(v.LineRevenue.Sum(l => l.Revenue * l.Line.Rate.Cit)) : 0;
            if (exemption is not null) notes.Add(exemption);
            notes.Add("Chỉ áp dụng khi không xác định được chi phí; không được tự chọn vì thấy số thuế thấp hơn.");
            notes.Add("Không bắt buộc lập báo cáo tài chính (Thông tư 58/2026/TT-BTC).");
            var dividend = reason is null ? Round(Math.Max(0, v.Profit - dnCompliance - cit) * withdraw * rates.DividendRate) : 0;
            list.Add(Make(DnRevenue, "Doanh nghiệp – thuế TNDN theo % doanh thu", reason, revenue, cost, v.Payable, cit, dividend, dnCompliance, notes, v));
        }
        return list;
    }

    private static Scenario Make(string key, string name, string? reason, decimal revenue, decimal cost, decimal vat, decimal incomeTax, decimal dividendTax,
        decimal compliance, List<string> notes, DnVatCalc? dn = null)
    {
        var total = vat + incomeTax + dividendTax;
        // Money the owner keeps: what customers paid (plus the VAT added on top of the price, if so) − costs − taxes − compliance.
        var net = (dn?.CashIn ?? revenue) - cost - total - compliance;
        return new Scenario(key, name, reason is null, reason, vat, incomeTax, dividendTax, compliance, total,
            revenue > 0 ? Math.Round(total / revenue * 100, 2) : 0, net, notes,
            dn is null ? "direct" : dn.Credit ? "credit" : "direct", dn?.Output ?? 0, dn?.Input ?? 0, dn?.Carry ?? 0);
    }

    // VAT of the enterprise options. Method: credit when the yearly revenue (last year's when given, else this year's without VAT)
    // reaches VatCreditRevenue, or when the visitor registers for it voluntarily; direct otherwise.
    // Credit: output VAT of each line at its rate (rate −1 = not subject to VAT) − input VAT on the share of costs bought with VAT
    // invoices (never more than the share with valid invoices), the input VAT shared out to taxable revenue only. The recovered input
    // VAT is not a cost and the output VAT is not revenue for CIT. Direct: industry rate × revenue, and the VAT is a cost for CIT.
    private static DnVatCalc DnVat(TaxInput input, TaxRates rates, IReadOnlyList<RevenueLine> lines, decimal cost, decimal deductible)
    {
        var revenue = lines.Sum(l => l.Revenue);
        var included = input.PriceIncludesVat;
        decimal Ex(RevenueLine l) => included && l.OutVat > 0 ? Round(l.Revenue / (1 + l.OutVat)) : l.Revenue;
        var exLines = lines.Select(l => (Line: l, Revenue: Ex(l))).ToList();
        var revenueEx = exLines.Sum(l => l.Revenue);
        var hasPrior = input.PriorYearRevenue is decimal p && p >= 0;
        var baseRevenue = hasPrior ? input.PriorYearRevenue!.Value : revenueEx;
        var mandatory = baseRevenue >= rates.VatCreditRevenue;
        var which = hasPrior ? "Doanh thu năm trước" : "Doanh thu năm";
        var notes = new List<string>();

        if (!mandatory && !input.VatCredit)
        {
            var direct = Round(lines.Sum(l => l.Revenue * l.Rate.Vat));
            notes.Add($"Doanh thu dưới {Ty(rates.VatCreditRevenue)}: thuế GTGT trực tiếp theo tỷ lệ ngành trên doanh thu.");
            var status = $"{which} khoảng {Ty(baseRevenue)}, dưới {Ty(rates.VatCreditRevenue)}: doanh nghiệp tính thuế GTGT trực tiếp theo tỷ lệ trên doanh thu. " +
                "Nếu mua vào nhiều hàng hóa, dịch vụ có hóa đơn GTGT, bạn có thể đăng ký tự nguyện khấu trừ để so sánh.";
            return new(false, false, baseRevenue, direct, 0, 0, 0, revenue, revenue - cost - direct, deductible + direct, revenue,
                exLines.Select(l => (l.Line, l.Line.Revenue)).ToList(), notes, status);
        }

        var output = included
            ? exLines.Sum(l => l.Line.Revenue - l.Revenue)
            : Round(lines.Sum(l => l.Revenue * Math.Max(0, l.OutVat)));
        var share = Math.Min(Clamp(input.VatInvoicedCostPercent, 0, 100), Clamp(input.InvoicedCostPercent, 0, 100)) / 100m;
        var rin = Clamp(input.InputVatPercent, 0, 20) / 100m;
        var inputVat = Round(cost * share * rin / (1 + rin));
        var taxable = exLines.Where(l => l.Line.OutVat >= 0).Sum(l => l.Revenue);
        var credited = revenueEx > 0 ? Round(inputVat * taxable / revenueEx) : 0;
        var payable = Math.Max(0, output - credited);
        var carry = Math.Max(0, credited - output);

        notes.Add(mandatory
            ? $"Doanh thu năm từ {Ty(rates.VatCreditRevenue)}: bắt buộc kê khai thuế GTGT khấu trừ (đầu ra − đầu vào)."
            : "Tự nguyện kê khai thuế GTGT khấu trừ (đầu ra − đầu vào).");
        if (credited < inputVat) notes.Add("Thuế đầu vào của phần doanh thu không chịu thuế GTGT không được khấu trừ.");
        if (carry > 0) notes.Add($"Thuế đầu vào lớn hơn đầu ra {Vnd(carry)}: được chuyển sang kỳ sau (chưa tính vào số chủ nhận).");
        if (!included && output > 0) notes.Add($"Giá bán cộng thêm thuế GTGT: khách trả thêm {Vnd(output)}, doanh nghiệp nộp lại phần chênh lệch.");
        notes.Add("Hóa đơn mua vào từ 5 triệu phải thanh toán không dùng tiền mặt mới được khấu trừ.");
        var text = mandatory
            ? $"{which} khoảng {Ty(baseRevenue)}, từ {Ty(rates.VatCreditRevenue)} trở lên: doanh nghiệp bắt buộc kê khai thuế GTGT theo phương pháp khấu trừ (thuế đầu ra trừ thuế đầu vào trên hóa đơn GTGT mua vào)."
            : $"{which} khoảng {Ty(baseRevenue)}, dưới {Ty(rates.VatCreditRevenue)}: bạn đã chọn tự nguyện kê khai khấu trừ.";
        return new(true, mandatory, baseRevenue, payable, output, credited, carry, revenueEx, revenueEx - (cost - credited), Math.Max(0, deductible - credited),
            included ? revenue : revenue + output, exLines, notes, text);
    }

    private static string Vnd(decimal v) => v.ToString("#,0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";

    // Profit at which the two household methods cost the same PIT (only between the threshold and the revenue-method cap).
    private static BreakEven? BreakEven(TaxRates rates, IReadOnlyList<RevenueLine> lines, decimal revenue)
    {
        if (revenue <= rates.TaxFreeRevenue || revenue > rates.HkdRevenueMethodCap || rates.PitIncomeLow <= 0) return null;
        var pitByRevenue = lines.Sum(l => (l.Revenue - rates.TaxFreeRevenue * l.Revenue / revenue) * l.Rate.Pit);
        var profit = Round(pitByRevenue / rates.PitIncomeLow);
        return new BreakEven(profit, Math.Round(profit / revenue * 100, 1));
    }

    // Total tax of every scenario for profit margins 0–40% (costs fully invoiced), drawn as lines in the browser.
    private static IReadOnlyList<ChartPoint> Chart(TaxInput input, TaxRates rates, IReadOnlyList<RevenueLine> lines, decimal revenue)
    {
        if (revenue <= 0) return [];
        var points = new List<ChartPoint>();
        for (var margin = 0; margin <= 40; margin += 2)
        {
            var cost = Round(revenue * (100 - margin) / 100m);
            var s = Scenarios(input with { Cost = cost, InvoicedCostPercent = 100 }, rates, lines, revenue, cost, cost);
            points.Add(new ChartPoint(margin, s.ToDictionary(x => x.Key, x => x.Available ? (decimal?)(x.TotalTax + x.Compliance) : null)));
        }
        return points;
    }

    private static List<RevenueLine> Normalize(TaxInput input, TaxRates rates)
    {
        var byCode = rates.Industries.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        // Output VAT of the line for the credit method: 10, 8, 5 or 0 (%), or −1 when the goods or services are not subject to VAT.
        decimal OutVat(TaxLine l) => (l.Vat ?? input.OutputVatPercent) switch { 10 => 0.10m, 8 => 0.08m, 5 => 0.05m, 0 => 0m, -1 => -1m, _ => 0.10m };
        return (input.Lines ?? [])
            .Where(l => l.Code is not null && byCode.ContainsKey(l.Code) && l.Revenue > 0)
            .GroupBy(l => (byCode[l.Code!].Code, OutVat(l)))
            .Select(g => new RevenueLine(byCode[g.Key.Code], Clamp(g.Sum(x => x.Revenue), 0, MaxRevenue), g.Key.Item2))
            .Take(12)
            .ToList();
    }

    private static decimal Round(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);

    private static decimal Clamp(decimal v, decimal min, decimal max) => v < min ? min : v > max ? max : v;

    // "1,5" / "1.5" / "1,5%" → 0.015. Empty or invalid → fallback.
    public static decimal Pct(string? text, decimal fallback = 0)
    {
        var t = (text ?? "").Trim().TrimEnd('%').Trim().Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 && v <= 100 ? v / 100m : fallback;
    }

    // "1.000.000.000" / "1000000000" → 1000000000. Empty or invalid → fallback.
    public static decimal Money(string? text, decimal fallback)
    {
        var t = new string((text ?? "").Where(char.IsDigit).ToArray());
        return t.Length is > 0 and <= 15 && decimal.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }

    private static string Pct(decimal rate) => (rate * 100).ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + "%";

    public static string Short(decimal amount) => Ty(amount);

    private static string Ty(decimal amount) => amount >= 1_000_000_000m
        ? (amount / 1_000_000_000m).ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + " tỷ"
        : (amount / 1_000_000m).ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + " triệu";
}

public sealed record IndustryRate(string Code, string Label, decimal Vat, decimal Pit, decimal Cit);

public sealed record TaxRates(IReadOnlyList<IndustryRate> Industries)
{
    public decimal TaxFreeRevenue { get; init; } = 1_000_000_000m;
    public decimal HkdRevenueMethodCap { get; init; } = 3_000_000_000m;
    public decimal PitIncomeLow { get; init; } = 0.15m;
    public decimal PitIncomeHigh { get; init; } = 0.17m;
    public decimal CitExemptRevenue { get; init; } = 1_000_000_000m;
    public decimal CitLowCap { get; init; } = 3_000_000_000m;
    public decimal CitMidCap { get; init; } = 50_000_000_000m;
    public decimal CitLow { get; init; } = 0.15m;
    public decimal CitMid { get; init; } = 0.17m;
    public decimal CitStandard { get; init; } = 0.20m;
    public decimal DividendRate { get; init; } = 0.05m;
    public decimal VatCreditRevenue { get; init; } = 1_000_000_000m; // enterprise: credit method mandatory from this yearly revenue
}

public sealed record TaxLine(string? Code, decimal Revenue)
{
    public decimal? Vat { get; init; } // output VAT % for the credit method: 10, 8, 5, 0, or −1 = not subject to VAT; null = TaxInput.OutputVatPercent
}

public sealed record TaxInput
{
    public IReadOnlyList<TaxLine>? Lines { get; init; }
    public decimal Cost { get; init; }                     // all costs of the year, đồng
    public decimal InvoicedCostPercent { get; init; } = 100; // share of the costs backed by valid invoices
    public decimal HkdBookkeepingCost { get; init; }       // bookkeeping service a household needs for the income method
    public decimal DnComplianceCost { get; init; }         // accounting, digital signature, e-invoice, financial statements
    public decimal? PriorYearRevenue { get; init; }        // enterprise: revenue of the previous year (null: same as this year)
    public bool NewSmeExemption { get; init; }
    public bool VatCredit { get; init; }                   // enterprise below the threshold registers for the credit method voluntarily
    public decimal OutputVatPercent { get; init; } = 10;   // output VAT of lines that do not set their own
    public bool PriceIncludesVat { get; init; } = true;    // the revenue entered is what customers pay, VAT included
    public decimal VatInvoicedCostPercent { get; init; } = 80; // share of the costs bought with VAT invoices (input VAT credited)
    public decimal InputVatPercent { get; init; } = 10;    // usual VAT rate on those purchases
    public decimal WithdrawPercent { get; init; } = 100;   // share of the after-tax profit paid to the owner
}

public sealed record RevenueLine(IndustryRate Rate, decimal Revenue, decimal OutVat = 0.10m);

/// <summary>Enterprise VAT: Payable = Output − Input (credit) or the direct amount; RevenueEx/DeductibleEx are the CIT base, Profit the
/// accounting profit before CIT and compliance, CashIn what customers pay.</summary>
public sealed record DnVatCalc(bool Credit, bool Mandatory, decimal BaseRevenue, decimal Payable, decimal Output, decimal Input, decimal Carry,
    decimal RevenueEx, decimal Profit, decimal DeductibleEx, decimal CashIn, IReadOnlyList<(RevenueLine Line, decimal Revenue)> LineRevenue,
    IReadOnlyList<string> Notes, string Status);

public sealed record DnVatMethod(string Method, bool Mandatory, decimal BaseRevenue, decimal Threshold, decimal Output, decimal Input, decimal Payable,
    decimal Carry, string Text);

public sealed record Scenario(string Key, string Name, bool Available, string? Reason, decimal Vat, decimal IncomeTax, decimal DividendTax,
    decimal Compliance, decimal TotalTax, decimal EffectiveRate, decimal OwnerNet, IReadOnlyList<string> Notes,
    string VatMethod = "direct", decimal VatOutput = 0, decimal VatInput = 0, decimal VatCarry = 0);

public sealed record BreakEven(decimal Profit, decimal MarginPercent);

public sealed record ChartPoint(int Margin, IReadOnlyDictionary<string, decimal?> Totals);

public sealed record TaxResult(decimal Revenue, decimal Cost, decimal DeductibleCost, decimal Profit, IReadOnlyList<Scenario> Scenarios, string? Best,
    BreakEven? BreakEven, IReadOnlyList<ChartPoint> Chart, DnVatMethod? DnVat = null);
