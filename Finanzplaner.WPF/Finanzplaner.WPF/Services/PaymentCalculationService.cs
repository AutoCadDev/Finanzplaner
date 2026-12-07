namespace Finanzplaner_Wpf;

public sealed record ScheduledRate(DateTime Date, decimal Amount, decimal Remaining, string Status);
public sealed record ProjectedRepayment(DateTime Date, decimal Amount, decimal Remaining);
public sealed record DebtProjection(PaymentObligation Obligation, List<ScheduledRate> Rates,
    List<ProjectedRepayment> Specials, DateTime? EndDate);

public static class PaymentCalculationService
{
    public static decimal TotalPaid(FinanceData data, PaymentObligation item) =>
        item.InitialPaidAmount + data.Payments.Where(x => x.ObligationId == item.Id).Sum(x => x.Amount);

    public static decimal Remaining(FinanceData data, PaymentObligation item) =>
        Math.Max(0, item.OriginalAmount - TotalPaid(data, item));

    public static decimal Progress(FinanceData data, PaymentObligation item) =>
        TotalPaid(data, item) / item.OriginalAmount * 100;

    public static decimal RemainingInstallments(FinanceData data, PaymentObligation item) =>
        decimal.Ceiling(Remaining(data, item) / item.MonthlyInstallment);

    public static DateTime Month(DateTime date) => new(date.Year, date.Month, 1);

    private static DateTime Due(DateTime month, int day) =>
        month.AddDays(Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)) - 1);

    private static DateTime FirstDue(DateTime start, int day)
    {
        DateTime date = Due(Month(start), day);
        return date < start.Date ? Due(Month(date).AddMonths(1), day) : date;
    }

    // Reguläre Zahlungen decken die ältesten Raten zuerst. Sondertilgungen senken
    // die Restschuld, ohne eine reguläre Fälligkeit als bezahlt zu markieren.
    private static (DateTime Date, decimal Amount) FirstOpen(FinanceData data, PaymentObligation item)
    {
        DateTime start = item.ResumeFrom is DateTime resume && resume > item.PaymentStartDate
            ? resume : item.PaymentStartDate;
        decimal regular = data.Payments.Where(x => x.ObligationId == item.Id &&
            x.Type == PaymentType.ReguläreRate && (item.ResumeFrom == null || x.PaymentDate >= item.ResumeFrom))
            .Sum(x => x.Amount);
        if (item.ResumeFrom == null)
            regular += item.InitialPaidAmount;

        DateTime first = FirstDue(start, item.PaymentDay);
        int monthsAvailable = (9999 - first.Year) * 12 + 12 - first.Month;
        int covered = (int)Math.Min(monthsAvailable, decimal.Floor(regular / item.MonthlyInstallment));
        return (Due(Month(first).AddMonths(covered), item.PaymentDay),
            item.MonthlyInstallment - regular % item.MonthlyInstallment);
    }

    public static DebtProjection Project(FinanceData data, PaymentObligation item, DateTime today)
    {
        var rates = new List<ScheduledRate>();
        var specials = new List<ProjectedRepayment>();
        decimal remaining = Remaining(data, item);
        if (remaining == 0 || item.Status is ObligationStatus.Pausiert or ObligationStatus.Erledigt or ObligationStatus.Archiviert)
            return new(item, rates, specials, null);

        var pending = new Queue<PlannedRepayment>(data.PlannedRepayments
            .Where(x => x.ObligationId == item.Id).OrderBy(x => x.Date));
        var (date, scheduledAmount) = FirstOpen(data, item);
        DateTime? end = null;

        while (remaining > 0)
        {
            // Im selben Monat werden offene Rückstände vor Sondertilgungen eingeplant.
            DateTime cashDate = date < today ? today : date;
            if (pending.TryPeek(out var special) && (special.Date > today ? special.Date : today) < cashDate)
            {
                pending.Dequeue();
                decimal amount = Math.Min(remaining, special.Amount);
                remaining -= amount;
                end = special.Date < today ? today : special.Date;
                specials.Add(new(end.Value, amount, remaining));
                continue;
            }

            decimal rate = Math.Min(remaining, scheduledAmount);
            remaining -= rate;
            string status = date < today ? "Überfällig" : date == today ? "Offen" : "Geplant";
            rates.Add(new(date, rate, remaining, status));
            end = cashDate;
            if (date.Year == 9999 && date.Month == 12)
                break;

            date = Due(Month(date).AddMonths(1), item.PaymentDay);
            scheduledAmount = item.MonthlyInstallment;
        }

        return new(item, rates, specials, remaining == 0 ? end : null);
    }
}
