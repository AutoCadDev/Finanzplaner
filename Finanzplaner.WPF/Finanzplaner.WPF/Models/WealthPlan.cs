namespace Finanzplaner_Wpf;

public enum AssetKind { Girokonto, Tagesgeld, Sparkonto, Festgeld, Depot, Bargeld, Altersvorsorge, Sonstiges }
public enum Availability { Kurzfristig, Gebunden }
public enum ReserveTarget { Grundabsicherung, EinMonat, DreiMonate, SechsMonate, Individuell }
public enum GoalCategory { Individuell, Notgroschen, Altersvorsorge, Kinder, Urlaub, Fahrzeug, Wohneigentum,
    Renovierung, Ersatzbeschaffungen, Versicherungen, Unvorhergesehenes }
public enum PlanStatus { Aktiv, Pausiert, Abgeschlossen }
public enum InvestmentKind { ETF, Aktie, Fonds, Tagesgeld, Festgeld, Sonstiges }
public enum DebtStrategy { Schneeball, Lawine, Individuell }
public enum FundingKind { Haushaltsüberschuss, EntfalleneRate, Gehaltserhöhung, Zusatzeinnahme,
    EntfalleneFixkosten, Sonderzahlung, Steuerrückerstattung, ManuellerÜberschuss }
public enum AllocationKind { Festbetrag, Prozent }
public enum AllocationTarget { Notgroschen, Schuldentilgung, Sparziel, Sparplan, Sonstiges }
public enum MilestoneKind { KeineÜberfälligenForderungen, Rücklagen, Schuldenfreiheit, Nettovermögen }

public sealed record AccountTransfer(Guid Id, Guid From, Guid To, decimal Amount, DateTime Recorded);
public sealed record BalanceEntry(DateTime Date, decimal Value);
public sealed record AssetAccount(Guid Id, string Name, AssetKind Kind, string Owner, string Institution,
    decimal OpeningValue, decimal AnnualRate, decimal MonthlyDeposit, Availability Availability,
    bool EmergencyReserve, bool Active, string Notes, IReadOnlyList<BalanceEntry> History)
{
    public decimal BalanceOn(DateTime date) => History.Where(x => x.Date.Date <= date.Date)
        .OrderBy(x => x.Date).LastOrDefault()?.Value ?? 0;
    public DateTime? UpdatedOn => History.OrderBy(x => x.Date).LastOrDefault()?.Date;
}

public sealed record GoalDetails(GoalCategory Category, string Beneficiary, Guid? AccountId,
    DateTime Start, int Priority, decimal AnnualRate, PlanStatus Status, string Notes,
    DateTime? BirthDate, int TargetAge, IReadOnlyList<GoalDeposit> Deposits);
public sealed record GoalDeposit(Guid Id, DateTime Date, decimal Amount, string Description);
public sealed record DebtDetails(Guid ObligationId, decimal? AnnualRate, decimal Fees,
    DateTime? CourtDeadline, int Priority, bool AllowExtra);
public sealed record InvestmentPlan(Guid Id, string Name, string Identifier, InvestmentKind Kind,
    string Provider, Guid? AccountId, decimal CurrentValue, decimal PaidCapital, decimal MonthlyRate,
    decimal AnnualReturn, decimal AnnualCost, DateTime Start, int Day, int Years, PlanStatus Status);
public sealed record StabilitySettings(int? OverridePhase = null, decimal StarterReserve = 1000,
    decimal SecurityMonths = 3, decimal MaximumDebt = 0, decimal OptimizationSavingsRate = 20,
    decimal MinimumSurplus = 0, int CourtWarningDays = 30);
public sealed record EmergencySettings(ReserveTarget Target = ReserveTarget.Grundabsicherung,
    decimal CustomTarget = 1000, decimal? NecessaryExpenses = null);
public sealed record AllocationRule(Guid Id, string Name, AllocationTarget Target, Guid? TargetId,
    AllocationKind Kind, decimal Amount, decimal Minimum, decimal? Maximum, int Priority,
    int? Phase, bool Enabled, bool OneTimeAllowed);
public sealed record FundingEvent(Guid Id, string Name, FundingKind Kind, DateTime Month, decimal Amount,
    bool Recurring);
public sealed record AllocationLine(Guid RuleId, string Name, AllocationTarget Target, Guid? TargetId, decimal Amount);
public sealed record ApprovedAllocation(Guid Id, DateTime Month, string SourceKey, string SourceName,
    bool Recurring, decimal Budget, IReadOnlyList<AllocationLine> Lines, DateTime ConfirmedAt);
public sealed record ProjectionDeposit(int Month, decimal Amount);
public sealed record ProjectionInput(decimal Capital, decimal Monthly, decimal Increase, int Months,
    decimal OneTime, decimal Cost, decimal Inflation, bool ReinvestReleased,
    IReadOnlyList<ProjectionDeposit>? AdditionalDeposits = null);
public sealed record ProjectionSettings(decimal Conservative = 3, decimal Medium = 6, decimal Optimistic = 8);
public sealed record MonthClose(Guid Id, DateTime Month, DateTime Recorded, string Notes, IReadOnlyList<string> Checklist,
    decimal PlanIncome, decimal PlanCosts, decimal ActualIncome, decimal ActualCosts, decimal Savings,
    decimal Assets, decimal Debt, decimal Reserve, decimal NextSavings);
public sealed record WealthMilestone(Guid Id, string Name, MilestoneKind Kind, decimal Target, DateTime? AchievedOn);

public sealed record WealthPlan
{
    public IReadOnlyList<AssetAccount> Accounts { get; init; } = Array.Empty<AssetAccount>();
    public IReadOnlyList<AccountTransfer> Transfers { get; init; } = Array.Empty<AccountTransfer>();
    public IReadOnlyDictionary<Guid, GoalDetails> Goals { get; init; } = new Dictionary<Guid, GoalDetails>();
    public IReadOnlyList<InvestmentPlan> Investments { get; init; } = Array.Empty<InvestmentPlan>();
    public IReadOnlyList<DebtDetails> Debts { get; init; } = Array.Empty<DebtDetails>();
    public IReadOnlyList<AllocationRule> Rules { get; init; } = Array.Empty<AllocationRule>();
    public IReadOnlyList<FundingEvent> Funding { get; init; } = Array.Empty<FundingEvent>();
    public IReadOnlyList<ApprovedAllocation> Approvals { get; init; } = Array.Empty<ApprovedAllocation>();
    public IReadOnlyList<MonthClose> Closures { get; init; } = Array.Empty<MonthClose>();
    public IReadOnlyList<WealthMilestone> Milestones { get; init; } = DefaultMilestones();
    public IReadOnlyList<Guid> NecessaryExpenseIds { get; init; } = Array.Empty<Guid>();
    public StabilitySettings Stability { get; init; } = new();
    public EmergencySettings Emergency { get; init; } = new();
    public ProjectionSettings Scenarios { get; init; } = new();
    public ProjectionInput? Strategy { get; init; }

    private static WealthMilestone[] DefaultMilestones()
    {
        var items = new List<WealthMilestone>
        {
            new(new Guid(1, 0, 0, new byte[8]), "Keine überfälligen Forderungen", MilestoneKind.KeineÜberfälligenForderungen, 0, null),
            new(new Guid(2, 0, 0, new byte[8]), "Schuldenfreiheit", MilestoneKind.Schuldenfreiheit, 0, null)
        };
        foreach (int amount in new[] { 1000, 3000, 9000, 18000 })
            items.Add(new(new Guid(amount, 0, 0, new byte[8]), $"Rücklagen {amount:N0} €", MilestoneKind.Rücklagen, amount, null));
        foreach (int amount in new[] { 25000, 50000, 100000, 250000 })
            items.Add(new(new Guid(amount, 0, 0, new byte[8]), $"Nettovermögen {amount:N0} €", MilestoneKind.Nettovermögen, amount, null));
        return items.ToArray();
    }
}

// Künftige Importe liefern Stände über denselben typisierten Vertrag wie manuelle Erfassungen.
public interface IAssetBalanceSource
{
    Task<IReadOnlyList<BalanceEntry>> ReadAsync(Guid accountId, CancellationToken cancellationToken);
}
