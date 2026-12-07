namespace Finanzplaner_Wpf;

public sealed record ForecastMonth(DateTime Month, decimal Income, decimal RecurringExpenses,
    decimal OneOffExpenses, decimal PlannedRates, decimal PlannedRepayments,
    decimal PaidRates, decimal PaidRepayments, decimal RemainingDebt, decimal ReleasedInstallments)
{
    public decimal Outflow => RecurringExpenses + OneOffExpenses + PlannedRates +
        PlannedRepayments + PaidRates + PaidRepayments;
    public decimal Surplus => Income - Outflow;
}

public sealed record MonthlyPayments(decimal PlannedRates, decimal PlannedRepayments,
    decimal PaidRates, decimal PaidRepayments)
{
    public decimal Planned => PlannedRates + PlannedRepayments;
    public decimal Paid => PaidRates + PaidRepayments;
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

    public static MonthlyPayments PaymentsIn(DateTime month, DateTime current,
        IEnumerable<DebtProjection> projections, IEnumerable<PaymentTransaction> transactions)
    {
        DateTime next = month.AddMonths(1);
        bool ScheduledInMonth(DateTime date) => date < next && (month == current || date >= month);
        var booked = transactions.Where(x => x.PaymentDate >= month && x.PaymentDate < next).ToArray();
        return new(
            projections.SelectMany(x => x.Rates).Where(x => ScheduledInMonth(x.Date)).Sum(x => x.Amount),
            projections.SelectMany(x => x.Specials).Where(x => ScheduledInMonth(x.Date)).Sum(x => x.Amount),
            booked.Where(x => x.Type == PaymentType.ReguläreRate).Sum(x => x.Amount),
            booked.Where(x => x.Type == PaymentType.Sondertilgung).Sum(x => x.Amount));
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
            var payments = PaymentsIn(month, current, projections, data.Payments);
            // Erfasste Zahlungen sind bereits in der Ausgangsrestschuld enthalten.
            remaining = Math.Max(0, remaining - payments.Planned);
            result.Add(new(month, income,
                expenses.Where(x => x.Interval != PaymentInterval.Einmalig).Sum(x => x.Amount),
                expenses.Where(x => x.Interval == PaymentInterval.Einmalig).Sum(x => x.Amount),
                payments.PlannedRates, payments.PlannedRepayments, payments.PaidRates, payments.PaidRepayments,
                remaining, projections.Where(x => x.EndDate >= month && x.EndDate < next)
                    .Sum(x => x.Obligation.MonthlyInstallment)));
        }

        return result;
    }
}
