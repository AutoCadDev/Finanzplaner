namespace Finanzplaner_Wpf;

public sealed record WealthPosition(decimal Cash, decimal Invested, decimal Other, decimal Debt, decimal Reserve)
{
    public decimal Assets => Cash + Invested + Other;
    public decimal Net => Assets - Debt;
}

public static class WealthCalculationService
{
    public static bool Liquid(AssetAccount account) => account.Availability == Availability.Kurzfristig &&
        account.Kind is AssetKind.Girokonto or AssetKind.Tagesgeld or AssetKind.Sparkonto or AssetKind.Bargeld;

    public static WealthPosition Position(FinanceData data, DateTime date)
    {
        var accounts = data.Wealth.Accounts.Where(x => x.Active).ToArray();
        decimal cash = accounts.Where(Liquid).Sum(x => x.BalanceOn(date));
        decimal investments = accounts.Where(x => x.Kind is AssetKind.Depot or AssetKind.Altersvorsorge)
            .Sum(x => x.BalanceOn(date));
        decimal other = accounts.Where(x => !Liquid(x) && x.Kind is not (AssetKind.Depot or AssetKind.Altersvorsorge))
            .Sum(x => x.BalanceOn(date));
        return new(cash, investments, other, data.Obligations.Sum(x => PaymentCalculationService.Remaining(data, x)),
            accounts.Where(x => Liquid(x) && x.EmergencyReserve).Sum(x => x.BalanceOn(date)));
    }

    public static decimal NecessaryExpenses(FinanceData data) => data.Wealth.Emergency.NecessaryExpenses ??
        data.Expenses.Where(x => data.Wealth.NecessaryExpenseIds.Contains(x.Id))
            .Sum(FinancialForecastService.MonthlyAverage);

    public static decimal EmergencyTarget(FinanceData data) => data.Wealth.Emergency.Target switch
    {
        ReserveTarget.Grundabsicherung => data.Wealth.Stability.StarterReserve,
        ReserveTarget.EinMonat => NecessaryExpenses(data),
        ReserveTarget.DreiMonate => NecessaryExpenses(data) * 3,
        ReserveTarget.SechsMonate => NecessaryExpenses(data) * 6,
        _ => data.Wealth.Emergency.CustomTarget
    };

    public static AssetAccount WithBalance(AssetAccount account, DateTime date, decimal balance) =>
        account with { History = account.History.Where(x => x.Date.Date != date.Date)
            .Append(new BalanceEntry(date.Date, balance)).OrderBy(x => x.Date).ToArray() };

    public static WealthPlan Transfer(WealthPlan plan, Guid from, Guid to, decimal amount, DateTime date)
    {
        var source = plan.Accounts.Single(x => x.Id == from);
        var target = plan.Accounts.Single(x => x.Id == to);
        if (from == to || amount <= 0 || !source.Active || !target.Active ||
            source.BalanceOn(date) < amount || source.UpdatedOn > date || target.UpdatedOn > date)
            throw new ArgumentException("Wähle zwei verschiedene aktive Konten mit ausreichendem Bestand und ohne neueren Kontostand.");
        return plan with
        {
            Accounts = plan.Accounts.Select(x => x.Id == from
                ? WithBalance(x, date, x.BalanceOn(date) - amount)
                : x.Id == to ? WithBalance(x, date, x.BalanceOn(date) + amount) : x).ToArray(),
            Transfers = plan.Transfers.Append(new AccountTransfer(Guid.NewGuid(), from, to, amount, date)).ToArray()
        };
    }

    public static decimal SavingsRate(decimal saving, decimal income) => income > 0 ? saving / income * 100 : 0;

    public static bool HasCriticalDebt(FinanceData data, DateTime today, IEnumerable<DebtProjection> projections)
    {
        var open = data.Obligations.Where(x => PaymentCalculationService.Remaining(data, x) > 0)
            .Select(x => x.Id).ToHashSet();
        return projections.Any(x => x.Rates.Any(r => r.Date < today.Date)) ||
            data.Wealth.Debts.Any(x => open.Contains(x.ObligationId) && x.CourtDeadline <= today.Date.AddDays(data.Wealth.Stability.CourtWarningDays));
    }

    public static int Phase(FinanceData data, WealthPosition position, decimal surplus, decimal savingsRate,
        bool critical)
    {
        var settings = data.Wealth.Stability;
        if (critical || surplus < settings.MinimumSurplus) return 1;
        if (position.Reserve < settings.StarterReserve) return 2;
        if (position.Reserve < Math.Max(settings.StarterReserve, NecessaryExpenses(data) * settings.SecurityMonths) ||
            position.Debt > settings.MaximumDebt) return 3;
        return savingsRate >= settings.OptimizationSavingsRate ? 5 : 4;
    }

    public static string PhaseName(int phase) => phase switch
    {
        1 => "Finanzielle Ordnung", 2 => "Grundabsicherung", 3 => "Finanzielle Sicherheit",
        4 => "Vermögensaufbau", _ => "Vermögensoptimierung"
    };
}
