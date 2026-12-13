using System.Globalization;
using TAWebsite.Core.Content;

namespace TAWebsite.Core.Tools;

// Công cụ "So sánh cách tính thuế": estimates the yearly tax of one business under the four ways open to a household
// business (hộ kinh doanh) or an enterprise with revenue up to about 10 tỷ, so the visitor can compare them.
// Legal basis (12/2026): Luật Thuế TNCN 109/2025/QH15 + NĐ 68/2026/NĐ-CP as amended by NĐ 141/2026/NĐ-CP (threshold 1 tỷ),
// Luật Thuế TNDN 67/2025/QH15 + NĐ 320/2025/NĐ-CP (15% / 17% / 20%, % of revenue when costs cannot be determined,
// exemption up to 1 tỷ added by NĐ 141/2026), Luật Thuế GTGT 48/2024/QH15 (direct-method rates).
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
            DividendRate = Pct(c["dividendRate"], 0.05m)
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
        return new TaxResult(revenue, cost, deductible, revenue - cost, scenarios, best?.Key, BreakEven(rates, lines, revenue), Chart(input, rates, lines, revenue));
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

        // Enterprise: VAT by the chosen method (no 1 tỷ threshold for VAT), CIT exemption, dividend tax when profit is withdrawn.
        var dnCompliance = Clamp(input.DnComplianceCost, 0, MaxRevenue);
        decimal dnVat;
        var vatNote = "";
        if (input.VatCredit)
        {
            var r = Clamp(input.OutputVatPercent, 0, 20) / 100m;
            dnVat = Round(Math.Max(0, revenue - deductible) * r / (1 + r));
            vatNote = $"Thuế GTGT khấu trừ {Pct(r)}, ước tính trên phần giá trị tăng thêm (doanh thu − chi phí có hóa đơn).";
        }
        else
        {
            dnVat = Round(lines.Sum(l => l.Revenue * l.Rate.Vat));
            vatNote = "Thuế GTGT trực tiếp theo tỷ lệ ngành trên toàn bộ doanh thu.";
        }
        var priorRevenue = input.PriorYearRevenue is decimal p && p >= 0 ? p : revenue;
        string? exemption = priorRevenue <= rates.CitExemptRevenue
            ? $"Doanh thu năm trước từ {Ty(rates.CitExemptRevenue)} trở xuống: miễn thuế TNDN."
            : input.NewSmeExemption ? "Doanh nghiệp nhỏ và vừa mới thành lập đủ điều kiện: miễn thuế TNDN 3 năm đầu." : null;
        var withdraw = Clamp(input.WithdrawPercent, 0, 100) / 100m;

        // 3. Doanh nghiệp – TNDN theo lợi nhuận.
        {
            var notes = new List<string> { vatNote };
            var rate = revenue <= rates.CitLowCap ? rates.CitLow : revenue <= rates.CitMidCap ? rates.CitMid : rates.CitStandard;
            var profit = Math.Max(0, revenue - deductible - dnCompliance);
            var cit = exemption is null ? Round(profit * rate) : 0;
            notes.Add(exemption ?? $"Thuế suất TNDN {Pct(rate)} trên lợi nhuận.");
            var dividend = Round(Math.Max(0, revenue - cost - dnCompliance - dnVat - cit) * withdraw * rates.DividendRate);
            if (dividend > 0) notes.Add($"Thuế TNCN {Pct(rates.DividendRate)} khi rút lợi nhuận về chủ sở hữu.");
            notes.Add("Phải lập báo cáo tài chính năm.");
            list.Add(Make(DnProfit, "Doanh nghiệp – thuế TNDN theo lợi nhuận", null, revenue, cost, dnVat, cit, dividend, dnCompliance, notes));
        }

        // 4. Doanh nghiệp – TNDN theo % doanh thu (revenue ≤ 3 tỷ, only when costs cannot be determined).
        {
            var notes = new List<string> { vatNote };
            string? reason = revenue > rates.CitLowCap ? $"Chỉ áp dụng cho doanh nghiệp có doanh thu năm từ {Ty(rates.CitLowCap)} trở xuống." : null;
            var cit = reason is null && exemption is null ? Round(lines.Sum(l => l.Revenue * l.Rate.Cit)) : 0;
            if (exemption is not null) notes.Add(exemption);
            notes.Add("Chỉ áp dụng khi không xác định được chi phí; không được tự chọn vì thấy số thuế thấp hơn.");
            notes.Add("Không bắt buộc lập báo cáo tài chính (Thông tư 58/2026/TT-BTC).");
            var dividend = reason is null ? Round(Math.Max(0, revenue - cost - dnCompliance - dnVat - cit) * withdraw * rates.DividendRate) : 0;
            list.Add(Make(DnRevenue, "Doanh nghiệp – thuế TNDN theo % doanh thu", reason, revenue, cost, dnVat, cit, dividend, dnCompliance, notes));
        }
        return list;
    }

    private static Scenario Make(string key, string name, string? reason, decimal revenue, decimal cost, decimal vat, decimal incomeTax, decimal dividendTax,
        decimal compliance, List<string> notes)
    {
        var total = vat + incomeTax + dividendTax;
        var net = revenue - cost - total - compliance;
        return new Scenario(key, name, reason is null, reason, vat, incomeTax, dividendTax, compliance, total,
            revenue > 0 ? Math.Round(total / revenue * 100, 2) : 0, net, notes);
    }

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
        return (input.Lines ?? [])
            .Where(l => l.Code is not null && byCode.ContainsKey(l.Code) && l.Revenue > 0)
            .GroupBy(l => byCode[l.Code!].Code)
            .Select(g => new RevenueLine(byCode[g.Key], Clamp(g.Sum(x => x.Revenue), 0, MaxRevenue)))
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
}

public sealed record TaxLine(string? Code, decimal Revenue);

public sealed record TaxInput
{
    public IReadOnlyList<TaxLine>? Lines { get; init; }
    public decimal Cost { get; init; }                     // all costs of the year, đồng
    public decimal InvoicedCostPercent { get; init; } = 100; // share of the costs backed by valid invoices
    public decimal HkdBookkeepingCost { get; init; }       // bookkeeping service a household needs for the income method
    public decimal DnComplianceCost { get; init; }         // accounting, digital signature, e-invoice, financial statements
    public decimal? PriorYearRevenue { get; init; }        // enterprise: revenue of the previous year (null: same as this year)
    public bool NewSmeExemption { get; init; }
    public bool VatCredit { get; init; }
    public decimal OutputVatPercent { get; init; } = 10;
    public decimal WithdrawPercent { get; init; } = 100;   // share of the after-tax profit paid to the owner
}

public sealed record RevenueLine(IndustryRate Rate, decimal Revenue);

public sealed record Scenario(string Key, string Name, bool Available, string? Reason, decimal Vat, decimal IncomeTax, decimal DividendTax,
    decimal Compliance, decimal TotalTax, decimal EffectiveRate, decimal OwnerNet, IReadOnlyList<string> Notes);

public sealed record BreakEven(decimal Profit, decimal MarginPercent);

public sealed record ChartPoint(int Margin, IReadOnlyDictionary<string, decimal?> Totals);

public sealed record TaxResult(decimal Revenue, decimal Cost, decimal DeductibleCost, decimal Profit, IReadOnlyList<Scenario> Scenarios, string? Best,
    BreakEven? BreakEven, IReadOnlyList<ChartPoint> Chart);
