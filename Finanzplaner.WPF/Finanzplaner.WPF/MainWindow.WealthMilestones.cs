using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record MilestoneRow(WealthMilestone Item, string Target, string Missing, string Estimate,
        string Actual, string Status, string ProgressLabel, double Progress, bool Reached);

    private void Milestones_Click(object sender, RoutedEventArgs e) => Open(ShowMilestones);

    private void ShowMilestones()
    {
        var panel = OpenPage("Vermögensmeilensteine", "Fortschritt und Schätztermine für Rücklagen, Schuldenfreiheit und Nettovermögen.");
        DateTime today = DateTime.Today;
        var context = WealthContext(today);
        var open = context.Debts.Where(x => PaymentCalculationService.Remaining(data, x.Obligation) > 0).ToArray();
        DateTime? end = open.Length == 0 ? today : open.All(x => x.EndDate.HasValue) ? open.Max(x => x.EndDate) : null;
        decimal reserveMonthly = data.Wealth.Accounts.Where(x => x.Active && x.EmergencyReserve &&
            WealthCalculationService.Liquid(x)).Sum(x => x.MonthlyDeposit);
        var input = data.Wealth.Strategy;
        int duration = input?.Months ?? 120;
        var debts = FinancialForecastService.Build(data, today, duration, context.Debts);
        var growth = CompoundGrowthService.Project(input is null
            ? new(context.Position.Assets, data.Wealth.Accounts.Where(x => x.Active).Sum(x => x.MonthlyDeposit),
                0, duration, 0, 0, 0, false)
            : input with { Capital = context.Position.Assets },
            input is null ? 0 : data.Wealth.Scenarios.Medium, debts, context.Position.Debt);
        bool overdue = context.Debts.Any(x => x.Rates.Any(r => r.Date < today.Date));
        decimal originalDebt = data.Obligations.Sum(x => x.OriginalAmount);
        var rows = data.Wealth.Milestones.Select(x =>
        {
            var progress = WealthMilestoneService.Evaluate(x, context.Position, overdue, today, end, reserveMonthly, growth);
            decimal value = x.Kind == MilestoneKind.Schuldenfreiheit && originalDebt > 0
                ? Math.Clamp(100 * (1 - context.Position.Debt / originalDebt), 0, 100) : progress.Progress;
            return new MilestoneRow(x, x.Target > 0 ? Money(x.Target) : "–",
                progress.Missing.HasValue ? Money(progress.Missing.Value) : "–", Date(progress.Estimate),
                Date(x.AchievedOn), progress.Reached ? "Erreicht" : x.AchievedOn.HasValue ? "Erneut offen" : "In Planung",
                $"{value:N1} %", (double)value, progress.Reached);
        }).ToArray();
        var actions = Actions(panel);
        var table = Table(panel, rows, ("Meilenstein", "Item.Name"), ("Ziel", "Target"), ("Fehlt", "Missing"),
            ("Prognose", "Estimate"), ("Tatsächlich erreicht", "Actual"), ("Status", "Status"), ("Fortschritt", "ProgressLabel"));
        var progressBar = new FrameworkElementFactory(typeof(ProgressBar));
        progressBar.SetValue(FrameworkElement.HeightProperty, 14d);
        progressBar.SetValue(Control.ForegroundProperty, Green);
        progressBar.SetBinding(ProgressBar.ValueProperty, new Binding("Progress") { Mode = BindingMode.OneWay });
        table.Columns.Add(new DataGridTemplateColumn
        {
            Header = "Fortschritt", MinWidth = 105, CellTemplate = new DataTemplate { VisualTree = progressBar }
        });
        AddButton(actions, "+ Meilenstein", () => EditMilestone(null), Green);
        AddButton(actions, "Bearbeiten", () =>
        {
            if (table.SelectedItem is MilestoneRow row) EditMilestone(row.Item);
            else Error("Bitte einen Meilenstein auswählen.");
        });
        AddButton(actions, "Erreichung festhalten", () =>
        {
            if (table.SelectedItem is not MilestoneRow { Reached: true } row)
            {
                Error("Bitte einen erreichten Meilenstein auswählen.");
                return;
            }
            var changed = row.Item with { AchievedOn = row.Item.AchievedOn ?? today };
            if (ChangeWealth(w => w with { Milestones = Replace(w.Milestones, x => x.Id == changed.Id, changed) }))
                ShowMilestones();
        });
        Caption(panel, "Das tatsächliche Erreichungsdatum lässt sich bestätigen oder beim Bearbeiten nachtragen. " +
            "Die Schätzung verwendet den aktuellen Tilgungsplan und gegebenenfalls das gespeicherte mittlere Vermögensszenario.");
    }

    private void EditMilestone(WealthMilestone? original)
    {
        var item = original ?? new WealthMilestone(Guid.NewGuid(), "", MilestoneKind.Nettovermögen, 0, null);
        Edit("Meilenstein bearbeiten", form =>
        {
            form.Text("Bezeichnung", item.Name);
            form.Choice("Messgröße", Enum.GetValues<MilestoneKind>(), item.Kind);
            Put(form, "Zielbetrag (bei Rücklagen oder Nettovermögen)", item.Target);
            form.Date("Tatsächlich erreicht am", item.AchievedOn);
        }, form =>
        {
            var kind = form.Selected<MilestoneKind>("Messgröße");
            var date = form.OptionalDate("Tatsächlich erreicht am");
            if (date > DateTime.Today) throw new FormatException("Das tatsächliche Erreichungsdatum darf nicht in der Zukunft liegen.");
            var changed = new WealthMilestone(item.Id, form.Required("Bezeichnung"), kind,
                kind is MilestoneKind.Rücklagen or MilestoneKind.Nettovermögen
                    ? form.Amount("Zielbetrag (bei Rücklagen oder Nettovermögen)", positive: true) : 0, date);
            return ChangeWealth(w => w with { Milestones = Replace(w.Milestones, x => x.Id == changed.Id, changed) });
        });
        ShowMilestones();
    }
}
