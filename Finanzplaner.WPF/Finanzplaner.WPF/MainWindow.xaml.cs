using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Finanzplaner_Wpf;

public partial class MainWindow : Window
{
    internal static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    internal static readonly Brush Navy = new SolidColorBrush(Color.FromRgb(22, 50, 79));
    internal static readonly Brush Green = new SolidColorBrush(Color.FromRgb(46, 125, 50));
    internal static readonly Brush Red = new SolidColorBrush(Color.FromRgb(198, 40, 40));
    internal static readonly Brush Orange = new SolidColorBrush(Color.FromRgb(168, 85, 0));
    private readonly DataStorageService storage = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Finanzplaner", "finanzen.json"));
    private FinanceData data = new();
    private FileStream? storageLock;
    private bool recoveryRequired;
    private static readonly string[] IncomeNames =
    {
        "Gehalt Ben", "Gehalt Janett", "Kindergeld", "Unterhalt Lilly",
        "Kinderzuschlag", "Wohngeld", "Sonstige Einnahmen"
    };

    public MainWindow()
    {
        CultureInfo.CurrentCulture = German;
        CultureInfo.CurrentUICulture = German;
        InitializeComponent();
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("de-DE");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storage.Path)!);
            storageLock = new FileStream(storage.Path + ".lock", FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            data = storage.Load();
        }
        catch (Exception ex) when (StorageError(ex))
        {
            recoveryRequired = true;
            Loaded += (_, _) => Error(storageLock is null
                ? "Der Datenspeicher ist gesperrt oder nicht zugänglich. Prüfe, ob der Finanzplaner bereits geöffnet ist."
                : "Die Finanzdaten konnten nicht gelesen werden. Unter Einstellungen kannst du eine Sicherung wiederherstellen.");
        }

        Closed += (_, _) => storageLock?.Dispose();
        if (recoveryRequired)
            ShowSettings();
        else
            ShowDashboard();
    }

    private static bool StorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or
            InvalidOperationException or NullReferenceException or OverflowException;

    private bool Change(Action<FinanceData> edit)
    {
        if (recoveryRequired)
        {
            Error("Bitte stelle zuerst eine Sicherung unter Einstellungen wieder her.");
            return false;
        }

        var changed = new FinanceData
        {
            Version = data.Version,
            Income = new(data.Income),
            Categories = new(data.Categories),
            Expenses = new(data.Expenses),
            Obligations = new(data.Obligations),
            Payments = new(data.Payments),
            PlannedRepayments = new(data.PlannedRepayments),
            SavingsGoals = new(data.SavingsGoals),
            PortfolioSnapshots = new(data.PortfolioSnapshots),
            ForecastMonths = data.ForecastMonths
        };
        edit(changed);
        return Save(changed);
    }

    private bool Save(FinanceData changed)
    {
        try
        {
            storage.Save(changed, preserveBackup: recoveryRequired);
            data = changed;
            recoveryRequired = false;
            return true;
        }
        catch (Exception ex) when (StorageError(ex))
        {
            Error("Die Finanzdaten konnten nicht gespeichert werden. Prüfe den Speicherort und versuche es erneut.");
            return false;
        }
    }

    private void Error(string message) =>
        MessageBox.Show(this, message, "Finanzplaner", MessageBoxButton.OK, MessageBoxImage.Warning);

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, "Finanzplaner", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static string Money(decimal value) => value.ToString("C2", German);
    private static string Date(DateTime? value) => value?.ToString("d", German) ?? "–";

    private StackPanel OpenPage(string title, string? description = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 32, FontWeight = FontWeights.Bold, Foreground = Navy });
        if (description is not null)
            panel.Children.Add(new TextBlock
            {
                Text = description, Foreground = Brushes.DarkSlateGray, FontSize = 15,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 10)
            });

        InhaltsBereich.Children.Clear();
        InhaltsBereich.Children.Add(new ScrollViewer
        {
            Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        return panel;
    }

    private static WrapPanel Actions(Panel parent)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        parent.Children.Add(row);
        return row;
    }

    private static Button AddButton(Panel panel, string title, Action run, Brush? color = null)
    {
        var button = new Button
        {
            Content = title, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 6),
            Background = color ?? Navy, Foreground = Brushes.White
        };
        button.Click += (_, _) => run();
        panel.Children.Add(button);
        return button;
    }

    private static void Cards(Panel panel, params (string Title, string Value, Brush Color)[] values)
    {
        var row = Actions(panel);
        foreach (var value in values)
        {
            var card = new StackPanel();
            card.Children.Add(new TextBlock { Text = value.Title, Foreground = Brushes.DarkSlateGray });
            card.Children.Add(new TextBlock
            {
                Text = value.Value, FontSize = 22, FontWeight = FontWeights.Bold,
                Foreground = value.Color, TextWrapping = TextWrapping.Wrap
            });
            row.Children.Add(new Border
            {
                Background = Brushes.White, Width = 205, CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14), Margin = new Thickness(0, 0, 10, 10), Child = card
            });
        }
    }

    private static void Caption(Panel panel, string text) => panel.Children.Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6)
    });

    private static DataGrid Table(Panel panel, System.Collections.IEnumerable rows,
        params (string Title, string Property)[] columns)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single, ItemsSource = rows, MaxHeight = 440,
            HeadersVisibility = DataGridHeadersVisibility.Column, AlternatingRowBackground = Brushes.AliceBlue,
            Margin = new Thickness(0, 8, 0, 10)
        };
        foreach (var column in columns)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = column.Title, Binding = new System.Windows.Data.Binding(column.Property),
                MinWidth = 75
            });

        panel.Children.Add(grid);
        return grid;
    }

    private void DashboardButton_Click(object sender, RoutedEventArgs e) => Open(ShowDashboard);
    private void EinnahmenButton_Click(object sender, RoutedEventArgs e) => Open(ShowIncome);
    private void AusgabenButton_Click(object sender, RoutedEventArgs e) => Open(ShowExpenses);
    private void Obligations_Click(object sender, RoutedEventArgs e) => Open(() => ShowObligations());
    private void Forecast_Click(object sender, RoutedEventArgs e) => Open(ShowForecast);
    private void Savings_Click(object sender, RoutedEventArgs e) => Open(ShowSavings);
    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();

    private void Open(Action show)
    {
        if (recoveryRequired)
            ShowSettings();
        else
            show();
    }

    private void ShowIncome()
    {
        var panel = OpenPage("Einnahmen", "Trage hier deine monatlichen Einnahmen ein.");
        var form = new FinanceForm(panel);
        var names = IncomeNames.Union(data.Income.Keys).ToArray();
        foreach (string name in names)
            form.Text(name, data.Income.GetValueOrDefault(name).ToString("N2"), 300);

        AddButton(Actions(panel), "Einnahmen speichern", () =>
        {
            try
            {
                var income = names.ToDictionary(x => x, x => form.Amount(x));
                if (Change(d => d.Income = income))
                    MessageBox.Show(this, $"Gesamteinnahmen  {Money(income.Values.Sum())}", "Einnahmen gespeichert");
            }
            catch (FormatException ex) { Error(ex.Message); }
        }, Green);
    }

    private void ShowSettings()
    {
        var panel = OpenPage("Einstellungen");
        if (recoveryRequired)
            Caption(panel, "Der Datenspeicher konnte nicht geöffnet werden. Prüfe die Meldung oder stelle eine Sicherung wieder her.");
        Caption(panel, storage.Path);
        var buttons = Actions(panel);
        if (!recoveryRequired)
            AddButton(buttons, "Sicherung exportieren", () =>
            {
                var dialog = new SaveFileDialog { Filter = "JSON-Sicherung (*.json)|*.json", FileName = "Finanzplaner-Sicherung.json" };
                if (dialog.ShowDialog(this) != true)
                    return;
                try { storage.Export(dialog.FileName, data); }
                catch (InvalidOperationException ex) { Error(ex.Message); }
                catch (Exception ex) when (StorageError(ex)) { Error("Die Sicherung konnte nicht geschrieben werden."); }
            });
        if (storageLock is null)
            return;

        AddButton(buttons, "Sicherung wiederherstellen", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Finanzplaner-Dateien (*.json;*.bak)|*.json;*.bak|Alle Dateien|*.*" };
            if (dialog.ShowDialog(this) == true)
                Restore(dialog.FileName);
        });
        if (File.Exists(storage.BackupPath))
            AddButton(buttons, "Letzte lokale Sicherung wiederherstellen", () => Restore(storage.BackupPath));
    }

    private void Restore(string source)
    {
        try
        {
            FinanceData restored = storage.Read(source);
            if (!Confirm("Möchtest du den aktuellen Datenstand durch diese Sicherung ersetzen?"))
                return;
            if (Save(restored))
                ShowDashboard();
        }
        catch (Exception ex) when (StorageError(ex))
        {
            Error("Die Sicherung konnte nicht gelesen werden oder enthält ungültige Finanzdaten.");
        }
    }
}
