using System.Windows;
using System.Windows.Controls;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.WPF;
using SkiaSharp;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private static readonly int[] ForecastLengths = { 6, 12, 24, 36, 60 };

    private decimal ActiveInstallments() => data.Obligations.Where(x => x.Status == ObligationStatus.Aktiv &&
        x.PaymentStartDate.Date <= DateTime.Today && PaymentCalculationService.Remaining(data, x) > 0)
        .Sum(x => x.MonthlyInstallment);

    private sealed record Milestone(string Month, string Event, string Relief);
    private sealed record ForecastRow(string Month, string Income, string Recurring, string OneOff,
        string Rates, string Special, string Paid, string PaidSpecial, string Surplus, string Debt, string Relief);

    private void ShowForecast()
    {
        var panel = OpenPage("Finanzprognose",
            "Einnahmen und Ausgaben werden mit den aktuell hinterlegten Werten fortgeschrieben. " +
            "Offene Rückstände sind im laufenden Monat eingeplant. Zinsen und zusätzliche Gebühren sind nicht eingerechnet.");
        var picker = new ComboBox
        {
            ItemsSource = ForecastLengths, SelectedItem = ForecastLengths.Contains(data.ForecastMonths) ? data.ForecastMonths : 12,
            Width = 100, Margin = new Thickness(5, 0, 0, 8)
        };
        var settings = Actions(panel);
        settings.Children.Add(new Label { Content = "Prognosezeitraum in Monaten", Target = picker });
        settings.Children.Add(picker);
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is int count && Change(d => d.ForecastMonths = count))
                ShowForecast();
        };

        var projections = Projections();
        var rows = FinancialForecastService.Build(data, DateTime.Today, (int)picker.SelectedItem, projections);
        var milestones = projections.Where(x => x.EndDate.HasValue).OrderBy(x => x.EndDate).ToArray();
        var next = milestones.FirstOrDefault();
        bool incomplete = projections.Any(x => x.EndDate is null && PaymentCalculationService.Remaining(data, x.Obligation) > 0);
        Cards(panel,
            ("Nächste Tilgung", next is null ? "–" : Date(next.EndDate), Navy),
            ("Voraussichtlich schuldenfrei", incomplete ? "Termin offen" : Date(milestones.LastOrDefault()?.EndDate), Navy),
            ("Entlastung aus Tilgungen", Money(milestones.Sum(x => x.Obligation.MonthlyInstallment)), Green));
        if (incomplete)
            Caption(panel, "Für offene pausierte oder archivierte Verpflichtungen wird kein Tilgungsende prognostiziert.");

        var liquidAccounts = data.Wealth.Accounts.Where(x => x.Active && WealthCalculationService.Liquid(x)).ToArray();
        var liquidity = VisibleChartSection(panel, "Liquidität und monatlicher Cashflow");
        if (liquidAccounts.Length == 0)
            Caption(liquidity, "Sobald ein liquides Konto erfasst ist, erscheint der voraussichtliche Kontostand.");
        var timeline = rows.Skip(liquidAccounts.Length > 0 ? 1 : 0).ToArray();
        var timelineLabels = timeline.Select(x => x.Month.ToString("MM/yy")).ToArray();
        var cashflow = StackedColumns("Monatsüberschuss", timeline.Select(x => Math.Max(0, x.Surplus)), ChartTeal);
        var shortfall = StackedColumns("Unterdeckung", timeline.Select(x => Math.Min(0, x.Surplus)), ChartRed);
        if (liquidAccounts.Length > 0 && timeline.Length > 0)
        {
            decimal balance = liquidAccounts.Sum(x => x.BalanceOn(DateTime.Today));
            var balances = timeline.Select(x =>
            {
                balance += x.Surplus;
                return balance;
            }).ToArray();
            var cashflowChart = FinanceChart(timelineLabels, "€", cashflow, shortfall,
                Line("Voraussichtlicher Endbestand", balances, ChartAmber));
            liquidity.Children.Add(cashflowChart);
            Caption(liquidity, "Ausgehend vom erfassten liquiden Bestand und den Überschüssen ab dem nächsten vollen Monat.");
        }
        else
            liquidity.Children.Add(FinanceChart(timelineLabels, "€", cashflow, shortfall));

        string[] labels = rows.Select(x => x.Month.ToString("MM/yy")).ToArray();
        AddVisibleChart(panel, "Ausgabenstruktur nach Monaten", labels,
            StackedColumns("Reguläre Ausgaben", rows.Select(x => x.RecurringExpenses), ChartBlue),
            StackedColumns("Einmalige Ausgaben", rows.Select(x => x.OneOffExpenses), ChartAmber),
            StackedColumns("Raten", rows.Select(x => x.PlannedRates + x.PaidRates), ChartTeal),
            StackedColumns("Sondertilgungen", rows.Select(x => x.PlannedRepayments + x.PaidRepayments), ChartRed));

        Table(panel, rows.Select(x => new ForecastRow(x.Month.ToString("MMMM yyyy"), Money(x.Income),
            Money(x.RecurringExpenses), Money(x.OneOffExpenses), Money(x.PlannedRates), Money(x.PlannedRepayments),
            Money(x.PaidRates), Money(x.PaidRepayments), Money(x.Surplus), Money(x.RemainingDebt),
            Money(x.ReleasedInstallments))).ToArray(),
            ("Monat", "Month"), ("Einnahmen", "Income"), ("Reguläre Ausgaben", "Recurring"),
            ("Einmalig", "OneOff"), ("Offene Raten", "Rates"), ("Geplante Sondertilgungen", "Special"),
            ("Gebuchte Raten", "Paid"), ("Gebuchte Sondertilgungen", "PaidSpecial"),
            ("Überschuss", "Surplus"), ("Restschuld", "Debt"), ("Frei werdende Monatsraten", "Relief"));

        var milestonePanel = DetailSection(panel, "Finanzielle Meilensteine");
        Table(milestonePanel, milestones.Select(x => new Milestone(x.EndDate!.Value.ToString("MMMM yyyy"),
            $"{x.Obligation.CreditorName} endet", Money(x.Obligation.MonthlyInstallment))).ToArray(),
            ("Zeitpunkt", "Month"), ("Ereignis", "Event"), ("Monatliche Entlastung", "Relief"));

        AddChart(panel, "Ratenbelastung und frei werdende Raten", labels,
            Line("Ratenbelastung", rows.Select(x => x.PlannedRates + x.PaidRates), ChartAmber),
            Columns("Frei werdende Raten", rows.Select(x => x.ReleasedInstallments), ChartTeal));
        AddChart(panel, "Entwicklung der gesamten Restschuld", labels,
            Line("Restschuld", rows.Select(x => x.RemainingDebt), ChartRed));
        AddChart(panel, "Entwicklung des Monatsüberschusses", labels,
            Line("Überschuss", rows.Select(x => x.Surplus), ChartBlue));
        AddChart(panel, "Einnahmen gegenüber Ausgaben", labels,
            Columns("Einnahmen", rows.Select(x => x.Income), ChartTeal),
            Columns("Ausgaben", rows.Select(x => x.Outflow), ChartRed));
    }

    private void ShowDashboard()
    {
        var panel = OpenPage("Dashboard", "Übersicht deiner aktuellen Finanzplanung");
        var projections = Projections();
        ForecastMonth month = FinancialForecastService.Build(data, DateTime.Today, 1, projections)[0];
        var nextDue = projections.Select(x => x.Rates.FirstOrDefault()).OfType<ScheduledRate>()
            .OrderBy(x => x.Date).FirstOrDefault();
        var nextEnd = projections.Where(x => x.EndDate.HasValue).OrderBy(x => x.EndDate).FirstOrDefault();
        decimal original = data.Obligations.Sum(x => x.OriginalAmount);
        decimal paid = data.Obligations.Sum(x => PaymentCalculationService.TotalPaid(data, x));
        decimal progress = original == 0 ? 0 : paid / original * 100;
        int active = data.Obligations.Count(x => x.Status == ObligationStatus.Aktiv &&
            PaymentCalculationService.Remaining(data, x) > 0);
        var focus = FocusCard(panel, $"Verfügbar im {month.Month:MMMM yyyy}", Money(month.Surplus),
            month.Surplus < 0 ? Red : Green);
        Caption(focus, month.Surplus < 0 ? "Die fälligen Ausgaben liegen über den Einnahmen."
            : "Nach den erfassten Ausgaben, Raten und Tilgungen.");
        var quick = Actions(focus);
        AddButton(quick, "+ Ausgabe erfassen", () => EditExpense(null), Green);
        AddButton(quick, "Wer zahlt was?", () => ShowPayerPlanning());

        var tasks = new StackPanel();
        SectionTitle(tasks, "Als Nächstes");
        if (nextDue is not null)
        {
            string label = nextDue.Status == "Überfällig" ? "Überfällige Rate" : "Nächste Rate";
            Caption(tasks, $"{label} · {Date(nextDue.Date)} · {Money(nextDue.Amount)}");
            AddButton(Actions(tasks), "Zahlungsverpflichtungen öffnen", () => ShowObligations());
        }
        else
            Caption(tasks, "Aktuell sind keine offenen Raten eingeplant.");
        panel.Children.Add(Surface(tasks, new Thickness(14, 0, 14, 6), new Thickness(0, 0, 0, 8)));

        ChartPair(panel, out var budget, out var composition);
        AddGauge(budget, "Budgetauslastung", month.Income > 0 ? month.Outflow / month.Income : null,
            month.Income > 0 ? $"{Money(month.Outflow)} fällig von {Money(month.Income)} Einnahmen."
                : "Für die Auslastung fehlen erfasste Einnahmen.", month.Outflow > month.Income ? Red : Green);
        var expenses = data.Expenses.Where(x => x.Amount > 0 && FinancialForecastService.DueIn(x, month.Month))
            .GroupBy(x => x.Category)
            .Select(g => (Name: g.Key, Amount: g.Sum(x => x.Amount))).ToList();
        if (month.PlannedRates + month.PaidRates > 0)
            expenses.Add(("Ratenzahlungen", month.PlannedRates + month.PaidRates));
        if (month.PlannedRepayments + month.PaidRepayments > 0)
            expenses.Add(("Sondertilgungen", month.PlannedRepayments + month.PaidRepayments));

        AddDonut(composition, "Verteilung der Ausgaben", expenses,
            "Für diesen Monat sind keine Ausgaben erfasst.");

        var debtDetails = DetailSection(panel, "Raten und Tilgungsfortschritt");
        Cards(debtDetails,
            ("Reguläre Monatsausgaben", Money(month.RecurringExpenses), Navy),
            ("Gesamte offene Restschuld", Money(original - paid), Navy),
            ("Monatliche Ratenbelastung", Money(month.PlannedRates + month.PaidRates), Orange),
            ("Aktive Verpflichtungen", active.ToString(), Navy),
            ("Nächste fällige Rate", nextDue is null ? "–" : $"{Date(nextDue.Date)} · {Money(nextDue.Amount)}",
                nextDue?.Status == "Überfällig" ? Red : Orange),
            ("Nächste auslaufende Verpflichtung", nextEnd is null ? "–" : $"{nextEnd.Obligation.CreditorName} · {Date(nextEnd.EndDate)}", Navy),
            ("Nächste monatliche Entlastung", nextEnd is null ? "–" : Money(nextEnd.Obligation.MonthlyInstallment), Green));

        Caption(debtDetails, $"Gesamt-Tilgungsfortschritt · {progress:N1} %");
        debtDetails.Children.Add(new ProgressBar { Height = 14, Value = (double)progress, Foreground = Green });

        var maintenance = DetailSection(panel, "Haushaltswerte zurücksetzen");
        AddButton(Actions(maintenance), "Alle Werte zurücksetzen", () =>
        {
            if (!Confirm("Möchtest du wirklich alle Einnahmen und Ausgaben auf null setzen?"))
                return;
            if (Change(d =>
            {
                d.Income.Clear();
                for (int i = 0; i < d.Expenses.Count; i++)
                    d.Expenses[i] = d.Expenses[i] with { Amount = 0 };
            }))
                ShowDashboard();
        }, Red);

    }

    private static ISeries Line(string name, IEnumerable<decimal> values, SKColor color) => new LineSeries<double>
    {
        Name = name, Values = values.Select(x => (double)x).ToArray(), Fill = null,
        Stroke = new SolidColorPaint(color) { StrokeThickness = 2 }, GeometrySize = 4,
        GeometryFill = new SolidColorPaint(color), LineSmoothness = 0
    };

    private static ISeries Columns(string name, IEnumerable<decimal> values, SKColor color) => new ColumnSeries<double>
    {
        Name = name, Values = values.Select(x => (double)x).ToArray(), Fill = new SolidColorPaint(color)
    };

    private static readonly SKColor ChartTeal = new(131, 203, 169);
    private static readonly SKColor ChartBlue = new(137, 175, 217);
    private static readonly SKColor ChartAmber = new(233, 184, 108);
    private static readonly SKColor ChartRed = new(243, 145, 147);

    private static ISeries StackedColumns(string name, IEnumerable<decimal> values, SKColor color) =>
        new StackedColumnSeries<double>
        {
            Name = name, Values = values.Select(x => (double)x).ToArray(), Fill = new SolidColorPaint(color)
        };

    private static void AddChart(Panel panel, string title, string[] labels, params ISeries[] series) =>
        AddChart(panel, title, labels, "€", series);

    private static void AddChart(Panel panel, string title, string[] labels, string unit, params ISeries[] series) =>
        DetailSection(panel, title).Children.Add(FinanceChart(labels, unit, series));

    private static StackPanel VisibleChartSection(Panel panel, string title)
    {
        var card = new StackPanel();
        SectionTitle(card, title);
        var content = new StackPanel();
        card.Children.Add(content);
        panel.Children.Add(Surface(card, new Thickness(14, 0, 14, 8), new Thickness(0, 4, 0, 8)));
        return content;
    }

    private static void AddVisibleChart(Panel panel, string title, string[] labels, params ISeries[] series) =>
        VisibleChartSection(panel, title).Children.Add(FinanceChart(labels, "€", series));

    private static SolidColorPaint ChartText() => new(new SKColor(208, 197, 182));

    private static CartesianChart FinanceChart(string[] labels, string unit, params ISeries[] series) => new()
    {
        Height = 220, Series = series, LegendPosition = LegendPosition.Bottom, LegendTextPaint = ChartText(),
        XAxes = new[] { new Axis { Labels = labels, MinStep = 1, LabelsPaint = ChartText() } },
        YAxes = new[] { new Axis { LabelsPaint = ChartText(), SeparatorsPaint = new SolidColorPaint(new SKColor(59, 52, 48)),
            Labeler = value => $"{value.ToString("N0", German)} {unit}" } }
    };
}
