using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record CloseRow(MonthClose Entry, string Month, string Net, string Assets, string Debt,
        string Reserve, string Saved, string Variance, string ActualSurplus);

    private void MonthlyClose_Click(object sender, RoutedEventArgs e) => Open(ShowMonthlyClose);

    private void ShowMonthlyClose()
    {
        var panel = OpenPage("Monatsabschluss", "Halte Soll, Ist und Vermögensstände fest. Korrekturen bleiben als eigene Versionen sichtbar.");
        var actions = Actions(panel);
        AddButton(actions, "+ Monat abschließen", SelectCloseMonth, Green);
        SectionTitle(panel, "Monatsübersicht");
        var entries = WealthHistoryService.Latest(data.Wealth.Closures).ToArray();
        var rows = entries.Reverse().Select(x => new CloseRow(x, x.Month.ToString("MMMM yyyy"),
            Money(x.Assets - x.Debt), Money(x.Assets), Money(x.Debt), Money(x.Reserve), Money(x.Savings),
            Money(WealthHistoryService.Variance(x)), Money(x.ActualIncome - x.ActualCosts))).ToArray();
        var grid = Table(panel, rows, ("Monat", "Month"), ("Vermögen", "Assets"), ("Schulden", "Debt"),
            ("Rücklagen", "Reserve"), ("Nettovermögen", "Net"), ("Netto-Sparleistung", "Saved"),
            ("Ist-Überschuss", "ActualSurplus"), ("Soll/Ist-Abweichung", "Variance"));
        AddButton(actions, "Korrektur erfassen", () =>
        {
            if (grid.SelectedItem is CloseRow row) EditMonthClose(row.Entry.Month);
            else Error("Bitte einen abgeschlossenen Monat auswählen.");
        });
        var years = DetailSection(panel, "Jahresübersicht");
        Table(years, entries.GroupBy(x => x.Month.Year).Reverse().Select(g =>
        {
            var end = g.Last();
            return new
            {
                Year = g.Key, Months = g.Count(), Net = Money(end.Assets - end.Debt), Debt = Money(end.Debt),
                Reserve = Money(end.Reserve), Savings = Money(g.Sum(x => x.Savings)),
                Variance = Money(g.Sum(WealthHistoryService.Variance)),
                NetChange = Money((end.Assets - end.Debt) - (g.First().Assets - g.First().Debt)),
                DebtReduction = Money(g.First().Debt - end.Debt)
            };
        }).ToArray(), ("Jahr", "Year"), ("Abschlüsse", "Months"), ("Nettovermögen", "Net"),
            ("Restschuld", "Debt"), ("Rücklagen", "Reserve"), ("Sparleistung", "Savings"),
            ("Nettoveränderung", "NetChange"), ("Schuldenabbau", "DebtReduction"), ("Soll/Ist", "Variance"));
        Caption(years, "Veränderungen im Jahresvergleich beziehen sich auf den ersten und letzten erfassten Abschluss des jeweiligen Jahres.");

        var audit = DetailSection(panel, "Änderungsverlauf");
        Table(audit, data.Wealth.Closures.OrderByDescending(x => x.Recorded).Select(x => new
        {
            Month = x.Month.ToString("MMMM yyyy"), Recorded = x.Recorded.ToString("g"), x.Notes,
            Income = Money(x.ActualIncome), Costs = Money(x.ActualCosts), Saved = Money(x.Savings),
            Assets = Money(x.Assets), Debt = Money(x.Debt), Reserve = Money(x.Reserve), Next = Money(x.NextSavings)
        }).ToArray(), ("Monat", "Month"), ("Erfasst am", "Recorded"), ("Vermerk", "Notes"), ("Ist-Einnahmen", "Income"),
            ("Ist-Ausgaben", "Costs"), ("Gespart", "Saved"), ("Vermögen", "Assets"), ("Schulden", "Debt"),
            ("Rücklagen", "Reserve"), ("Sparen Folgemonat", "Next"));
    }

    private void SelectCloseMonth()
    {
        DateTime? selection = null;
        Edit("Abschlussmonat auswählen", form => form.Date("Ein Datum im Abschlussmonat", DateTime.Today),
            form =>
            {
                DateTime month = PaymentCalculationService.Month(form.RequiredDate("Ein Datum im Abschlussmonat"));
                if (month > DateTime.Today)
                    throw new FormatException("Ein zukünftiger Monat kann noch nicht abgeschlossen werden.");
                selection = month;
                return true;
            });
        if (selection.HasValue) EditMonthClose(selection.Value);
    }

    private void EditMonthClose(DateTime month)
    {
        const string planIncome = "Soll-Einnahmen", planCosts = "Soll-Ausgaben mit Raten", actualIncome = "Ist-Einnahmen",
            actualCosts = "Ist-Ausgaben mit Raten", saving = "Netto-Sparleistung ohne interne Transfers",
            assets = "Vermögen am Stichtag", debt = "Restschulden am Stichtag", reserve = "Notgroschen am Stichtag",
            next = "Sparbetrag für Folgemonat", notes = "Vermerk / Korrekturgrund";
        DateTime today = DateTime.Today;
        var last = WealthHistoryService.Latest(data.Wealth.Closures).FirstOrDefault(x => x.Month == month);
        DateTime cutoff = month.AddMonths(1).AddDays(-1);
        var position = WealthCalculationService.Position(data, cutoff < today ? cutoff : today);
        var context = WealthContext(today);
        var projection = FinancialForecastService.Build(data, today, 2, context.Debts);
        decimal remainingNext = Math.Max(0, projection[1].Surplus);
        Edit($"Monatsabschluss · {month:MMMM yyyy}", form =>
        {
            foreach (string step in WealthHistoryService.Checklist)
                form.Check(step, last?.Checklist.Contains(step) == true);
            Put(form, planIncome, last?.PlanIncome ?? projection[0].Income);
            Put(form, planCosts, last?.PlanCosts ?? projection[0].Outflow);
            Put(form, actualIncome, last?.ActualIncome ?? projection[0].Income);
            Put(form, actualCosts, last?.ActualCosts ?? projection[0].Outflow);
            Put(form, saving, last?.Savings ?? 0);
            Put(form, assets, last?.Assets ?? position.Assets);
            Put(form, debt, last?.Debt ?? position.Debt);
            Put(form, reserve, last?.Reserve ?? position.Reserve);
            Put(form, next, last?.NextSavings ?? remainingNext);
            form.Multiline(notes, last is null && month < PaymentCalculationService.Month(today)
                ? "Historischer Monat: Soll, Ist und damalige Restschuld bitte anhand der Unterlagen prüfen." : "");
        }, form =>
        {
            var checks = WealthHistoryService.Checklist.Where(form.Checked).ToArray();
            if (checks.Length != WealthHistoryService.Checklist.Count)
                throw new FormatException("Bitte alle Punkte der Checkliste prüfen und bestätigen.");
            decimal totalAssets = form.Amount(assets);
            decimal emergency = form.Amount(reserve);
            if (emergency > totalAssets)
                throw new FormatException("Der Notgroschen darf das erfasste Gesamtvermögen nicht überschreiten.");
            var record = new MonthClose(Guid.NewGuid(), month, DateTime.Now,
                last is null ? form.Value(notes) : form.Required(notes), checks,
                form.Amount(planIncome), form.Amount(planCosts), form.Amount(actualIncome), form.Amount(actualCosts),
                Signed(form, saving, -1_000_000_000, 1_000_000_000), totalAssets, form.Amount(debt), emergency, form.Amount(next));
            return ChangeWealth(w => w with { Closures = w.Closures.Append(record).ToArray() });
        });
        ShowMonthlyClose();
    }
}
