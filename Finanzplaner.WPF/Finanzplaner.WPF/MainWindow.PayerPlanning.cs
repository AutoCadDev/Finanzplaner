using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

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
    private sealed class PayerRow(PaymentAllocation item, Func<PaymentAllocation, Payer, bool> save,
        Action refresh) : INotifyPropertyChanged
    {
        public PaymentAllocation Item { get; private set; } = item;
        public string Expenses => Money(Item.Expenses);
        public string Planned => Money(Item.Planned);
        public string Booked => Money(Item.Booked);
        public string Total => Money(Item.Total);
        public string AccessibleName => $"Zahlt für {Item.Name}";

        public Payer SelectedPayer
        {
            get => Item.Payer;
            set
            {
                if (value == Item.Payer)
                    return;

                if (!save(Item, value))
                {
                    // Nach dem Bindungsupdate den zuletzt gespeicherten Wert wieder anzeigen.
                    Application.Current.Dispatcher.InvokeAsync(() => NotifySelection());
                    return;
                }

                Item = Item with { Payer = value };
                NotifySelection();
                refresh();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void NotifySelection() => PropertyChanged?.Invoke(this,
            new PropertyChangedEventArgs(nameof(SelectedPayer)));
    }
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

        var overview = new StackPanel();
        var assignments = new StackPanel();
        PageTabs(panel, ("Monatsüberblick", overview), ("Zuordnen", assignments));
        var cards = new StackPanel();
        overview.Children.Add(cards);
        var allocationChart = VisibleChartSection(overview, "Zahlungen nach Person und Konto");
        var breakdown = DetailSection(overview, "Monatssummen im Detail");
        var summaryTable = Table(breakdown, Array.Empty<PayerSummary>(), ("Zahlt", "Name"),
            ("Ausgaben", "Expenses"), ("Offene Raten und Tilgungen", "Planned"),
            ("Gebuchte Raten und Tilgungen", "Booked"), ("Gesamt", "Total"));

        var payers = PayerChoices.Skip(1).Append(PayerChoices[0]).ToArray();
        var rows = new List<PayerRow>();
        rows.AddRange(PaymentAllocationService.ForMonth(data, today, selected.Month, Projections())
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new PayerRow(x, SavePayer, RefreshSummary)));

        void RefreshSummary()
        {
            var allocations = rows.Select(x => x.Item).ToArray();
            var groups = allocations.ToLookup(x => x.Payer);
            cards.Children.Clear();
            Cards(cards, payers.Select(p => (p.Label, Money(groups[p.Value].Sum(x => x.Total)),
                p.Value == Payer.Unassigned ? Orange : Green)).ToArray());

            allocationChart.Children.Clear();
            if (allocations.Any(x => x.Total > 0))
            {
                allocationChart.Children.Add(FinanceChart(payers.Select(p => p.Label).ToArray(), "€",
                    StackedColumns("Ausgaben", payers.Select(p => groups[p.Value].Sum(x => x.Expenses)), ChartBlue),
                    StackedColumns("Offene Raten und Tilgungen", payers.Select(p => groups[p.Value].Sum(x => x.Planned)), ChartAmber),
                    StackedColumns("Gebuchte Raten und Tilgungen", payers.Select(p => groups[p.Value].Sum(x => x.Booked)), ChartTeal)));
            }
            else
                Caption(allocationChart, "Für diesen Monat sind keine Beträge geplant oder gebucht.");

            summaryTable.ItemsSource = payers.Select(p => Summarize(p.Label, groups[p.Value]))
                .Append(Summarize("Haushalt gesamt", allocations)).ToArray();
        }

        RefreshSummary();

        Caption(breakdown, "Gebuchte Raten werden der aktuellen Zuordnung der Verpflichtung zugerechnet.");
        Caption(assignments, "Wählt unter „Zahlt“, wer den Posten übernimmt. Die Auswahl wird direkt gespeichert. " +
            "Bei verknüpften Ausgaben erfolgt die Zuordnung über die Verpflichtung.");
        var table = Table(assignments, rows, ("Posten", "Item.Name"), ("Kategorie", "Item.Category"),
            ("Ausgaben", "Expenses"), ("Offen", "Planned"), ("Gebucht", "Booked"), ("Gesamt", "Total"));
        table.Columns.Insert(2, PayerColumn());
    }

    private static PayerSummary Summarize(string name, IEnumerable<PaymentAllocation> allocations) =>
        new(name, Money(allocations.Sum(x => x.Expenses)), Money(allocations.Sum(x => x.Planned)),
            Money(allocations.Sum(x => x.Booked)), Money(allocations.Sum(x => x.Total)));

    private static DataGridTemplateColumn PayerColumn()
    {
        var picker = new FrameworkElementFactory(typeof(ComboBox));
        picker.SetValue(ItemsControl.ItemsSourceProperty, PayerChoices);
        picker.SetValue(ItemsControl.DisplayMemberPathProperty, nameof(PayerChoice.Label));
        picker.SetValue(Selector.SelectedValuePathProperty, nameof(PayerChoice.Value));
        picker.SetValue(FrameworkElement.MinHeightProperty, 28d);
        picker.SetValue(Control.PaddingProperty, new Thickness(6, 2, 4, 2));
        picker.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(PayerRow.AccessibleName)));
        picker.SetBinding(Selector.SelectedValueProperty, new Binding(nameof(PayerRow.SelectedPayer))
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });

        return new DataGridTemplateColumn
        {
            Header = "Zahlt", Width = 190,
            CellTemplate = new DataTemplate { VisualTree = picker }
        };
    }

    private bool SavePayer(PaymentAllocation item, Payer payer) => Change(d =>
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
}
