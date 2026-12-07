namespace Finanzplaner_Wpf;

public sealed record ForecastMonth(DateTime Month, decimal Income, decimal RecurringExpenses,
    decimal OneOffExpenses, decimal PlannedRates, decimal PlannedRepayments,
    decimal PaidRates, decimal PaidRepayments, decimal RemainingDebt, decimal ReleasedInstallments)
{
    public decimal Outflow => RecurringExpenses + OneOffExpenses + PlannedRates +
        PlannedRepayments + PaidRates + PaidRepayments;
    public decimal Surplus => Income - Outflow;
}

public static class FinancialForecastService
{
    public static bool Included(Expense expense) => expense.IsActive && expense.LinkedObligationId is null;

    private static int IntervalMonths(PaymentInterval interval) => interval switch
    {
        PaymentInterval.Monatlich => 1,
        PaymentInterval.Vierteljährlich => 3,
        PaymentInterval.Halbjährlich => 6,
        PaymentInterval.Jährlich => 12,
        _ => 0
    };

    public static decimal MonthlyAverage(Expense expense)
    {
        int months = IntervalMonths(expense.Interval);
        return Included(expense) && months > 0 ? expense.Amount / months : 0;
    }

    public static bool DueIn(Expense expense, DateTime month)
    {
        var due = expense.NextDueDate;
        int difference = (month.Year - due.Year) * 12 + month.Month - due.Month;
        int interval = IntervalMonths(expense.Interval);
        return Included(expense) && difference >= 0 &&
            (interval == 0 ? difference == 0 : difference % interval == 0);
    }

    public static List<ForecastMonth> Build(FinanceData data, DateTime today, int count,
        IReadOnlyList<DebtProjection> projections)
    {
        DateTime current = PaymentCalculationService.Month(today);
        decimal remaining = data.Obligations.Sum(x => PaymentCalculationService.Remaining(data, x));
        decimal income = data.Income.Values.Sum();
        var result = new List<ForecastMonth>();

        for (int i = 0; i < count; i++)
        {
            DateTime month = current.AddMonths(i);
            DateTime next = month.AddMonths(1);
            var expenses = data.Expenses.Where(x => DueIn(x, month)).ToArray();
            var booked = data.Payments.Where(x => x.PaymentDate >= month && x.PaymentDate < next);
            decimal rates = projections.SelectMany(x => x.Rates)
                .Where(x => x.Date < next && (i == 0 || x.Date >= month)).Sum(x => x.Amount);
            decimal specials = projections.SelectMany(x => x.Specials)
                .Where(x => x.Date < next && (i == 0 || x.Date >= month)).Sum(x => x.Amount);
            // Erfasste Zahlungen sind bereits in der Ausgangsrestschuld enthalten.
            remaining = Math.Max(0, remaining - rates - specials);
            result.Add(new(month, income,
                expenses.Where(x => x.Interval != PaymentInterval.Einmalig).Sum(x => x.Amount),
                expenses.Where(x => x.Interval == PaymentInterval.Einmalig).Sum(x => x.Amount),
                rates, specials,
                booked.Where(x => x.Type == PaymentType.ReguläreRate).Sum(x => x.Amount),
                booked.Where(x => x.Type == PaymentType.Sondertilgung).Sum(x => x.Amount),
                remaining, projections.Where(x => x.EndDate >= month && x.EndDate < next)
                    .Sum(x => x.Obligation.MonthlyInstallment)));
        }

        return result;
    }
}
