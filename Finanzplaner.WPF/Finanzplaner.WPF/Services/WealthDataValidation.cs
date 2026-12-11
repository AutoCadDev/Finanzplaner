using System.IO;

namespace Finanzplaner_Wpf;

internal static class WealthDataValidation
{
    private static bool Distinct(IEnumerable<Guid> ids)
    {
        var unique = new HashSet<Guid>();
        return ids.All(id => id != Guid.Empty && unique.Add(id));
    }

    private static bool Percent(decimal value) => value is >= -99 and <= 100;
    private static bool FirstOfMonth(DateTime month) => month == PaymentCalculationService.Month(month);

    public static void Validate(FinanceData data)
    {
        var w = data.Wealth;
        if (w.Accounts is null || w.Transfers is null || w.Goals is null || w.Investments is null || w.Debts is null ||
            w.Rules is null || w.Funding is null || w.Approvals is null || w.Closures is null ||
            w.Milestones is null || w.NecessaryExpenseIds is null || w.Stability is null ||
            w.Emergency is null || w.Scenarios is null)
            throw new InvalidDataException("Der Vermögensplan ist unvollständig.");
        var ids = w.Accounts.Select(x => x.Id).ToHashSet();
        var goalIds = data.SavingsGoals.Select(x => x.Id).ToHashSet();
        var debtIds = data.Obligations.Select(x => x.Id).ToHashSet();
        var investmentIds = w.Investments.Select(x => x.Id).ToHashSet();
        if (!Distinct(w.Transfers.Select(x => x.Id)) ||
            w.Transfers.Any(x => x.From == x.To || !ids.Contains(x.From) || !ids.Contains(x.To) ||
                x.Amount <= 0 || x.Recorded.Date > DateTime.Today) || !Distinct(w.Accounts.Select(x => x.Id)) || !Distinct(w.Investments.Select(x => x.Id)) ||
            !Distinct(w.Debts.Select(x => x.ObligationId)) || !Distinct(w.Rules.Select(x => x.Id)) ||
            !Distinct(w.Funding.Select(x => x.Id)) || !Distinct(w.Approvals.Select(x => x.Id)) ||
            !Distinct(w.Closures.Select(x => x.Id)) || !Distinct(w.Milestones.Select(x => x.Id)) ||
            w.Accounts.Any(x => string.IsNullOrWhiteSpace(x.Name) || !Enum.IsDefined(x.Kind) ||
                !Enum.IsDefined(x.Availability) || x.OpeningValue < 0 || !Percent(x.AnnualRate) || x.MonthlyDeposit < 0 ||
                x.EmergencyReserve && !WealthCalculationService.Liquid(x) || x.History is null ||
                x.History.Any(b => b.Value < 0 || b.Date.Date > DateTime.Today) ||
                x.History.Select(b => b.Date.Date).Distinct().Count() != x.History.Count) ||
            w.Goals.Any(x => !goalIds.Contains(x.Key) || x.Value is null ||
                x.Value.AccountId is Guid account && !ids.Contains(account) || !Percent(x.Value.AnnualRate) ||
                !Enum.IsDefined(x.Value.Status) || !Enum.IsDefined(x.Value.Category) || x.Value.TargetAge is < 1 or > 80 ||
                x.Value.Deposits is null || !Distinct(x.Value.Deposits.Select(p => p.Id)) ||
                x.Value.Deposits.Any(p => p.Amount <= 0 || p.Date.Date > DateTime.Today)) ||
            w.Debts.Any(x => !debtIds.Contains(x.ObligationId) || x.AnnualRate is < 0 or > 100 || x.Fees < 0) ||
            w.Investments.Any(x => x.AccountId is Guid account && !ids.Contains(account) || x.CurrentValue < 0 ||
                x.PaidCapital < 0 || x.MonthlyRate < 0 || !Percent(x.AnnualReturn) || x.AnnualCost < 0 ||
                x.AnnualReturn - x.AnnualCost <= -100 || x.Years is < 1 or > 50 || x.Day is < 1 or > 31 ||
                !Enum.IsDefined(x.Kind) || !Enum.IsDefined(x.Status)) ||
            w.Rules.Any(r => !Enum.IsDefined(r.Target) || !Enum.IsDefined(r.Kind) ||
                r.Target == AllocationTarget.Sparziel && (r.TargetId is not Guid g || !goalIds.Contains(g)) ||
                r.Target == AllocationTarget.Sparplan && (r.TargetId is not Guid i || !investmentIds.Contains(i)) ||
                r.Amount <= 0 || r.Kind == AllocationKind.Prozent && r.Amount > 100 ||
                r.Minimum < 0 || r.Maximum < r.Minimum || r.Phase is < 1 or > 5) ||
            w.Funding.Any(x => !FirstOfMonth(x.Month) || !Enum.IsDefined(x.Kind) || x.Amount <= 0 ||
                x.Recurring && x.Kind is FundingKind.Sonderzahlung or FundingKind.Steuerrückerstattung) ||
            w.Approvals.Any(x => !FirstOfMonth(x.Month) || string.IsNullOrWhiteSpace(x.SourceKey) || x.Budget < 0 ||
                x.Lines is null || x.Lines.Any(line => line.Amount <= 0) || x.Lines.Sum(line => line.Amount) > x.Budget) ||
            w.Closures.Any(x => !FirstOfMonth(x.Month) || x.Month > DateTime.Today || x.Checklist is null ||
                x.Assets < 0 || x.Debt < 0 || x.Reserve < 0 || x.Reserve > x.Assets ||
                x.ActualIncome < 0 || x.ActualCosts < 0 || x.PlanIncome < 0 || x.PlanCosts < 0 || x.NextSavings < 0) ||
            w.Milestones.Any(x => !Enum.IsDefined(x.Kind) || x.Target < 0 || x.AchievedOn > DateTime.Today) ||
            w.Stability.OverridePhase is < 1 or > 5 || w.Stability.CourtWarningDays is < 0 or > 365 || w.Stability.StarterReserve <= 0 || w.Stability.SecurityMonths < 0 ||
            w.Stability.MaximumDebt < 0 || w.Stability.MinimumSurplus < 0 || w.Stability.OptimizationSavingsRate < 0 ||
            !Enum.IsDefined(w.Emergency.Target) || w.Emergency.CustomTarget <= 0 || w.Emergency.NecessaryExpenses <= 0 ||
            !Percent(w.Scenarios.Conservative) || !Percent(w.Scenarios.Medium) || !Percent(w.Scenarios.Optimistic) ||
            w.Strategy is ProjectionInput p && (p.Months is < 1 or > 600 || p.Capital < 0 || p.Monthly < 0 ||
                p.OneTime < 0 || p.Cost < 0 || p.Increase <= -100 || p.Inflation <= -100 ||
                new[] { w.Scenarios.Conservative, w.Scenarios.Medium, w.Scenarios.Optimistic }.Min() - p.Cost <= -100 ||
                p.AdditionalDeposits?.Any(x => x.Month < 1 || x.Month > p.Months || x.Amount <= 0) == true))
            throw new InvalidDataException("Der Vermögensplan enthält ungültige Beträge, Zuordnungen oder Zeiträume.");
    }
}
