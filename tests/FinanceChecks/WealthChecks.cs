using Finanzplaner_Wpf;
using System.IO;

internal static class WealthChecks
{
    private static readonly DateTime Today = new(2025, 2, 1);
    private static readonly DateTime Month = PaymentCalculationService.Month(Today);

    public static void Run()
    {
        var cash = Account("Giro", AssetKind.Girokonto, 4000, true);
        var savings = Account("Tagesgeld", AssetKind.Tagesgeld, 6000, true);
        var depot = Account("Depot", AssetKind.Depot, 1000, false);
        var settled = Debt("Getilgt", 150, 150);
        var open = Debt("Offen", 1200, 100);
        var expense = new Expense(Guid.NewGuid(), "Notwendige Ausgaben", "Haushalt", 3000,
            PaymentInterval.Monatlich, Today, true, "");
        var linked = expense with { Id = Guid.NewGuid(), Amount = 100, LinkedObligationId = open.Id };
        var goal = new SavingsGoal(Guid.NewGuid(), "Urlaub", 1100, 1000, 100, Today.AddMonths(3));
        var reserveGoal = goal with { Id = Guid.NewGuid(), Name = "Zweites Ziel", Saved = 200 };
        var data = new FinanceData
        {
            Income = new() { ["Netto"] = 4000 },
            Expenses = new() { expense, linked },
            SavingsGoals = new() { goal, reserveGoal },
            Obligations = new() { settled, open },
            Payments = new() { new(Guid.NewGuid(), settled.Id, Today, 150, PaymentType.ReguläreRate, "", Today) },
            Wealth = new WealthPlan
            {
                Accounts = new[] { cash, savings, depot },
                Emergency = new(ReserveTarget.SechsMonate),
                NecessaryExpenseIds = new[] { expense.Id },
                Goals = new Dictionary<Guid, GoalDetails>
                {
                    [goal.Id] = Details(cash.Id),
                    [reserveGoal.Id] = Details(cash.Id)
                }
            }
        };
        var snapshot = WealthCalculationService.Position(data, Today);
        Equal(11000m, snapshot.Assets, "Konten ohne doppelte Zielreservierungen");
        Equal(9800m, snapshot.Net, "Nettovermögen zieht Restschuld ab");
        Equal(18000m, WealthCalculationService.EmergencyTarget(data), "Sechs Monatsausgaben");
        Equal(10000m, snapshot.Reserve, "Depot zählt nicht zum Notgroschen");
        var prior = data.Wealth;
        data.Wealth = WealthCalculationService.Transfer(data.Wealth, cash.Id, depot.Id, 500, Today);
        var transferred = WealthCalculationService.Position(data, Today);
        Equal(snapshot.Net, transferred.Net, "Interner Transfer verändert Nettovermögen nicht");
        Equal(snapshot.Reserve - 500, transferred.Reserve, "Transfer aus Liquidität verändert Reserve");
        Equal(4000m, prior.Accounts[0].BalanceOn(Today), "Transfer arbeitet ohne Mutation der alten Daten");
        Throws<ArgumentException>(() => WealthCalculationService.Transfer(data.Wealth, cash.Id, depot.Id, 5000, Today));
        var months = FinancialForecastService.Build(data, Today, 2,
            data.Obligations.Select(x => PaymentCalculationService.Project(data, x, Today)).ToArray());
        Equal(750m, months[0].Surplus, "Haushaltsüberschuss mit Raten und gebuchter Abschlussrate");
        Equal(900m, months[1].Surplus, "Verknüpfte Rate ohne doppelte Ausgabe");
        Equal(3, WealthCalculationService.Phase(data, snapshot, months[0].Surplus, 10, false), "Phase mit offenen Schulden");
        Equal(1, WealthCalculationService.Phase(data, snapshot, -1, 10, false), "Phase bei Unterdeckung");
        Equal(10m, WealthCalculationService.SavingsRate(400, 4000), "Netto-Sparquote");

        var projection = new ProjectionInput(0, 150, 0, 120, 0, 0, 2, false);
        var flat = CompoundGrowthService.Project(projection, 0).Last();
        Equal(18000m, flat.PaidIn, "150 € monatlich über zehn Jahre");
        Equal(18000m, flat.Value, "Vermögen ohne Rendite");
        Check(flat.RealValue < flat.Value, "Inflation reduziert Kaufkraft");
        var doubled = CompoundGrowthService.Project(projection with { Capital = 1000, Monthly = 0, Months = 24, Inflation = 0 }, 10).Last();
        Equal(1210m, decimal.Round(doubled.Value, 2), "Effektiver Zinseszins über zwei Jahre");
        Check(CompoundGrowthService.Project(projection, -5).Last().Value < 18000, "Negatives Renditeszenario");
        Equal(18500m, CompoundGrowthService.Project(projection with
        {
            AdditionalDeposits = new[] { new ProjectionDeposit(2, 500) }
        }, 0).Last().PaidIn, "Einmalzahlung im zweiten Monat");
        Equal(Today.AddMonths(1), CompoundGrowthService.ReachDate(1000, 1100, 100, 0, Today), "Zielerreichung");
        Equal(33.34m, CompoundGrowthService.RequiredRate(1000, 1100, 0, 3), "Erforderliche Sparrate aufgerundet");

        var rule = new AllocationRule(Guid.NewGuid(), "Notgroschen", AllocationTarget.Notgroschen, null,
            AllocationKind.Prozent, 100, 0, null, 1, null, true, true);
        data.Wealth = data.Wealth with
        {
            Rules = new[] { rule },
            Funding = new[] { new FundingEvent(Guid.NewGuid(), "Steuer", FundingKind.Steuerrückerstattung, Month, 300, false) }
        };
        var sources = WealthAllocationService.Sources(data, Month, 750).ToArray();
        var freed = sources.Single(x => x.Key.StartsWith("debt:"));
        var draft = WealthAllocationService.Propose(data, Month, freed, 750, 3, false, Today);
        Equal(150m, draft.Lines.Single().Amount, "Getilgte Rate erzeugt 150 € Vorschlag");
        Equal(0, WealthAllocationService.Propose(data, Month, freed, -1, 3, false, Today).Lines.Count, "Negativer Überschuss");
        Equal(0, WealthAllocationService.Propose(data, Month, freed, 750, 3, true, Today).Lines.Count, "Kritische Frist");
        var oneTime = sources.Single(x => !x.Recurring);
        Equal(300m, WealthAllocationService.Propose(data, Month, oneTime, 750, 3, false, Today).Lines.Single().Amount, "Einmalige Einnahme separat");
        Check(!WealthAllocationService.Sources(data, Month.AddMonths(1), 900).Any(x => x.Key == oneTime.Key), "Einmalbetrag erhöht keinen Folgemonat");

        data.Wealth = data.Wealth with { Approvals = new[] { new ApprovedAllocation(Guid.NewGuid(), Month, freed.Key,
            freed.Name, true, draft.Budget, draft.Lines, Today) } };
        Equal(0, WealthAllocationService.Propose(data, Month.AddMonths(1), freed, 900, 3, false, Today).Lines.Count,
            "Bestätigte frei gewordene Rate wird nicht erneut verteilt");
        Equal(750m, WealthAllocationService.Propose(data, Month.AddMonths(1),
            new("surplus", "Überschuss", true, 900), 900, 3, false, Today).Budget,
            "Laufende Bestätigungen mindern das verfügbare Budget");
        var cents = rule with { Kind = AllocationKind.Prozent, Amount = 33.33m };
        data.Wealth = data.Wealth with { Rules = new[] { cents, cents with { Id = Guid.NewGuid(), Target = AllocationTarget.Sonstiges },
            cents with { Id = Guid.NewGuid(), Target = AllocationTarget.Sonstiges } } };
        var small = WealthAllocationService.Propose(data, Month, new("small", "Einmalig", false, 10), 750, 3, false, Today);
        Equal(0.01m, small.Left, "Centdifferenz bleibt unverteilbar sichtbar");

        var goalRule = rule with { Target = AllocationTarget.Sparziel, TargetId = goal.Id, Amount = 50 };
        var fallback = rule with { Id = Guid.NewGuid(), Target = AllocationTarget.Sonstiges, Amount = 50, Priority = 2 };
        data.SavingsGoals[0] = goal with { Saved = 1100 };
        data.Wealth = data.Wealth with { Rules = new[] { goalRule, fallback },
            Debts = new[] { new DebtDetails(open.Id, 10, 0, null, 1, true) } };
        Equal(100m, WealthAllocationService.Propose(data, Month, new("reuse", "Ziel erreicht", false, 100),
            750, 3, false, Today).Lines.Single().Amount, "Frei gewordener Zielanteil wird weiterverteilt");

        var baseDebt = DebtSimulationService.Simulate(data, Today, DebtStrategy.Lawine, 0);
        var extra = DebtSimulationService.Simulate(data, Today, DebtStrategy.Lawine, 150);
        Check(extra.End < baseDebt.End && extra.Interest < baseDebt.Interest, "Sondertilgung senkt Laufzeit und Zinskosten");
        Equal(100m, extra.ReleasedMonthly, "Frei werdende Monatsrate");
        var firstClose = new MonthClose(Guid.NewGuid(), Month, Today, "Abschluss", WealthHistoryService.Checklist,
            4000, 3250, 4100, 3300, 300, 11000, 1200, 9500, 350);
        var correction = firstClose with { Id = Guid.NewGuid(), Recorded = Today.AddHours(1), Notes = "Abgleich", Savings = 310 };
        data.Wealth = data.Wealth with { Closures = new[] { firstClose, correction }, Strategy = projection };
        Equal(correction.Id, WealthHistoryService.Latest(data.Wealth.Closures).Single().Id, "Korrektur ersetzt nur die Berichtsansicht");
        Equal(50m, WealthHistoryService.Variance(correction), "Soll/Ist-Abweichung");
        var reserveMilestone = new WealthMilestone(Guid.NewGuid(), "Reserve", MilestoneKind.Rücklagen, 10500, null);
        var milestone = WealthMilestoneService.Evaluate(reserveMilestone, transferred, false, Today, extra.End,
            500, Array.Empty<GrowthPoint>(), 1350);
        Equal(1000m, milestone.Missing, "Fehlender Betrag zum Rücklagenmeilenstein");
        Equal(Today.AddMonths(2), milestone.Estimate, "Meilensteintermin aus Sparrate");
        Check(WealthMilestoneService.Evaluate(reserveMilestone with { Target = 1000 }, transferred, false, Today,
            extra.End, 500, Array.Empty<GrowthPoint>(), 1350).Reached, "Erreichter Meilenstein");

        string directory = Path.Combine(Path.GetTempPath(), $"finance-wealth-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(directory);
            var store = new DataStorageService(Path.Combine(directory, "data.json"));
            const string v1 = """{"Version":1,"Income":{"Bestand":3200},"ForecastMonths":36}""";
            File.WriteAllText(store.Path, v1);
            var migrated = store.Load();
            Equal(2, migrated.Version, "V1 wird beim Lesen migriert");
            Equal(3200m, migrated.Income["Bestand"], "Einnahmen aus V1 bleiben erhalten");
            Equal(36, migrated.ForecastMonths, "Alte Prognoseeinstellung bleibt erhalten");
            store.Save(data);
            Equal(v1, File.ReadAllText(store.MigrationBackupPath), "Originaldatei vor Migration bleibt erhalten");
            var loaded = store.Load();
            Equal(transferred.Net, WealthCalculationService.Position(loaded, Today).Net, "Konten und Schulden nach Neustart");
            Equal(1, loaded.Wealth.Transfers.Count, "Transferjournal bleibt erhalten");
            Equal(2, loaded.Wealth.Closures.Count, "Korrekturverlauf bleibt erhalten");
            Equal(1, loaded.Wealth.Approvals.Count, "Verteilungsvorschlag nach Neustart");
            Equal(projection.Months, loaded.Wealth.Strategy!.Months, "Prognosestrategie nach Neustart");
            store.Save(loaded);
            Equal(v1, File.ReadAllText(store.MigrationBackupPath), "Migrationssicherung übersteht weitere Änderungen");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static AssetAccount Account(string name, AssetKind kind, decimal value, bool reserve) =>
        new(Guid.NewGuid(), name, kind, "Familie", "", value, 0, 10,
            reserve ? Availability.Kurzfristig : Availability.Gebunden, reserve, true, "",
            new[] { new BalanceEntry(Today, value) });

    private static GoalDetails Details(Guid account) => new(GoalCategory.Urlaub, "Familie", account,
        Today, 1, 0, PlanStatus.Aktiv, "", null, 18, Array.Empty<GoalDeposit>());

    private static PaymentObligation Debt(string name, decimal total, decimal rate) =>
        new(Guid.NewGuid(), name, "", "", total, 0, rate, Today, 1, null, ObligationStatus.Aktiv,
            "", new("", "", "", "", "", "", ""), Today, Today);

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{label}. Erwartet {expected}, erhalten {actual}.");
    }

    private static void Check(bool success, string label) => Equal(true, success, label);

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Erwartete Ausnahme: {typeof(T).Name}.");
    }
}
