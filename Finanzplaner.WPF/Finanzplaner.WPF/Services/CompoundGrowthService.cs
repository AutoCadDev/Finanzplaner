namespace Finanzplaner_Wpf;

public sealed record GrowthPoint(int Month, decimal PaidIn, decimal Value, decimal RealValue,
    decimal RemainingDebt, decimal ReleasedContribution)
{
    public decimal Growth => Value - PaidIn;
    public decimal Net => Value - RemainingDebt;
}

public static class CompoundGrowthService
{
    public static decimal MonthlyFactor(decimal annualRate) =>
        (decimal)Math.Pow(1 + (double)annualRate / 100, 1d / 12d);

    public static IReadOnlyList<GrowthPoint> Project(ProjectionInput input, decimal annualReturn,
        IReadOnlyList<ForecastMonth>? debt = null, decimal initialDebt = 0)
    {
        decimal invested = input.Capital + input.OneTime;
        decimal value = invested;
        decimal contribution = input.Monthly;
        decimal released = 0;
        decimal growth = MonthlyFactor(annualReturn - input.Cost);
        decimal inflation = MonthlyFactor(input.Inflation);
        decimal priceLevel = 1;
        decimal debtBalance = initialDebt;
        var additional = (input.AdditionalDeposits ?? Array.Empty<ProjectionDeposit>()).ToLookup(x => x.Month);
        var points = new List<GrowthPoint> { new(0, invested, value, value, debtBalance, released) };

        for (int month = 1; month <= input.Months; month++)
        {
            if (month > 1 && (month - 1) % 12 == 0)
                contribution *= 1 + input.Increase / 100;
            decimal paid = contribution + (input.ReinvestReleased ? released : 0) + additional[month].Sum(x => x.Amount);
            invested += paid;
            value = value * growth + paid;
            priceLevel *= inflation;
            if (debt is not null && month <= debt.Count)
                debtBalance = debt[month - 1].RemainingDebt;
            points.Add(new(month, invested, value, value / priceLevel, debtBalance,
                input.ReinvestReleased ? released : 0));
            if (debt is not null && month <= debt.Count)
                released += debt[month - 1].ReleasedInstallments;
        }
        return points;
    }

    public static DateTime? ReachDate(decimal balance, decimal target, decimal payment, decimal rate, DateTime today)
    {
        if (balance >= target) return today.Date;
        if (balance == 0 && payment <= 0) return null;
        decimal multiplier = MonthlyFactor(rate);
        for (int month = 1; month <= 600; month++)
        {
            balance = balance * multiplier + payment;
            if (balance >= target) return today.Date.AddMonths(month);
        }
        return null;
    }

    public static int MonthsUntil(DateTime today, DateTime target) =>
        Math.Max(0, (target.Year - today.Year) * 12 + target.Month - today.Month - (target.Day < today.Day ? 1 : 0));

    public static decimal? RequiredRate(decimal balance, decimal target, decimal rate, int months)
    {
        if (balance >= target) return 0;
        if (months <= 0) return null;
        decimal multiplier = MonthlyFactor(rate);
        decimal annuity = 0;
        for (int month = 0; month < months; month++)
        {
            balance *= multiplier;
            annuity = annuity * multiplier + 1;
        }
        return decimal.Ceiling(Math.Max(0, (target - balance) / annuity) * 100) / 100;
    }
}
