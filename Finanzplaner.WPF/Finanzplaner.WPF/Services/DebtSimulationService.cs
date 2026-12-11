namespace Finanzplaner_Wpf;

public sealed record DebtSimulation(DateTime? End, decimal Interest, decimal Fees, decimal Remaining,
    decimal ReleasedMonthly, bool MissingRates, IReadOnlyList<DebtSimulationMonth> Months);
public sealed record DebtSimulationMonth(DateTime Month, decimal Debt, decimal Extra, decimal Released);

public static class DebtSimulationService
{
    private sealed class Balance(PaymentObligation item, DebtDetails details, decimal remaining)
    {
        public PaymentObligation Item { get; } = item;
        public DebtDetails Details { get; } = details;
        public decimal Remaining { get; set; } = remaining;
        public bool Active => Item.Status is ObligationStatus.Aktiv or ObligationStatus.Geplant;
        public bool FeesAdded { get; set; }
    }

    public static DebtSimulation Simulate(FinanceData data, DateTime today, DebtStrategy strategy, decimal extra)
    {
        DateTime current = PaymentCalculationService.Month(today);
        var details = data.Wealth.Debts.ToDictionary(x => x.ObligationId);
        var balances = data.Obligations.Select(x => new Balance(x,
            details.GetValueOrDefault(x.Id) ?? new(x.Id, null, 0, null, int.MaxValue, true),
            PaymentCalculationService.Remaining(data, x))).Where(x => x.Remaining > 0).ToArray();
        var projections = balances.Select(x => PaymentCalculationService.Project(data, x.Item, today)).ToArray();
        bool missing = balances.Any(x => !x.Details.AnnualRate.HasValue);
        bool critical = WealthCalculationService.HasCriticalDebt(data, today, projections);
        var mandatoryById = projections.ToDictionary(x => x.Obligation.Id, x => x.Rates
            .Select(r => (r.Date, r.Amount)).Concat(x.Specials.Select(r => (r.Date, r.Amount)))
            .GroupBy(r => r.Date < current ? current : PaymentCalculationService.Month(r.Date))
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Amount)));
        decimal interest = 0, fees = 0, released = 0;
        var points = new List<DebtSimulationMonth>();

        for (int i = 0; i < 600 && balances.Any(x => x.Remaining > 0); i++)
        {
            DateTime month = current.AddMonths(i);
            DateTime next = month.AddMonths(1);
            decimal actual = data.Payments.Where(x => x.PaymentDate >= month && x.PaymentDate < next).Sum(x => x.Amount);
            decimal spend = data.Expenses.Where(x => FinancialForecastService.DueIn(x, month)).Sum(x => x.Amount) + actual;
            var due = balances.Where(x => x.Active && x.Remaining > 0 &&
                (x.Item.ResumeFrom ?? x.Item.PaymentStartDate) < next).ToArray();
            foreach (var balance in due)
            {
                if (!balance.FeesAdded)
                {
                    balance.Remaining += balance.Details.Fees;
                    fees += balance.Details.Fees;
                    balance.FeesAdded = true;
                }
                decimal costs = decimal.Round(balance.Remaining * (balance.Details.AnnualRate ?? 0) / 1200, 2, MidpointRounding.AwayFromZero);
                interest += costs;
                balance.Remaining += costs;
                var schedule = mandatoryById[balance.Item.Id];
                var amount = schedule.GetValueOrDefault(month);
                if (amount == 0 && (schedule.Count == 0 || month > schedule.Keys.Max()))
                    amount = balance.Item.MonthlyInstallment;
                decimal paid = Math.Min(amount, balance.Remaining);
                balance.Remaining -= paid;
                spend += paid;
            }

            decimal budget = i == 0 && critical ? 0 : Math.Max(0, Math.Min(extra, data.Income.Values.Sum() - spend));
            decimal used = 0;
            var eligible = due.Where(x => x.Remaining > 0 && x.Details.AllowExtra)
                .OrderBy(x => x.Details.CourtDeadline ?? DateTime.MaxValue)
                .ThenBy(x => strategy switch
                {
                    DebtStrategy.Schneeball => x.Remaining,
                    DebtStrategy.Lawine => -(x.Details.AnnualRate ?? 0),
                    _ => x.Details.Priority
                }).ThenBy(x => x.Item.Id);
            foreach (var balance in eligible)
            {
                decimal paid = Math.Min(budget - used, balance.Remaining);
                balance.Remaining -= paid;
                used += paid;
            }

            decimal freed = due.Where(x => x.Remaining == 0).Sum(x => x.Item.MonthlyInstallment);
            released += freed;
            points.Add(new(month, balances.Sum(x => x.Remaining), used, freed));
        }
        decimal remaining = balances.Sum(x => x.Remaining);
        return new(remaining == 0 ? points.LastOrDefault()?.Month ?? current : null,
            interest, fees, remaining, released, missing, points);
    }
}
