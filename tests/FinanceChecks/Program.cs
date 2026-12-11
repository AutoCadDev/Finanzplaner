using Finanzplaner_Wpf;

var today = new DateTime(2025, 2, 1);
var state = new FinanceData();
state.Income.Add("Test-Einnahmen", 3000);
var annual = new Expense(Guid.NewGuid(), "Test-Jahresausgabe", "Test", 120,
    PaymentInterval.Jährlich, new DateTime(2025, 3, 10), true, "");
var monthly = annual with { Id = Guid.NewGuid(), Interval = PaymentInterval.Monatlich,
    Amount = 80, NextDueDate = today };
var once = monthly with { Id = Guid.NewGuid(), Interval = PaymentInterval.Einmalig, Amount = 25 };
state.Expenses.AddRange(new[] { annual, monthly, once });

Equal(10m, FinancialForecastService.MonthlyAverage(annual), "Jahresbetrag umgerechnet");
Equal(80m, FinancialForecastService.MonthlyAverage(monthly), "Monatsbetrag");
Equal(0m, FinancialForecastService.MonthlyAverage(once), "Einmalig ohne Fixkosten");
Equal(false, FinancialForecastService.DueIn(once, today.AddMonths(1)), "Einmalig im Folgemonat");
Equal(false, FinancialForecastService.DueIn(annual, today), "Jährlich vor Fälligkeit");
Equal(true, FinancialForecastService.DueIn(annual, today.AddMonths(13)), "Jährliche Wiederholung");
Equal(true, FinancialForecastService.DueIn(annual with { Interval = PaymentInterval.Vierteljährlich },
    today.AddMonths(4)), "Vierteljährliche Wiederholung");
Equal(true, FinancialForecastService.DueIn(annual with { Interval = PaymentInterval.Halbjährlich },
    today.AddMonths(7)), "Halbjährliche Wiederholung");
Equal(0m, FinancialForecastService.MonthlyAverage(monthly with { IsActive = false }), "Deaktivierte Ausgabe");

var obligation = Debt(2450, 200, today, 31);
state.Obligations.Add(obligation);
var plan = PaymentCalculationService.Project(state, obligation, today);
Equal(13m, PaymentCalculationService.RemainingInstallments(state, obligation), "Aufgerundete Anzahl Raten");
Equal(13, plan.Rates.Count, "Anzahl geplanter Raten");
Equal(50m, plan.Rates.Last().Amount, "Abweichende Schlussrate");
Equal(new DateTime(2025, 2, 28), plan.Rates[0].Date, "Zahlungstag 31 im Februar");
Equal(new DateTime(2025, 3, 31), plan.Rates[1].Date, "Zahlungstag im Folgemonat");
Equal("Überfällig", PaymentCalculationService.Project(state, obligation, today.AddMonths(1)).Rates[0].Status,
    "Vergangene unbezahlte Rate bleibt offen");

obligation = obligation with { InitialPaidAmount = 400, PaymentStartDate = today.AddMonths(-2) };
state.Obligations[0] = obligation;
Equal(2050m, PaymentCalculationService.Remaining(state, obligation), "Vor Erfassung gezahlt");
Equal(new DateTime(2025, 2, 28), PaymentCalculationService.Project(state, obligation, today).Rates[0].Date,
    "Vor Erfassung gezahlte Raten decken ältere Fälligkeiten");

var regular = Book(obligation, today, 200, PaymentType.ReguläreRate);
var special = Book(obligation, today, 750, PaymentType.Sondertilgung);
state.Payments.AddRange(new[] { regular, special });
Equal(1100m, PaymentCalculationService.Remaining(state, obligation), "Reguläre Zahlung und Sondertilgung");
Equal(new DateTime(2025, 3, 31), PaymentCalculationService.Project(state, obligation, today).Rates[0].Date,
    "Sondertilgung gilt nicht als Monatsrate");
state.Payments[1] = special with { Amount = 700 };
Equal(1150m, PaymentCalculationService.Remaining(state, obligation), "Buchung korrigiert");
state.Payments.RemoveAt(1);
Equal(1850m, PaymentCalculationService.Remaining(state, obligation), "Buchung gelöscht");
state.Payments.Add(special with { Amount = 1850 });
Equal(100m, PaymentCalculationService.Progress(state, obligation), "Vollständig getilgt");
Equal(0, PaymentCalculationService.Project(state, obligation, today).Rates.Count, "Getilgter Plan");
state.Payments.RemoveAt(1);

foreach (var status in new[] { ObligationStatus.Pausiert, ObligationStatus.Archiviert })
{
    var stopped = obligation with { Status = status };
    Equal(0, PaymentCalculationService.Project(state, stopped, today).Rates.Count, $"Keine geplanten Raten · {status}");
    Equal(1850m, PaymentCalculationService.Remaining(state, stopped), $"Restschuld bleibt · {status}");
}

state.Expenses[0] = annual with { Payer = Payer.JointAccount };
state.Expenses[1] = monthly with { Payer = Payer.Ben };
state.Obligations[0] = obligation with { Payer = Payer.Janett };
var second = Debt(300, 100, today, 15) with { Payer = Payer.JointAccount };
state.Obligations.Add(second);
state.PlannedRepayments.Add(new PlannedRepayment(Guid.NewGuid(), second.Id, today.AddMonths(1), 200));
var linked = monthly with { Id = Guid.NewGuid(), LinkedObligationId = second.Id, Amount = 100, Payer = Payer.Ben };
state.Expenses.Add(linked);
var projections = state.Obligations.Select(x => PaymentCalculationService.Project(state, x, today)).ToArray();
var forecast = FinancialForecastService.Build(state, today, 6, projections);
Equal(6, forecast.Count, "Prognosezeitraum");
Equal(80m, forecast[0].RecurringExpenses, "Verknüpfte Rate ohne doppelte Abbuchung");
Equal(25m, forecast[0].OneOffExpenses, "Fällige Einmalausgabe");
Equal(100m, forecast[0].PlannedRates, "Nur offene Februar-Raten");
Equal(200m, forecast[0].PaidRates, "Gebuchte Rate separat");
Equal(2595m, forecast[0].Surplus, "Monatsüberschuss");
Equal(2050m, forecast[0].RemainingDebt, "Restschuld ohne doppelte Tilgung");
Equal(200m, forecast[1].RecurringExpenses, "Jahresausgabe im richtigen Monat");
Equal(200m, forecast[1].PlannedRepayments, "Sondertilgung im richtigen Monat");
Equal(100m, forecast[1].ReleasedInstallments, "Frei werdende Rate");
Equal(1650m, forecast[1].RemainingDebt, "Parallel laufende und auslaufende Verpflichtungen");

var allocations = PaymentAllocationService.ForMonth(state, today, today, projections).ToArray();
Equal(80m, allocations.Where(x => x.Payer == Payer.Ben).Sum(x => x.Total), "Ausgaben von Ben");
Equal(200m, allocations.Single(x => x.Payer == Payer.Janett).Booked, "Gebuchte Rate von Janett");
Equal(100m, allocations.Where(x => x.Payer == Payer.JointAccount).Sum(x => x.Planned), "Offene Rate vom gemeinsamen Konto");
Equal(25m, allocations.Single(x => x.Payer == Payer.Unassigned).Total, "Nicht zugeordnete Ausgabe");
Equal(false, allocations.Any(x => x.Id == linked.Id), "Verknüpfte Ausgabe nur als Verpflichtung gezählt");
Equal(0m, allocations.Single(x => x.Id == annual.Id).Total, "Jahresausgabe außerhalb des Fälligkeitsmonats");
foreach (var entry in forecast)
{
    var monthAllocations = PaymentAllocationService.ForMonth(state, today, entry.Month, projections);
    Equal(entry.Outflow, monthAllocations.Sum(x => x.Total), "Zuordnung entspricht der Monatsprognose");
}

string folder = Path.Combine(Path.GetTempPath(), "Finanzplaner-Tests-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(folder);
    var store = new DataStorageService(Path.Combine(folder, "finanzen.json"));
    Equal(18, store.Load().Expenses.Count, "Alte Bezeichnungen bei Erststart");
    File.WriteAllText(store.Path, """{"Version":1,"Income":{"Test-Einnahmen":3000}}""");
    var legacy = store.Load();
    Equal(3000m, legacy.Income["Test-Einnahmen"], "Datenstand vor der Sparübersicht");
    Equal(0, legacy.SavingsGoals.Count, "Leere Sparziele für vorhandene Dateien");
    Equal(0, legacy.PortfolioSnapshots.Count, "Leere Depotstände für vorhandene Dateien");

    var goal = new SavingsGoal(Guid.NewGuid(), "Test-Ziel", 1000, 250, 50, null);
    var snapshot = new PortfolioSnapshot(today, 1250, 75);
    Equal(25m, goal.Progress, "Sparfortschritt");
    Equal(750m, goal.Remaining, "Offener Sparbetrag");
    Equal(100m, (goal with { Saved = 1200 }).Progress, "Erreichtes Sparziel");
    Equal(1325m, snapshot.Total, "Depotgesamtwert");
    state.SavingsGoals.Add(goal);
    state.PortfolioSnapshots.Add(snapshot);
    state.Categories.Add("Test");
    store.Save(state);
    var reopened = store.Load();
    Equal(goal, reopened.SavingsGoals.Single(), "Sparziel nach Neustart");
    Equal(snapshot, reopened.PortfolioSnapshots.Single(), "Depotstand nach Neustart");
    Equal(Payer.Ben, reopened.Expenses.Single(x => x.Id == monthly.Id).Payer, "Ausgabenzuordnung nach Neustart");
    Equal(Payer.Janett, reopened.Obligations.Single(x => x.Id == obligation.Id).Payer, "Ratenzuordnung nach Neustart");
    Equal(Payer.Unassigned, reopened.Expenses.Single(x => x.Id == once.Id).Payer, "Ohne Zuordnung nach Neustart");
    Equal(4, reopened.Expenses.Count, "Ausgaben nach Neustart");
    Equal("Test", reopened.Categories.Last(), "Eigene Kategorie nach Neustart");
    Equal(2, reopened.Obligations.Count, "Verpflichtungen nach Neustart");
    Equal(regular, reopened.Payments.Single(), "Zahlungsbuchung nach Neustart");
    Equal(1, reopened.PlannedRepayments.Count, "Planung nach Neustart");
    Equal(3000m, reopened.Income["Test-Einnahmen"], "Einnahmen nach Neustart");
    reopened.Expenses.RemoveAll(x => x.Id == annual.Id);
    reopened.Expenses[0] = monthly with { Amount = 95 };
    reopened.ForecastMonths = 36;
    store.Save(reopened);
    Equal(95m, store.Load().Expenses[0].Amount, "Geänderte Ausgabe");
    Equal(3, store.Load().Expenses.Count, "Gelöschte Ausgabe");
    Equal(36, store.Load().ForecastMonths, "Prognoseeinstellung nach Neustart");
    Equal(4, store.Read(store.BackupPath).Expenses.Count, "Atomare Vorgängersicherung");
    File.WriteAllText(store.Path, "{");
    Throws<System.Text.Json.JsonException>(() => store.Load(), "Defekte Hauptdatei erkannt");
    store.Save(store.Read(store.BackupPath), preserveBackup: true);
    Equal(4, store.Load().Expenses.Count, "Wiederherstellung");
    Equal(4, store.Read(store.BackupPath).Expenses.Count, "Gültige Sicherung bleibt erhalten");
    reopened.Payments.Add(regular);
    store.Save(reopened);
    Throws<InvalidDataException>(() => store.Load(), "Doppelte Buchungs-ID abgewiesen");
    reopened.Payments.RemoveAt(1);
    reopened.Expenses[0] = monthly with { Amount = -1 };
    store.Save(reopened);
    Throws<InvalidDataException>(() => store.Load(), "Ungültiger Betrag abgewiesen");
}
finally
{
    Directory.Delete(folder, recursive: true);
}

WealthChecks.Run();
Console.WriteLine("Alle Fach- und Speicherdatentests erfolgreich.");

static PaymentObligation Debt(decimal principal, decimal rate, DateTime start, int day) =>
    new(Guid.NewGuid(), "Test-Gläubiger", "", "", principal, 0, rate, start, day, null,
        ObligationStatus.Aktiv, "", new("", "", "", "", "", "", ""), start, start);

static PaymentTransaction Book(PaymentObligation item, DateTime date, decimal amount, PaymentType type) =>
    new(Guid.NewGuid(), item.Id, date, amount, type, "", date);

static void Equal<T>(T expected, T actual, string scenario)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{scenario}: Erwartet {expected}, erhalten {actual}.");
}

static void Throws<T>(Action action, string scenario) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"{scenario}: Erwarteter Fehler {typeof(T).Name} blieb aus.");
}
