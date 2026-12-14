using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SkiaSharp;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record GoalRow(SavingsGoal Goal, string Target, string Saved, string Remaining,
        string Contribution, string TargetDate, string ProgressLabel, double Progress);
    private sealed record SnapshotRow(PortfolioSnapshot Snapshot, string Date, string Securities,
        string Cash, string Total);

    private void ShowSavings() => ShowSavings(false);

    private void ShowSavings(bool showDepot)
    {
        var panel = OpenPage("Sparübersicht",
            "Verfolge deine Sparziele und erfasse Depotstände von Trade Republic.");
        var savings = new StackPanel();
        var depot = new StackPanel();
        PageTabs(panel, ("Sparziele", savings), ("Trade Republic", depot)).SelectedIndex = showDepot ? 1 : 0;
        Cards(savings,
            ("Für Ziele erfasst", Money(data.SavingsGoals.Sum(x => x.Saved)), Green),
            ("Bis zu den Zielen offen", Money(data.SavingsGoals.Sum(x => x.Remaining)), Navy),
            ("Geplante Sparrate / Monat", Money(data.SavingsGoals.Sum(x => x.MonthlyContribution)), Navy));
        Caption(savings, "Sparraten dienen hier der Zielplanung. Dein Monatsüberschuss bleibt davon unberührt.");

        var filters = Actions(savings);
        var categories = new[] { new Choice<GoalCategory?>(null, "Alle Kategorien") }
            .Concat(Enum.GetValues<GoalCategory>().Select(x => new Choice<GoalCategory?>(x, x.ToString()))).ToArray();
        var categoryFilter = new ComboBox { ItemsSource = categories, SelectedIndex = 0, DisplayMemberPath = "Label", MinWidth = 155 };
        filters.Children.Add(new Label { Content = "Zielkategorie", Target = categoryFilter });
        filters.Children.Add(categoryFilter);
        var goalChart = VisibleChartSection(savings, "Sparfortschritt im Vergleich");
        var actions = Actions(savings);
        var goals = Table(savings, Array.Empty<GoalRow>(),
            ("Sparziel", "Goal.Name"), ("Zielbetrag", "Target"), ("Gespart", "Saved"), ("Noch offen", "Remaining"),
            ("Sparrate / Monat", "Contribution"), ("Zieldatum", "TargetDate"), ("Stand", "ProgressLabel"));
        void Filter()
        {
            var category = (categoryFilter.SelectedItem as Choice<GoalCategory?>)?.Value;
            var filtered = data.SavingsGoals.Where(x => category is null || Details(x).Category == category).ToArray();
            goals.ItemsSource = filtered.Select(x => new GoalRow(x, Money(x.Target), Money(x.Saved), Money(x.Remaining), Money(x.MonthlyContribution),
                    Date(GoalDeadline(x, Details(x))), x.Remaining == 0 ? "Erreicht" : $"{x.Progress:N1} %", (double)x.Progress)).ToArray();
            goalChart.Children.Clear();
            var shown = filtered.OrderByDescending(x => x.Target).Take(8).ToArray();
            if (shown.Length == 0)
                Caption(goalChart, "Für diese Auswahl sind keine Sparziele vorhanden.");
            else
            {
                if (shown.Length < filtered.Length)
                    Caption(goalChart, "Gezeigt werden die acht Ziele mit dem größten Zielbetrag.");
                goalChart.Children.Add(FinanceChart(shown.Select(x => x.Name).ToArray(), "€",
                    StackedColumns("Vom Ziel erreicht", shown.Select(x => Math.Min(x.Target, x.Saved)), ChartTeal),
                    StackedColumns("Bis zum Ziel offen", shown.Select(x => x.Remaining), ChartAmber)));
            }
        }
        categoryFilter.SelectionChanged += (_, _) => Filter();
        Filter();
        var progress = new FrameworkElementFactory(typeof(ProgressBar));
        progress.SetValue(FrameworkElement.HeightProperty, 14d);
        progress.SetValue(Control.ForegroundProperty, Green);
        progress.SetBinding(ProgressBar.ValueProperty, new Binding("Progress") { Mode = BindingMode.OneWay });
        goals.Columns.Add(new DataGridTemplateColumn
        {
            Header = "Fortschritt", MinWidth = 100, CellTemplate = new DataTemplate { VisualTree = progress }
        });

        AddButton(actions, "+ Sparziel hinzufügen", () => EditSavingsGoal(null), Green);
        AddButton(actions, "Sparziel bearbeiten", () =>
        {
            if (goals.SelectedItem is GoalRow row)
                EditSavingsGoal(row.Goal);
            else
                Error("Bitte wähle ein Sparziel aus.");
        });
        AddButton(actions, "Prognose und Einzahlungen", () =>
        {
            if (goals.SelectedItem is GoalRow row) ShowGoalForecast(row.Goal);
            else Error("Bitte wähle ein Sparziel aus.");
        });
        AddButton(actions, "Sparziel löschen", () =>
        {
            if (goals.SelectedItem is not GoalRow row)
                Error("Bitte wähle ein Sparziel aus.");
            else if (Confirm($"Sparziel „{row.Goal.Name}“ löschen?") && Change(d =>
            {
                d.SavingsGoals.Remove(row.Goal);
                d.Wealth = d.Wealth with
                {
                    Goals = d.Wealth.Goals.Where(x => x.Key != row.Goal.Id).ToDictionary(),
                    Rules = d.Wealth.Rules.Where(x => x.Target != AllocationTarget.Sparziel ||
                        x.TargetId != row.Goal.Id).ToArray()
                };
            }))
                ShowSavings();
        }, Red);

        var snapshots = data.PortfolioSnapshots.OrderByDescending(x => x.Date).ToArray();
        if (snapshots.FirstOrDefault() is PortfolioSnapshot latest)
        {
            Caption(depot, $"Zuletzt erfasster Depotstand vom {Date(latest.Date)}");
            Cards(depot, ("Wertpapiere", Money(latest.Securities), Navy),
                ("Verrechnungsguthaben", Money(latest.Cash), Navy), ("Depot gesamt", Money(latest.Total), Green));
        }

        Caption(depot, "Trage Wertpapierwert und verfügbares Guthaben getrennt ein. Depotstände und Sparziele werden separat ausgewiesen.");
        var depotActions = Actions(depot);
        var portfolio = Table(depot, snapshots.Select(x => new SnapshotRow(x, Date(x.Date), Money(x.Securities),
            Money(x.Cash), Money(x.Total))).ToArray(),
            ("Stichtag", "Date"), ("Wertpapiere", "Securities"), ("Verrechnungsguthaben", "Cash"), ("Gesamtwert", "Total"));

        AddButton(depotActions, "+ Depotstand erfassen", () => EditPortfolioSnapshot(null), Green);
        AddButton(depotActions, "Depotstand bearbeiten", () =>
        {
            if (portfolio.SelectedItem is SnapshotRow row)
                EditPortfolioSnapshot(row.Snapshot);
            else
                Error("Bitte wähle einen Depotstand aus.");
        });
        AddButton(depotActions, "Depotstand löschen", () =>
        {
            if (portfolio.SelectedItem is not SnapshotRow row)
                Error("Bitte wähle einen Depotstand aus.");
            else if (Confirm($"Depotstand vom {row.Date} löschen?") && Change(d => d.PortfolioSnapshots.Remove(row.Snapshot)))
                ShowSavings(true);
        }, Red);

        if (snapshots.Length >= 2)
        {
            var ordered = snapshots.Reverse().ToArray();
            AddChart(depot, "Verlauf der erfassten Depotstände", ordered.Select(x => Date(x.Date)).ToArray(),
                Line("Depot gesamt", ordered.Select(x => x.Total), ChartTeal));
        }
    }

    private void EditSavingsGoal(SavingsGoal? original)
    {
        const string name = "Bezeichnung", target = "Zielbetrag", saved = "Bereits gespart",
            monthly = "Geplante monatliche Sparrate", date = "Zieldatum (optional)";
        var goal = original ?? new SavingsGoal(Guid.NewGuid(), "", 0, 0, 0, null);
        var detail = Details(goal);
        Edit(original is null ? "Sparziel hinzufügen" : "Sparziel bearbeiten", form =>
        {
            form.Text(name, goal.Name);
            form.Text(target, goal.Target.ToString("N2"));
            form.Text(saved, goal.Saved.ToString("N2"));
            form.Text(monthly, goal.MonthlyContribution.ToString("N2"));
            form.Date(date, goal.TargetDate);
            form.Choice("Zielkategorie", Enum.GetValues<GoalCategory>(), detail.Category);
            form.Text("Eigentümer oder Begünstigter", detail.Beneficiary);
            AccountChoice(form, "Zugeordnetes Konto", detail.AccountId);
            form.Date("Startdatum", detail.Start);
            Put(form, "Priorität", detail.Priority);
            Put(form, "Verzinsung pro Jahr (%)", detail.AnnualRate);
            form.Choice("Status", Enum.GetValues<PlanStatus>(), detail.Status);
            form.Date("Geburtsdatum für Kinderziel", detail.BirthDate);
            Put(form, "Zielalter", detail.TargetAge);
            form.Text("Notizen", detail.Notes);
        }, form =>
        {
            var modified = goal with
            {
                Name = form.Required(name), Target = form.Amount(target, positive: true),
                Saved = form.Amount(saved), MonthlyContribution = form.Amount(monthly),
                TargetDate = form.OptionalDate(date)
            };
            var changed = detail with
            {
                Category = form.Selected<GoalCategory>("Zielkategorie"),
                Beneficiary = form.Value("Eigentümer oder Begünstigter"),
                AccountId = form.Selected<Choice<Guid?>>("Zugeordnetes Konto").Value,
                Start = form.RequiredDate("Startdatum"), Priority = Whole(form, "Priorität", 1, 999),
                AnnualRate = Signed(form, "Verzinsung pro Jahr (%)"), Status = form.Selected<PlanStatus>("Status"),
                BirthDate = form.OptionalDate("Geburtsdatum für Kinderziel"),
                TargetAge = Whole(form, "Zielalter", 1, 80), Notes = form.Value("Notizen")
            };
            if (changed.Category == GoalCategory.Kinder &&
                (string.IsNullOrWhiteSpace(changed.Beneficiary) || changed.BirthDate is null || changed.BirthDate > DateTime.Today))
                throw new FormatException("Für ein Kinderziel werden ein Begünstigter und ein gültiges Geburtsdatum benötigt.");
            if (modified.TargetDate < changed.Start)
                throw new FormatException("Das Ziel darf nicht vor dem Startdatum liegen.");
            ValidateReservation(modified, changed);
            return SaveGoal(original, modified, changed);
        });
        ShowSavings();
    }

    private void EditPortfolioSnapshot(PortfolioSnapshot? original)
    {
        const string date = "Stichtag", securities = "Wertpapierwert", cash = "Verrechnungsguthaben";
        var snapshot = original ?? new PortfolioSnapshot(DateTime.Today, 0, 0);
        Edit(original is null ? "Depotstand erfassen" : "Depotstand bearbeiten", form =>
        {
            form.Date(date, snapshot.Date);
            form.Text(securities, snapshot.Securities.ToString("N2"));
            form.Text(cash, snapshot.Cash.ToString("N2"));
        }, form =>
        {
            DateTime day = form.RequiredDate(date);
            if (day > DateTime.Today)
                throw new FormatException("Der Stichtag darf nicht in der Zukunft liegen.");
            if (data.PortfolioSnapshots.Any(x => x != original && x.Date.Date == day))
                throw new FormatException("Für diesen Stichtag gibt es bereits einen Depotstand. Bitte bearbeite den vorhandenen Eintrag.");

            var modified = new PortfolioSnapshot(day, form.Amount(securities), form.Amount(cash));
            return Change(d =>
            {
                if (original is null)
                    d.PortfolioSnapshots.Add(modified);
                else
                    d.PortfolioSnapshots[d.PortfolioSnapshots.IndexOf(original)] = modified;
            });
        });
        ShowSavings(true);
    }
}
