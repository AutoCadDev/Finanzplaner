using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private void Reserve_Click(object sender, RoutedEventArgs e) => Open(ShowReserve);

    private void ShowReserve()
    {
        var panel = OpenPage("Notgroschen und Rücklagen", "Nur aktive, kurzfristig verfügbare und ausdrücklich zugeordnete Guthaben zählen.");
        var today = DateTime.Today;
        decimal cash = WealthCalculationService.Position(data, today).Reserve;
        decimal target = WealthCalculationService.EmergencyTarget(data);
        decimal essentials = WealthCalculationService.NecessaryExpenses(data);
        var accounts = data.Wealth.Accounts.Where(x => x.Active && x.EmergencyReserve && WealthCalculationService.Liquid(x)).ToArray();
        decimal monthly = accounts.Sum(x => x.MonthlyDeposit);
        DateTime? expected = target > 0 ? CompoundGrowthService.ReachDate(cash, target, monthly, 0, today) : null;
        Cards(panel, ("Rücklagenbestand", Money(cash), Green), ("Zielbetrag", Money(target), Navy),
            ("Fehlender Betrag", Money(Math.Max(0, target - cash)), Orange), ("Monatliche Einzahlung", Money(monthly), Navy),
            ("Abgesicherte Monate", essentials > 0 ? (cash / essentials).ToString("N1") : "–", Navy),
            ("Erreichung · Schätzung", Date(expected), Green));
        var progress = new ProgressBar { Height = 14, Foreground = Green,
            Value = target > 0 ? (double)Math.Min(100, cash / target * 100) : 0,
            ToolTip = "Zugeordnetes Guthaben geteilt durch Zielbetrag" };
        panel.Children.Add(progress);
        var buttons = Actions(panel);
        AddButton(buttons, "Zielstufe einstellen", EditReserve);
        AddButton(buttons, "Notwendige Ausgaben auswählen", SelectNecessaryExpenses);
        AddButton(buttons, "Konten zuordnen", ShowWealthAccounts);
        if (target > 0 && (cash > 0 || monthly > 0))
        {
            var labels = Enumerable.Range(0, 13).Select(i => today.AddMonths(i).ToString("MM/yy")).ToArray();
            AddVisibleChart(panel, "Notgroschen · Bestand und Ziel über 12 Monate", labels,
                Line("Bestand mit geplanten Einzahlungen", Enumerable.Range(0, 13).Select(i => cash + monthly * i), ChartTeal),
                Line("Zielbetrag", Enumerable.Repeat(target, 13), ChartAmber));
        }
        Table(panel, accounts.Select(x => new { x.Name, x.Owner, Value = Money(x.BalanceOn(today)),
            Rate = Money(x.MonthlyDeposit) }).ToArray(),
            ("Konto", "Name"), ("Eigentümer", "Owner"), ("Bestand", "Value"), ("Einzahlung / Monat", "Rate"));
        Caption(panel, $"Notwendige Monatsausgaben · {Money(essentials)}. Die Zielprognose verwendet die eingetragenen Einzahlungen ohne Zins.");
    }

    private void EditReserve()
    {
        var settings = data.Wealth.Emergency;
        var options = new[]
        {
            new Choice<ReserveTarget>(ReserveTarget.Grundabsicherung, $"Grundabsicherung · {Money(data.Wealth.Stability.StarterReserve)}"),
            new Choice<ReserveTarget>(ReserveTarget.EinMonat, "1 Monatsausgabe"),
            new Choice<ReserveTarget>(ReserveTarget.DreiMonate, "3 Monatsausgaben"),
            new Choice<ReserveTarget>(ReserveTarget.SechsMonate, "6 Monatsausgaben"),
            new Choice<ReserveTarget>(ReserveTarget.Individuell, "Individuelles Ziel")
        };
        Edit("Notgroschen einstellen", form =>
        {
            form.Choice("Zielstufe", options, options.First(x => x.Value == settings.Target),
                displayMember: nameof(Choice<ReserveTarget>.Label));
            Put(form, "Individueller Zielbetrag", settings.CustomTarget);
            form.Text("Monatsausgaben manuell (optional)", settings.NecessaryExpenses?.ToString("0.##"));
        }, form => ChangeWealth(w => w with
        {
            Emergency = new(form.Selected<Choice<ReserveTarget>>("Zielstufe").Value,
                form.Amount("Individueller Zielbetrag", positive: true),
                string.IsNullOrWhiteSpace(form.Value("Monatsausgaben manuell (optional)"))
                    ? null : form.Amount("Monatsausgaben manuell (optional)", positive: true))
        }));
        ShowReserve();
    }

    private void SelectNecessaryExpenses()
    {
        var expenses = data.Expenses.Where(FinancialForecastService.Included)
            .Where(x => x.Interval != PaymentInterval.Einmalig)
            .Select((expense, index) => (expense.Id, Label: $"{expense.Name} · {Money(FinancialForecastService.MonthlyAverage(expense))} · {index + 1}")).ToArray();
        if (expenses.Length == 0)
        {
            Error("Es sind keine aktiven wiederkehrenden Ausgaben vorhanden.");
            return;
        }
        Edit("Notwendige Ausgaben auswählen", form =>
        {
            foreach (var expense in expenses)
                form.Check(expense.Label, data.Wealth.NecessaryExpenseIds.Contains(expense.Id));
        }, form => ChangeWealth(w => w with
        {
            NecessaryExpenseIds = expenses.Where(x => form.Checked(x.Label)).Select(x => x.Id).ToArray(),
            Emergency = w.Emergency with { NecessaryExpenses = null }
        }));
        ShowReserve();
    }

    private GoalDetails Details(SavingsGoal goal) => data.Wealth.Goals.GetValueOrDefault(goal.Id) ??
        new(GoalCategory.Individuell, "", null, DateTime.Today, 10, 0, PlanStatus.Aktiv,
            "", null, 18, Array.Empty<GoalDeposit>());

    private DateTime? GoalDeadline(SavingsGoal goal, GoalDetails detail) =>
        detail.Category == GoalCategory.Kinder && detail.BirthDate is DateTime birth
            ? birth.AddYears(detail.TargetAge) : goal.TargetDate;

    private void ShowGoalForecast(SavingsGoal goal)
    {
        var detail = Details(goal);
        var panel = OpenPage(goal.Name, "Sparziel, Einzahlungen und Prognose");
        DateTime start = detail.Start.Date > DateTime.Today ? detail.Start.Date : DateTime.Today;
        DateTime? deadline = GoalDeadline(goal, detail);
        DateTime? estimate = CompoundGrowthService.ReachDate(goal.Saved, goal.Target, goal.MonthlyContribution,
            detail.AnnualRate, start);
        int months = deadline.HasValue ? Math.Clamp(CompoundGrowthService.MonthsUntil(start, deadline.Value), 0, 600) : 0;
        decimal? required = deadline.HasValue ? CompoundGrowthService.RequiredRate(goal.Saved, goal.Target, detail.AnnualRate, months) : null;
        var account = data.Wealth.Accounts.FirstOrDefault(x => x.Id == detail.AccountId);
        Cards(panel, ("Zielbetrag", Money(goal.Target), Navy), ("Reserviert", Money(goal.Saved), Green),
            ("Fehlender Betrag", Money(goal.Remaining), Orange), ("Erforderlich / Monat", required.HasValue ? Money(required.Value) : "–", Navy),
            ("Prognoseziel", Date(estimate), Green), ("Zieldatum", Date(deadline), Navy),
            ("Abweichung", deadline.HasValue && estimate.HasValue ? $"{(estimate.Value - deadline.Value).Days:+0;-0;0} Tage" : "–", Navy));
        Caption(panel, $"{detail.Category} · {detail.Beneficiary} · {detail.Status} · Priorität {detail.Priority}");
        Caption(panel, $"Kontoinhaber: {account?.Owner ?? "–"} · Konto: {account?.Name ?? "–"}");
        if (detail.Category == GoalCategory.Kinder && deadline.HasValue)
        {
            var forecast = CompoundGrowthService.Project(new(goal.Saved, goal.MonthlyContribution, 0, months, 0, 0, 0, false),
                detail.AnnualRate).Last();
            Cards(panel, ("Wert zum Zielalter", Money(forecast.Value), Green),
                ("Künftige Einzahlungen", Money(forecast.PaidIn - goal.Saved), Navy), ("Modellierter Wertzuwachs", Money(forecast.Growth), Navy),
                ("Erfasste Einmalzahlungen", Money(detail.Deposits.Sum(x => x.Amount)), Navy));
        }
        if (!string.IsNullOrWhiteSpace(detail.Notes)) Caption(panel, detail.Notes);
        var buttons = Actions(panel);
        AddButton(buttons, "Zur Sparübersicht", ShowSavings);
        AddButton(buttons, "+ Einzahlung / Geschenk", () =>
        {
            Edit("Einzahlung zum Sparziel erfassen", form =>
            {
                form.Date("Datum", DateTime.Today);
                Put(form, "Betrag", 0);
                form.Text("Beschreibung");
            }, form =>
            {
                DateTime date = form.RequiredDate("Datum");
                if (date > DateTime.Today) throw new FormatException("Das Buchungsdatum darf nicht in der Zukunft liegen.");
                decimal amount = form.Amount("Betrag", positive: true);
                var changed = goal with { Saved = goal.Saved + amount };
                ValidateReservation(changed, detail);
                var deposits = detail.Deposits.Append(new GoalDeposit(Guid.NewGuid(), date, amount, form.Required("Beschreibung"))).ToArray();
                return SaveGoal(goal, changed, detail with { Deposits = deposits });
            });
            ShowGoalForecast(data.SavingsGoals.Single(x => x.Id == goal.Id));
        }, Green);
        Table(panel, detail.Deposits.OrderByDescending(x => x.Date).Select(x => new { Day = Date(x.Date), x.Description,
            Value = Money(x.Amount) }).ToArray(), ("Datum", "Day"), ("Einzahlung", "Description"), ("Betrag", "Value"));
        Caption(panel, "Einzahlungen erhöhen den reservierten Zielbetrag. Den Kontostand kannst du in der Vermögensübersicht pflegen.");
    }

    private void ValidateReservation(SavingsGoal goal, GoalDetails details)
    {
        if (details.AccountId is not Guid accountId) return;
        var account = data.Wealth.Accounts.Single(x => x.Id == accountId);
        decimal reserved = data.SavingsGoals.Where(x => x.Id != goal.Id &&
            data.Wealth.Goals.GetValueOrDefault(x.Id)?.AccountId == accountId).Sum(x => x.Saved);
        if (goal.Saved + reserved > account.BalanceOn(DateTime.Today))
            throw new FormatException("Die Reservierungen für dieses Konto überschreiten seinen aktuellen Stand.");
    }

    private bool SaveGoal(SavingsGoal? original, SavingsGoal updated, GoalDetails detail) => Change(d =>
    {
        if (original is null) d.SavingsGoals.Add(updated);
        else d.SavingsGoals[d.SavingsGoals.IndexOf(original)] = updated;
        var details = new Dictionary<Guid, GoalDetails>(d.Wealth.Goals) { [updated.Id] = detail };
        d.Wealth = d.Wealth with { Goals = details };
    });
}
