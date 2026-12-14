using System.Windows;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.WPF;
using SkiaSharp;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private void WealthDashboard_Click(object sender, RoutedEventArgs e) => Open(ShowWealthDashboard);

    private (WealthPosition Position, ForecastMonth Month, List<DebtProjection> Debts, int Suggested)
        WealthContext(DateTime today)
    {
        var debts = Projections();
        var month = FinancialForecastService.Build(data, today, 1, debts)[0];
        var position = WealthCalculationService.Position(data, today);
        var latest = data.Wealth.Closures.Where(x => x.Month <= month.Month)
            .OrderBy(x => x.Month).ThenBy(x => x.Recorded).LastOrDefault();
        decimal rate = latest is null ? 0 : WealthCalculationService.SavingsRate(latest.Savings, latest.ActualIncome);
        int phase = WealthCalculationService.Phase(data, position, month.Surplus, rate,
            WealthCalculationService.HasCriticalDebt(data, today, debts));
        return (position, month, debts, phase);
    }

    private void ShowWealthDashboard()
    {
        var panel = OpenPage("Finanzübersicht", "Haushalt, Schulden, Rücklagen und Vermögensaufbau.");
        DateTime today = DateTime.Today;
        var (position, month, debts, suggestion) = WealthContext(today);
        var closures = data.Wealth.Closures.GroupBy(x => x.Month)
            .Select(g => g.OrderBy(x => x.Recorded).Last()).OrderBy(x => x.Month).ToArray();
        var lastClose = closures.LastOrDefault();
        decimal target = WealthCalculationService.EmergencyTarget(data);
        decimal income = month.Income;
        var open = debts.Where(x => PaymentCalculationService.Remaining(data, x.Obligation) > 0).ToArray();
        string debtEnd = open.Length == 0 ? "Schuldenfrei" :
            open.All(x => x.EndDate.HasValue) ? Date(open.Max(x => x.EndDate)) : "Offen";
        var focus = FocusCard(panel, "Nettovermögen", Money(position.Net), position.Net < 0 ? Red : ThemeBrush("AccentBrush"));
        Caption(focus, "Kontostände abzüglich offener Schulden.");
        var links = Actions(focus);
        AddButton(links, "Kontostände pflegen", ShowWealthAccounts, Green);
        AddButton(links, "Rücklagen ansehen", ShowReserve);
        if (target > 0)
        {
            Caption(focus, $"Notgroschen · {Math.Min(1, position.Reserve / target):P0} des Ziels erreicht");
            focus.Children.Add(new System.Windows.Controls.ProgressBar { Height = 7,
                Value = (double)(Math.Min(1, position.Reserve / target) * 100), Foreground = Green });
        }

        int phase = data.Wealth.Stability.OverridePhase ?? suggestion;
        SectionTitle(panel, $"Phase {phase} · {WealthCalculationService.PhaseName(phase)}");
        Caption(panel, $"Vorgeschlagen aus Haushaltsdaten: Phase {suggestion} · {WealthCalculationService.PhaseName(suggestion)}.");
        var actions = Actions(panel);
        AddButton(actions, "Phasen und Schwellenwerte", EditStability);

        var details = DetailSection(panel, "Weitere Finanzkennzahlen");
        Cards(details, ("Verfügbarer Überschuss", Money(month.Surplus), month.Surplus < 0 ? Red : Green),
            ("Offene Restschulden", Money(position.Debt), Red), ("Nettoeinnahmen", Money(income), Green), ("Fällige Gesamtausgaben", Money(month.Outflow), Navy),
            ("Monatliche Tilgung", Money(month.PlannedRates + month.PaidRates + month.PlannedRepayments + month.PaidRepayments), Navy),
            ("Liquides Vermögen", Money(position.Cash), Green), ("Investiertes Vermögen", Money(position.Invested), Navy),
            ("Sparquote · letzter Abschluss", lastClose is null ? "–" : $"{WealthCalculationService.SavingsRate(lastClose.Savings, lastClose.ActualIncome):N1} %", Green),
            ("Vermögensaufbau · letzter Abschluss", lastClose is null ? "–" : Money(lastClose.Savings), Green),
            ("Entschuldung · Schätzung", debtEnd, Navy));
        Caption(details, "Nettovermögen = Kontostände abzüglich Restschulden. Die Sparquote verwendet die Netto-Sparleistung und das Nettoeinkommen des letzten Abschlusses.");

        string[] labels = { today.ToString("MMMM yyyy") };
        AddChart(panel, "Einnahmen und fällige Ausgaben", labels,
            Columns("Einnahmen", new[] { income }, ChartTeal),
            Columns("Ausgaben", new[] { month.Outflow }, ChartRed));
        AddDonut(panel, "Wo das Vermögen liegt", new[] { ("Liquide Mittel", position.Cash),
            ("Investiertes Vermögen", position.Invested), ("Sonstige Werte", position.Other) },
            "Erfasste Konten und Anlagen erscheinen hier.");
        if (closures.Length == 0)
        {
            Caption(panel, "Vermögensverlauf, Sparquote und Soll/Ist werden aus Monatsabschlüssen aufgebaut.");
            return;
        }

        string[] historical = closures.Select(x => x.Month.ToString("MM/yy")).ToArray();
        AddChart(panel, "Vermögens- und Schuldenentwicklung", historical,
            Line("Vermögen", closures.Select(x => x.Assets), ChartTeal),
            Line("Schulden", closures.Select(x => x.Debt), ChartRed),
            Line("Nettovermögen", closures.Select(x => x.Assets - x.Debt), ChartBlue));
        AddChart(panel, "Entwicklung der Sparquote", historical, "%",
            Line("Sparquote", closures.Select(x => WealthCalculationService.SavingsRate(x.Savings, x.ActualIncome)), ChartTeal));
        AddChart(panel, "Soll/Ist · Überschuss", historical,
            Columns("Soll", closures.Select(x => x.PlanIncome - x.PlanCosts), ChartBlue),
            Columns("Ist", closures.Select(x => x.ActualIncome - x.ActualCosts), ChartTeal));
    }

    private void EditStability()
    {
        var current = data.Wealth.Stability;
        var options = new[] { new Choice<int?>(null, "Automatischer Vorschlag") }.Concat(Enumerable.Range(1, 5)
            .Select(x => new Choice<int?>(x, $"{x} · {WealthCalculationService.PhaseName(x)}"))).ToArray();
        Edit("Finanzielle Stabilitätsphasen", form =>
        {
            form.Choice("Aktuelle Phase", options, options.First(x => x.Value == current.OverridePhase),
                displayMember: nameof(Choice<int?>.Label));
            Put(form, "Grundabsicherung (€)", current.StarterReserve);
            Put(form, "Sicherheit (Monate)", current.SecurityMonths);
            Put(form, "Maximale Restschuld für Vermögensaufbau (€)", current.MaximumDebt);
            Put(form, "Sparquote für Optimierung (%)", current.OptimizationSavingsRate);
            Put(form, "Mindestüberschuss (€)", current.MinimumSurplus);
            Put(form, "Vorlauf gerichtlicher Fristen (Tage)", current.CourtWarningDays);
        }, form => ChangeWealth(w => w with
        {
            Stability = new(form.Selected<Choice<int?>>("Aktuelle Phase").Value,
                form.Amount("Grundabsicherung (€)", positive: true), Signed(form, "Sicherheit (Monate)", 0, 60),
                form.Amount("Maximale Restschuld für Vermögensaufbau (€)"), Signed(form, "Sparquote für Optimierung (%)", 0),
                form.Amount("Mindestüberschuss (€)"), Whole(form, "Vorlauf gerichtlicher Fristen (Tage)", 0, 365))
        }));
        ShowWealthDashboard();
    }
}
