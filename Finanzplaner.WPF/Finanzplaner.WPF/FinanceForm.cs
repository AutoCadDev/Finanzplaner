using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

internal sealed class FinanceForm(Panel panel, bool groupFields = false)
{
    private readonly Dictionary<string, Control> fields = new();
    private readonly HashSet<string> invalidDates = new();

    private void Add(string name, Control control)
    {
        fields.Add(name, control);
        var label = new Label { Content = name, Target = control, Padding = new Thickness(0, 4, 0, 5), FontWeight = FontWeights.Medium };
        Panel fieldPanel = panel;
        if (groupFields && panel is Grid grid)
        {
            label.Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap };
            int index = grid.Children.Count;
            if (index % 2 == 0)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            fieldPanel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetRow(fieldPanel, index / 2);
            Grid.SetColumn(fieldPanel, index % 2);
            grid.Children.Add(fieldPanel);
        }
        fieldPanel.Children.Add(label);
        control.MinHeight = Math.Max(38, control.MinHeight);
        control.Margin = new Thickness(0, 0, 0, 10);
        fieldPanel.Children.Add(control);
    }

    public void Text(string name, string? value = "", double width = double.NaN) =>
        Add(name, new TextBox { Text = value ?? "", Width = width,
            HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left });

    public void Multiline(string name, string? value = "") =>
        Add(name, new TextBox { Text = value ?? "", AcceptsReturn = true, MinLines = 3,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

    public void Date(string name, DateTime? value)
    {
        var picker = new DatePicker { SelectedDate = value };
        // Der DatePicker stellt nach ungültiger Tastatureingabe den alten Wert wieder her.
        // Die Fehlermeldung bleibt bis zur nächsten Eingabe oder Kalenderwahl erhalten.
        picker.DateValidationError += (_, _) => invalidDates.Add(name);
        picker.SelectedDateChanged += (_, _) => invalidDates.Remove(name);
        picker.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Tab && e.Key != System.Windows.Input.Key.Enter)
                invalidDates.Remove(name);
        };
        Add(name, picker);
    }

    public void Choice<T>(string name, IEnumerable<T> choices, T selected, bool editable = false,
        string? displayMember = null)
    {
        var control = new ComboBox { ItemsSource = choices, IsEditable = editable, SelectedItem = selected };
        if (displayMember is not null)
            control.DisplayMemberPath = displayMember;
        if (editable)
            control.Text = selected?.ToString() ?? "";
        Add(name, control);
    }

    public void Check(string name, bool value) => Add(name, new CheckBox { IsChecked = value });

    public string Value(string name) => fields[name] switch
    {
        TextBox input => input.Text.Trim(),
        ComboBox input => input.Text.Trim(),
        _ => ""
    };

    public string Required(string name) => Value(name) is { Length: > 0 } value ? value :
        throw new FormatException($"Bitte gib einen Wert für „{name}“ ein.");

    public decimal Amount(string name, bool positive = false)
    {
        const NumberStyles format = NumberStyles.AllowDecimalPoint;
        string input = Value(name);
        // Gruppierung nur im deutschen Format akzeptieren, damit 12.50 nicht 1250 ergibt.
        if (System.Text.RegularExpressions.Regex.IsMatch(input, @"^(?:[0-9]+|[0-9]{1,3}(?:\.[0-9]{3})+)(?:,[0-9]{1,2})?$") &&
            decimal.TryParse(input.Replace(".", ""), format, MainWindow.German, out decimal amount) &&
            (!positive || amount > 0))
            return amount;

        throw new FormatException($"„{name}“ erwartet einen {(positive ? "positiven" : "nicht negativen")} Eurobetrag, z. B. 1.234,56.");
    }

    public DateTime? OptionalDate(string name)
    {
        string input = ((DatePicker)fields[name]).Text.Trim();
        if (!invalidDates.Contains(name))
        {
            if (input.Length == 0)
                return null;
            if (DateTime.TryParse(input, MainWindow.German, DateTimeStyles.None, out var date) &&
                date.Year is >= 1900 and <= 9900)
                return date.Date;
        }
        throw new FormatException($"Bitte gib für „{name}“ ein gültiges Datum ein, z. B. 31.01.2027.");
    }

    public DateTime RequiredDate(string name) => OptionalDate(name) ??
        throw new FormatException($"Bitte gib für „{name}“ ein Datum ein.");

    public T Selected<T>(string name) => ((ComboBox)fields[name]).SelectedItem is T item ? item :
        throw new FormatException($"Bitte wähle einen Wert für „{name}“ aus.");

    public bool Checked(string name) => ((CheckBox)fields[name]).IsChecked == true;
}
