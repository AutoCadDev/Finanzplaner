using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record ExpenseRow(Expense Item, string Amount, string Monthly, string Date, string State, string PayerName);

    private void Edit(string title, Action<FinanceForm> fields, Func<FinanceForm, bool> save)
    {
        var window = new Window
        {
            Owner = this, Title = title, Width = 530, MaxHeight = Math.Min(ActualHeight, 820),
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background, Foreground = Foreground, Language = Language, ShowInTaskbar = false,
            FontFamily = FontFamily, FontSize = FontSize, UseLayoutRounding = true
        };
        var layout = new DockPanel();
        window.Content = layout;
        var heading = new TextBlock
        {
            Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(22, 16, 22, 12),
            TextWrapping = TextWrapping.Wrap, Foreground = Navy
        };
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);
        var footer = new StackPanel { Margin = new Thickness(22, 0, 22, 6) };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        var feedback = new TextBlock { Foreground = Red, TextWrapping = TextWrapping.Wrap };
        footer.Children.Add(feedback);
        var actions = Actions(footer);
        var body = new StackPanel { Margin = new Thickness(22, 0, 22, 4) };
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var form = new FinanceForm(body);
        fields(form);
        AddButton(actions, "Speichern", () =>
        {
            try
            {
                if (save(form))
                    window.DialogResult = true;
            }
            catch (FormatException ex) { feedback.Text = ex.Message; }
        }, Green).IsDefault = true;
        AddButton(actions, "Abbrechen", () => window.Close()).IsCancel = true;
        window.ShowDialog();
    }

    private void ShowExpenses() => ShowExpenses(false);

    private void ShowExpenses(bool showEntries)
    {
        DateTime today = DateTime.Today;
        var panel = OpenPage("Ausgaben", today.ToString("MMMM yyyy"));
        var due = data.Expenses.Where(x => FinancialForecastService.DueIn(x, today)).ToArray();
        decimal total = due.Sum(x => x.Amount);
        var focus = FocusCard(panel, "Fällige Ausgaben", Money(total), ThemeBrush("AccentBrush"));
        AddButton(Actions(focus), "+ Ausgabe hinzufügen", () => EditExpense(null), Green);

        var overview = new StackPanel();
        var entries = new StackPanel();
        PageTabs(panel, ("Überblick", overview), ("Ausgabenliste", entries)).SelectedIndex = showEntries ? 1 : 0;
        var categories = due.Where(x => x.Amount > 0).GroupBy(x => x.Category)
            .Select(g => (Name: g.Key, Amount: g.Sum(x => x.Amount))).OrderByDescending(x => x.Amount).ToArray();
        var chart = VisibleChartSection(overview, "Wofür ihr diesen Monat Geld ausgebt");
        if (categories.Length == 0)
            Caption(chart, "Für diesen Monat sind noch keine Ausgaben fällig.");
        else
        {
            var top = categories.Take(5).ToList();
            if (categories.Length > 5)
                top.Add(("Weitere Kategorien", categories.Skip(5).Sum(x => x.Amount)));

            chart.Children.Add(FinanceChart(top.Select(x => x.Name).ToArray(), "€",
                Columns("Fällige Ausgaben", top.Select(x => x.Amount), ChartAmber)));
        }

        Caption(overview, $"Monatsdurchschnitt · {Money(data.Expenses.Sum(FinancialForecastService.MonthlyAverage))}");
        Caption(entries, "Mit Verpflichtungen verknüpfte Raten laufen über die Zahlungsverpflichtungen.");
        var buttons = Actions(entries);
        var rows = data.Expenses.Select(x => new ExpenseRow(x, Money(x.Amount),
            Money(FinancialForecastService.MonthlyAverage(x)), Date(x.NextDueDate),
            x.LinkedObligationId is Guid id ? "Verknüpft · " + data.Obligations.First(o => o.Id == id).CreditorName :
                x.IsActive ? "Aktiv" : "Deaktiviert",
            PayerName(x.LinkedObligationId is Guid linked ? data.Obligations.First(o => o.Id == linked).Payer : x.Payer))).ToArray();
        var table = Table(entries, rows, ("Bezeichnung", "Item.Name"), ("Kategorie", "Item.Category"),
            ("Betrag", "Amount"), ("Intervall", "Item.Interval"), ("Fälligkeit ab", "Date"),
            ("Ø monatlich", "Monthly"), ("Zahlt", "PayerName"), ("Status", "State"));

        void WithSelection(Action<Expense> action)
        {
            if (table.SelectedItem is ExpenseRow row)
                action(row.Item);
            else
                Error("Bitte wähle eine Ausgabe aus.");
        }

        AddButton(buttons, "Bearbeiten", () => WithSelection(EditExpense));
        AddButton(buttons, "Aktivieren / deaktivieren", () => WithSelection(item =>
        {
            if (Change(d => d.Expenses[d.Expenses.IndexOf(item)] = item with { IsActive = !item.IsActive }))
                ShowExpenses(true);
        }));
        AddButton(buttons, "Verpflichtung zuordnen", () => WithSelection(LinkExpense));
        AddButton(buttons, "Löschen", () => WithSelection(item =>
        {
            if (Confirm($"Ausgabe „{item.Name}“ löschen?") && Change(d => d.Expenses.Remove(item)))
                ShowExpenses(true);
        }), Red);
        table.MouseDoubleClick += (_, _) =>
        {
            if (table.SelectedItem is ExpenseRow row)
                EditExpense(row.Item);
        };
    }

    private void EditExpense(Expense? original)
    {
        const string name = "Bezeichnung", category = "Kategorie", amount = "Betrag",
            interval = "Zahlungsintervall", date = "Nächste Fälligkeit / Beginn", active = "Aktiv", notes = "Notizen";
        var item = original ?? new Expense(Guid.NewGuid(), "", "Sonstiges", 0,
            PaymentInterval.Monatlich, DateTime.Today, true, "");
        Edit(original is null ? "Ausgabe hinzufügen" : "Ausgabe bearbeiten", form =>
        {
            form.Text(name, item.Name);
            form.Choice(category, data.Categories, item.Category, editable: true);
            form.Text(amount, item.Amount.ToString("N2"));
            form.Choice(interval, Enum.GetValues<PaymentInterval>(), item.Interval);
            form.Date(date, item.NextDueDate);
            form.Check(active, item.IsActive);
            if (item.LinkedObligationId is null)
                AddPayerChoice(form, item.Payer);
            form.Text(notes, item.Notes);
        }, form =>
        {
            var changed = item with
            {
                Name = form.Required(name), Category = form.Required(category), Amount = form.Amount(amount),
                Interval = form.Selected<PaymentInterval>(interval), NextDueDate = form.RequiredDate(date),
                IsActive = form.Checked(active), Notes = form.Value(notes),
                Payer = item.LinkedObligationId is null ? ReadPayer(form) : item.Payer
            };
            return Change(d =>
            {
                if (!d.Categories.Contains(changed.Category, StringComparer.CurrentCultureIgnoreCase))
                    d.Categories.Add(changed.Category);
                else
                    changed = changed with { Category = d.Categories.First(x =>
                        StringComparer.CurrentCultureIgnoreCase.Equals(x, changed.Category)) };

                if (original is null)
                    d.Expenses.Add(changed);
                else
                    d.Expenses[d.Expenses.IndexOf(original)] = changed;
            });
        });
        ShowExpenses(true);
    }

    private sealed record LinkChoice(Guid? Id, string Title);

    private void LinkExpense(Expense expense)
    {
        const string field = "Zahlungsverpflichtung";
        var options = new[] { new LinkChoice(null, "Keine Zuordnung") }.Concat(data.Obligations.Select(x =>
            new LinkChoice(x.Id, $"{x.CreditorName} · {x.ReferenceNumber} · {Money(x.MonthlyInstallment)}"))).ToArray();
        Edit("Ausgabe zuordnen", form => form.Choice(field, options,
            options.First(x => x.Id == expense.LinkedObligationId), displayMember: nameof(LinkChoice.Title)), form =>
        {
            var selected = form.Selected<LinkChoice>(field);
            return Change(d => d.Expenses[d.Expenses.IndexOf(expense)] = expense with { LinkedObligationId = selected.Id });
        });
        ShowExpenses(true);
    }
}
