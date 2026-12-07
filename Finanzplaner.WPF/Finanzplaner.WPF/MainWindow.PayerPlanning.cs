using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private const string PayerField = "Wer zahlt?";

    private sealed record PayerChoice(Payer Value, string Label);
    private static readonly PayerChoice[] PayerChoices =
    {
        new(Payer.Unassigned, "Nicht zugeordnet"),
        new(Payer.Ben, "Ben"),
        new(Payer.Janett, "Janett"),
        new(Payer.JointAccount, "Gemeinsames Konto")
    };

    private sealed record MonthChoice(DateTime Month, string Label);
    private sealed record PayerRow(PaymentAllocation Item, string PayerName, string Expenses,
        string Planned, string Booked, string Total);
    private sealed record PayerSummary(string Name, string Expenses, string Planned, string Booked, string Total);

    private static string PayerName(Payer payer) => PayerChoices.First(x => x.Value == payer).Label;

    private static void AddPayerChoice(FinanceForm form, Payer payer) =>
        form.Choice(PayerField, PayerChoices, PayerChoices.First(x => x.Value == payer),
            displayMember: nameof(PayerChoice.Label));

    private static Payer ReadPayer(FinanceForm form) => form.Selected<PayerChoice>(PayerField).Value;

    private void PayerPlanning_Click(object sender, RoutedEventArgs e) => Open(() => ShowPayerPlanning());

    private void ShowPayerPlanning(DateTime? selectedMonth = null)
    {
        var panel = OpenPage("Wer zahlt was?",
            "Ordnet Ausgaben und Raten zu und seht, was im gewählten Monat auf jede Person und das gemeinsame Konto entfällt.");
        DateTime today = DateTime.Today;
        DateTime current = PaymentCalculationService.Month(today);
        var months = Enumerable.Range(0, 60).Select(offset => current.AddMonths(offset))
            .Select(month => new MonthChoice(month, month.ToString("MMMM yyyy", German))).ToArray();
        var selected = months.FirstOrDefault(x => x.Month == selectedMonth) ?? months[0];
        var picker = new ComboBox
        {
            ItemsSource = months, SelectedItem = selected, DisplayMemberPath = nameof(MonthChoice.Label),
            Width = 165
        };
        var controls = Actions(panel);
        controls.Children.Add(new Label { Content = "Planungsmonat", Target = picker, VerticalAlignment = VerticalAlignment.Center });
        controls.Children.Add(picker);
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is MonthChoice month)
                ShowPayerPlanning(month.Month);
        };

        var allocations = PaymentAllocationService.ForMonth(data, today, selected.Month, Projections()).ToArray();
        var groups = allocations.ToLookup(x => x.Payer);
        var payers = PayerChoices.Skip(1).Append(PayerChoices[0]).ToArray();
        Cards(panel, payers.Select(p => (p.Label, Money(groups[p.Value].Sum(x => x.Total)),
            p.Value == Payer.Unassigned ? Orange : Green)).ToArray());

        SectionTitle(panel, "Zahlungsplanung im gewählten Monat");
        var summaries = payers.Select(p =>
        {
            var group = groups[p.Value];
            return new PayerSummary(p.Label, Money(group.Sum(x => x.Expenses)), Money(group.Sum(x => x.Planned)),
                Money(group.Sum(x => x.Booked)), Money(group.Sum(x => x.Total)));
        }).Append(new PayerSummary("Haushalt gesamt", Money(allocations.Sum(x => x.Expenses)),
            Money(allocations.Sum(x => x.Planned)), Money(allocations.Sum(x => x.Booked)),
            Money(allocations.Sum(x => x.Total)))).ToArray();
        Table(panel, summaries, ("Zahlt", "Name"), ("Ausgaben", "Expenses"), ("Offene Raten und Tilgungen", "Planned"),
            ("Gebuchte Raten und Tilgungen", "Booked"), ("Gesamt", "Total"));

        SectionTitle(panel, "Ausgaben und Verpflichtungen zuordnen");
        Caption(panel, "Gebuchte Raten werden der aktuellen Zuordnung der Verpflichtung zugerechnet. " +
            "Verknüpfte Ausgaben erscheinen über ihre Verpflichtung.");
        var actions = Actions(panel);
        var rows = allocations.OrderBy(x => x.Payer).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new PayerRow(x, PayerName(x.Payer), Money(x.Expenses), Money(x.Planned),
                Money(x.Booked), Money(x.Total))).ToArray();
        var table = Table(panel, rows, ("Posten", "Item.Name"), ("Kategorie", "Item.Category"), ("Zahlt", "PayerName"),
            ("Ausgaben", "Expenses"), ("Offen", "Planned"), ("Gebucht", "Booked"), ("Gesamt", "Total"));

        AddButton(actions, "Zahlenden ändern", () =>
        {
            if (table.SelectedItem is PayerRow row)
                EditPayer(row.Item, selected.Month);
            else
                Error("Bitte wähle eine Ausgabe oder Verpflichtung aus.");
        }, Green);
    }

    private void EditPayer(PaymentAllocation item, DateTime month)
    {
        Edit($"Zuordnung · {item.Name}", form => AddPayerChoice(form, item.Payer),
            form =>
            {
                var payer = ReadPayer(form);
                return Change(d =>
                {
                    if (item.Kind == PaymentAllocationKind.Expense)
                    {
                        int index = d.Expenses.FindIndex(x => x.Id == item.Id);
                        d.Expenses[index] = d.Expenses[index] with { Payer = payer };
                    }
                    else
                    {
                        int index = d.Obligations.FindIndex(x => x.Id == item.Id);
                        d.Obligations[index] = d.Obligations[index] with { Payer = payer, UpdatedAt = DateTime.Now };
                    }
                });
            });
        ShowPayerPlanning(month);
    }
}
