namespace Finanzplaner_Wpf;

public sealed record MilestoneProgress(decimal Progress, decimal? Missing, DateTime? Estimate, bool Reached);

public static class WealthMilestoneService
{
    public static MilestoneProgress Evaluate(WealthMilestone milestone, WealthPosition position, bool overdue,
        DateTime today, DateTime? payoff, decimal reserveMonthly, IReadOnlyList<GrowthPoint> projection)
    {
        if (milestone.Kind == MilestoneKind.KeineÜberfälligenForderungen)
            return new(overdue ? 0 : 100, null, overdue ? null : today, !overdue);
        if (milestone.Kind == MilestoneKind.Schuldenfreiheit)
        {
            decimal progress = projection.Count == 0 ? 0 :
                Math.Max(0, 100 - position.Debt / Math.Max(1, projection[0].RemainingDebt) * 100);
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
