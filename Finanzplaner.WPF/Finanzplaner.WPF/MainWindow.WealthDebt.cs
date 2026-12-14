using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private DebtDetails DebtInfo(PaymentObligation obligation) =>
        data.Wealth.Debts.FirstOrDefault(x => x.ObligationId == obligation.Id) ??
        new(obligation.Id, null, 0, null, 10, true);

    private void ShowDebtStrategy()
    {
        var panel = OpenPage("Schuldenstrategie",
            "Schätzung ab heute mit monatlicher Verzinsung, erfassten zukünftigen Gebühren und maximal 50 Jahren Laufzeit.");
        var items = data.Obligations.Select(x =>
        {
            var details = DebtInfo(x);
            return new
            {
                Item = x, Balance = Money(PaymentCalculationService.Remaining(data, x)),
                Rate = details.AnnualRate.HasValue ? $"{details.AnnualRate:N2} %" : "Unbekannt",
                Fees = Money(details.Fees), Court = Date(details.CourtDeadline), details.Priority,
                Extra = details.AllowExtra ? "Möglich" : "Ausgeschlossen"
            };
        }).ToArray();
        var actions = Actions(panel);
        AddButton(actions, "Zur Gläubigerübersicht", () => ShowObligations());
        var table = Table(panel, items, ("Gläubiger", "Item.CreditorName"), ("Restforderung", "Balance"),
            ("Zins / Jahr", "Rate"), ("Künftige Gebühren", "Fees"), ("Gerichtliche Frist", "Court"),
            ("Priorität", "Priority"), ("Sondertilgung", "Extra"));
        AddButton(actions, "Konditionen und Fristen", () =>
        {
            int index = table.SelectedIndex;
            if (index < 0 || table.SelectedItem is null)
            {
                Error("Bitte eine Verpflichtung auswählen.");
                return;
            }
            // Die DataGrid-Sortierung verändert die Reihenfolge der angezeigten Zeilen.
            var selected = items.First(x => ReferenceEquals(x, table.SelectedItem));
            EditDebtInfo(selected.Item);
        });
        SectionTitle(panel, "Zusätzliche Tilgung simulieren");
        Caption(panel, "Verbindliche Raten und fällige Ausgaben werden zuerst berücksichtigt. Bei offenen kritischen Fristen oder Rückständen wird im aktuellen Monat kein Zusatzbetrag eingeplant.");
        var form = new FinanceForm(panel);
        form.Choice("Strategie", Enum.GetValues<DebtStrategy>(), DebtStrategy.Schneeball);
        form.Text("Zusätzlich pro Monat (€)", "0", 220);
        var results = new StackPanel();
        AddButton(Actions(panel), "Strategien vergleichen", () =>
        {
            try
            {
                decimal extra = form.Amount("Zusätzlich pro Monat (€)");
                var strategy = form.Selected<DebtStrategy>("Strategie");
                var baseline = DebtSimulationService.Simulate(data, DateTime.Today, strategy, 0);
                var models = new[] { (Label: "Ohne Zusatztilgung", Model: baseline) }.Concat(
                    new[] { strategy }.Concat(Enum.GetValues<DebtStrategy>().Where(x => x != strategy))
                        .Select(method => (Label: method.ToString(), Model: DebtSimulationService.Simulate(data, DateTime.Today, method, extra)))).ToArray();
                results.Children.Clear();
                var selectedModel = models[1].Model;
                int horizon = Math.Max(baseline.Months.Count, selectedModel.Months.Count);
                if (horizon > 0)
                {
                    int interval = horizon > 120 ? 12 : horizon > 36 ? 3 : 1;
                    var indices = Enumerable.Range(0, horizon).Where(i => i % interval == 0 || i == horizon - 1).ToArray();
                    var start = PaymentCalculationService.Month(DateTime.Today);
                    static decimal BalanceAt(DebtSimulation model, int index) =>
                        index < model.Months.Count ? model.Months[index].Debt : model.Remaining;
                    AddVisibleChart(results, "Restschuld mit und ohne Zusatztilgung",
                        indices.Select(i => start.AddMonths(i).ToString("MM/yy")).ToArray(),
                        Line("Ohne Zusatztilgung", indices.Select(i => BalanceAt(baseline, i)), ChartRed),
                        Line($"Mit Zusatztilgung · {strategy}", indices.Select(i => BalanceAt(selectedModel, i)), ChartTeal));
                }
                Table(results, models.Select(x => new
                {
                    x.Label, End = x.Model.End?.ToString("MMMM yyyy") ?? "Offen",
                    Duration = x.Model.End.HasValue ? $"{x.Model.Months.Count} Mon." : "Offen",
                    Cost = Money(x.Model.Interest), Fees = Money(x.Model.Fees),
                    Debt = Money(x.Model.Remaining), Released = Money(x.Model.ReleasedMonthly)
                }).ToArray(), ("Strategie", "Label"), ("Entschuldung", "End"), ("Laufzeit", "Duration"),
                    ("Zinskosten", "Cost"), ("Gebühren", "Fees"), ("Restschuld", "Debt"),
                    ("Frei werdende Monatsraten", "Released"));
                if (baseline.MissingRates)
                    Caption(results, "Zinssätze fehlen. Für diese Forderungen rechnet die Schätzung mit 0 %.");
            }
            catch (FormatException ex) { Error(ex.Message); }
        }, Green);
        panel.Children.Add(results);
    }

    private void EditDebtInfo(PaymentObligation item)
    {
        var details = DebtInfo(item);
        Edit($"Konditionen · {item.CreditorName}", form =>
        {
            form.Text("Zins pro Jahr (%)", details.AnnualRate?.ToString("0.##"));
            Put(form, "Noch nicht enthaltene künftige Gebühren", details.Fees);
            form.Date("Gerichtliche Frist", details.CourtDeadline);
            Put(form, "Priorität (1 = zuerst)", details.Priority);
            form.Check("Zusätzliche Tilgung möglich", details.AllowExtra);
        }, form =>
        {
            var changed = new DebtDetails(item.Id, string.IsNullOrEmpty(form.Value("Zins pro Jahr (%)")) ?
                null : Signed(form, "Zins pro Jahr (%)", 0), form.Amount("Noch nicht enthaltene künftige Gebühren"),
                form.OptionalDate("Gerichtliche Frist"), Whole(form, "Priorität (1 = zuerst)", 1, 999),
                form.Checked("Zusätzliche Tilgung möglich"));
            return ChangeWealth(w => w with { Debts = Replace(w.Debts, x => x.ObligationId == item.Id, changed) });
        });
        ShowDebtStrategy();
    }
}
