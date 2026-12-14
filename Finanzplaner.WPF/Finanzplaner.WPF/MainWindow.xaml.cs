using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace Finanzplaner_Wpf;

public partial class MainWindow : Window
{
    internal static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static Brush ThemeBrush(string key) => (Brush)Application.Current.FindResource(key);
    internal static Brush Navy => ThemeBrush("InkBrush");
    internal static readonly Brush Green = new SolidColorBrush(Color.FromRgb(132, 212, 171));
    private static Brush Muted => ThemeBrush("MutedBrush");
    private static readonly Brush Red = new SolidColorBrush(Color.FromRgb(243, 145, 147));
    private static readonly Brush Orange = new SolidColorBrush(Color.FromRgb(237, 187, 105));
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
        ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or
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
            Wealth = data.Wealth,
            ForecastMonths = data.ForecastMonths
        };
        edit(changed);
        return Save(changed);
    }

    private bool Save(FinanceData changed)
    {
        try
        {
            WealthDataValidation.Validate(changed);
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
        var navigation = MainNavigation.Children.OfType<RadioButton>()
            .FirstOrDefault(button => Equals(button.Content, title));
        if (navigation is not null)
            navigation.IsChecked = true;

        var header = new StackPanel();
        header.Children.Add(new TextBlock
        {
            Text = title, FontSize = 27, FontWeight = FontWeights.SemiBold,
            Foreground = Navy, TextWrapping = TextWrapping.Wrap
        });
        if (description is not null)
            Caption(header, description);

        var layout = new DockPanel();
        var headerCard = new Border
        {
            Background = ThemeBrush("SurfaceBrush"), BorderBrush = ThemeBrush("StrokeBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 14, 24, 10), Child = header
        };
        DockPanel.SetDock(headerCard, Dock.Top);
        layout.Children.Add(headerCard);
        var panel = new StackPanel { Margin = new Thickness(24, 14, 24, 22) };
        layout.Children.Add(new ScrollViewer
        {
            Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        InhaltsBereich.Children.Clear();
        InhaltsBereich.Children.Add(layout);
        return panel;
    }

    private static WrapPanel Actions(Panel parent)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
        parent.Children.Add(row);
        return row;
    }

    private static Button AddButton(Panel panel, string title, Action run, Brush? color = null)
    {
        var button = new Button { Content = title, Margin = new Thickness(0, 0, 8, 7) };
        if (color == Red)
        {
            button.Foreground = Red;
            button.Background = new SolidColorBrush(Color.FromRgb(53, 31, 35));
            button.BorderBrush = new SolidColorBrush(Color.FromRgb(105, 52, 59));
        }
        else if (color is not null)
        {
            button.Background = ThemeBrush("AccentBrush");
            button.BorderBrush = ThemeBrush("AccentBrush");
            button.Foreground = new SolidColorBrush(Color.FromRgb(37, 26, 15));
        }

        button.Click += (_, _) => run();
        panel.Children.Add(button);
        return button;
    }

    private static Border Surface(UIElement content, Thickness padding, Thickness margin) => new()
    {
        Child = content, Background = ThemeBrush("SurfaceBrush"), BorderBrush = ThemeBrush("StrokeBrush"),
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
        Padding = padding, Margin = margin
    };

    private static void Cards(Panel panel, params (string Title, string Value, Brush Color)[] values)
    {
        var row = new UniformGrid { Columns = 1, Margin = new Thickness(0, 0, -10, 4) };
        row.SizeChanged += (_, e) =>
        {
            int columns = Math.Clamp((int)(e.NewSize.Width / 192), 1, Math.Min(values.Length, 4));
            if (columns != row.Columns)
                row.Columns = columns;
        };
        foreach (var value in values)
        {
            var card = new StackPanel();
            card.Children.Add(new Border
            {
                Background = value.Color, Height = 3, Width = 24, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6)
            });
            card.Children.Add(new TextBlock
            {
                Text = value.Title, Foreground = Muted, FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            });
            card.Children.Add(new TextBlock
            {
                Text = value.Value, FontSize = 21, FontWeight = FontWeights.SemiBold,
                Foreground = Navy, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
            });
            row.Children.Add(Surface(card, new Thickness(13, 9, 13, 10), new Thickness(0, 0, 10, 10)));
        }
        panel.Children.Add(row);
    }

    private static StackPanel DetailSection(Panel panel, string title)
    {
        var content = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        var section = new Expander
        {
            Header = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = Navy },
            Content = content
        };
        panel.Children.Add(Surface(section, new Thickness(12, 8, 12, 8), new Thickness(0, 5, 0, 6)));
        return content;
    }

    private static TabControl PageTabs(Panel panel, params (string Title, Panel Content)[] pages)
    {
        var tabs = new TabControl { Margin = new Thickness(0, 7, 0, 0) };
        foreach (var page in pages)
            tabs.Items.Add(new TabItem { Header = page.Title, Content = page.Content });
        panel.Children.Add(tabs);
        return tabs;
    }

    private static StackPanel FocusCard(Panel panel, string title, string value, Brush color)
    {
        var card = new StackPanel();
        card.Children.Add(new TextBlock { Text = title, Foreground = Muted, FontSize = 14 });
        card.Children.Add(new TextBlock
        {
            Text = value, Foreground = color, FontSize = 37, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 6)
        });
        var surface = Surface(card, new Thickness(20, 15, 20, 12), new Thickness(0, 0, 0, 10));
        surface.BorderBrush = new SolidColorBrush(Color.FromRgb(117, 85, 49));
        panel.Children.Add(surface);
        return card;
    }

    private static void Caption(Panel panel, string text) => panel.Children.Add(new TextBlock
    {
        Text = text, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 5)
    });

    private static void SectionTitle(Panel panel, string text) => panel.Children.Add(new TextBlock
    {
        Text = text, Foreground = Navy, FontSize = 17, FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 5)
    });

    private static DataGrid Table(Panel panel, System.Collections.IEnumerable rows,
        params (string Title, string Property)[] columns)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single, ItemsSource = rows, MaxHeight = 486,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        foreach (var column in columns)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = column.Title, Binding = new System.Windows.Data.Binding(column.Property),
                MinWidth = 86,
                Width = columns.Length <= 7 && column.Equals(columns[^1])
                    ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto
            });

        panel.Children.Add(Surface(grid, new Thickness(6), new Thickness(0, 2, 0, 12)));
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
        Cards(panel, ("Monatliche Gesamteinnahmen", Money(data.Income.Values.Sum()), Green));
        var incomeForm = new StackPanel();
        SectionTitle(incomeForm, "Einnahmequellen");
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        incomeForm.Children.Add(fields);
        var form = new FinanceForm(fields, groupFields: true);
        var names = IncomeNames.Union(data.Income.Keys).ToArray();
        foreach (string name in names)
            form.Text(name, data.Income.GetValueOrDefault(name).ToString("N2"));

        panel.Children.Add(Surface(incomeForm, new Thickness(20), new Thickness(0, 4, 0, 10)));
        AddButton(Actions(incomeForm), "Einnahmen speichern", () =>
        {
            try
            {
                var income = names.ToDictionary(x => x, x => form.Amount(x));
                if (Change(d => d.Income = income))
                    ShowIncome();
            }
            catch (FormatException ex) { Error(ex.Message); }
        }, Green);
    }

    private void ShowSettings()
    {
        var page = OpenPage("Einstellungen", "Verwalte den lokalen Datenspeicher und deine Sicherungen.");
        var panel = new StackPanel();
        page.Children.Add(Surface(panel, new Thickness(20), new Thickness(0, 0, 0, 10)));
        SectionTitle(panel, "Lokale Datensicherung");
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
        if (File.Exists(storage.MigrationBackupPath))
            AddButton(buttons, "Sicherung vor der Vermögens-Erweiterung", () => Restore(storage.MigrationBackupPath));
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
