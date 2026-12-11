namespace Finanzplaner_Wpf;

public sealed record MilestoneProgress(decimal Progress, decimal? Missing, DateTime? Estimate, bool Reached);

public static class WealthMilestoneService
{
    public static MilestoneProgress Evaluate(WealthMilestone milestone, WealthPosition position, bool overdue,
        DateTime today, DateTime? payoff, decimal reserveMonthly, IReadOnlyList<GrowthPoint> projection,
        decimal originalDebt)
    {
        if (milestone.Kind == MilestoneKind.KeineÜberfälligenForderungen)
            return new(overdue ? 0 : 100, null, overdue ? null : today, !overdue);
        if (milestone.Kind == MilestoneKind.Schuldenfreiheit)
        {
            decimal progress = originalDebt > 0 ? Math.Clamp(100 * (1 - position.Debt / originalDebt), 0, 100) : 0;
            return new(position.Debt == 0 ? 100 : progress, position.Debt, payoff, position.Debt == 0);
        }

        decimal amount = milestone.Kind == MilestoneKind.Rücklagen ? position.Reserve : position.Net;
        decimal gap = Math.Max(0, milestone.Target - amount);
        DateTime? estimate = gap == 0 ? today : milestone.Kind == MilestoneKind.Rücklagen
            ? CompoundGrowthService.ReachDate(amount, milestone.Target, reserveMonthly, 0, today)
            : projection.FirstOrDefault(x => x.Net >= milestone.Target) is GrowthPoint hit ? today.AddMonths(hit.Month) : null;
        return new(milestone.Target > 0 ? Math.Clamp(amount / milestone.Target * 100, 0, 100) : 100, gap,
            estimate, gap == 0);
    }
}
