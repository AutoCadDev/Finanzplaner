namespace Finanzplaner_Wpf;

public enum PaymentAllocationKind { Expense, Obligation }

public sealed record PaymentAllocation(Guid Id, PaymentAllocationKind Kind, string Name, string Category,
    Payer Payer, decimal Expenses, decimal Planned, decimal Booked)
{
    public decimal Total => Expenses + Planned + Booked;
}

public static class PaymentAllocationService
{
    public static IEnumerable<PaymentAllocation> ForMonth(FinanceData data, DateTime today,
        DateTime month, IReadOnlyList<DebtProjection> projections)
    {
        DateTime current = PaymentCalculationService.Month(today);
        month = PaymentCalculationService.Month(month);

        // Bei verknüpften Ausgaben ist die Verpflichtung der einzige Eintrag in der Zahlungsplanung.
        foreach (var expense in data.Expenses.Where(x => x.LinkedObligationId is null))
            yield return new(expense.Id, PaymentAllocationKind.Expense, expense.Name, expense.Category,
                expense.Payer, FinancialForecastService.DueIn(expense, month) ? expense.Amount : 0, 0, 0);

        var transactions = data.Payments.ToLookup(x => x.ObligationId);
        foreach (var projection in projections)
        {
            var obligation = projection.Obligation;
            var payments = FinancialForecastService.PaymentsIn(month, current, new[] { projection },
                transactions[obligation.Id]);
            string name = string.IsNullOrWhiteSpace(obligation.Description)
                ? obligation.CreditorName : $"{obligation.CreditorName} · {obligation.Description}";
            yield return new(obligation.Id, PaymentAllocationKind.Obligation, name, "Zahlungsverpflichtung",
                obligation.Payer, 0, payments.Planned, payments.Paid);
        }
    }
}
