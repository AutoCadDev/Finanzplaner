using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record Choice<T>(T Value, string Label);
    private sealed record AccountRow(AssetAccount Account, string Value, string Date, string State);

    private bool ChangeWealth(Func<WealthPlan, WealthPlan> change) => Change(d => d.Wealth = change(d.Wealth));

    private static void Put<T>(FinanceForm form, string name, T value) => form.Text(name, $"{value:0.##}");

    private static decimal Signed(FinanceForm form, string name, decimal minimum = -99, decimal maximum = 100)
    {
        string input = form.Required(name);
        if (!decimal.TryParse(input, System.Globalization.NumberStyles.AllowLeadingSign |
            System.Globalization.NumberStyles.AllowDecimalPoint, German, out decimal result) ||
            result < minimum || result > maximum)
            throw new FormatException($"„{name}“ muss zwischen {minimum} und {maximum} liegen.");
        return result;
    }

    private static int Whole(FinanceForm form, string name, int min, int max)
    {
        if (!int.TryParse(form.Value(name), out int result) || result < min || result > max)
            throw new FormatException($"„{name}“ muss eine ganze Zahl zwischen {min} und {max} sein.");
        return result;
    }

    private static IReadOnlyList<T> Replace<T>(IEnumerable<T> items, Predicate<T> match, T value)
    {
        var result = items.ToList();
        int index = result.FindIndex(match);
        if (index >= 0)
            result[index] = value;
        else
            result.Add(value);
        return result;
    }

    private void AccountChoice(FinanceForm form, string label, Guid? account)
    {
        var options = new[] { new Choice<Guid?>(null, "Kein Konto") }.Concat(data.Wealth.Accounts
            .Select(x => new Choice<Guid?>(x.Id, x.Name))).ToArray();
        form.Choice(label, options, options.FirstOrDefault(x => x.Value == account) ?? options[0],
            displayMember: nameof(Choice<Guid?>.Label));
    }

    private void WealthAccounts_Click(object sender, RoutedEventArgs e) => Open(ShowWealthAccounts);

    private void ShowWealthAccounts()
    {
        var panel = OpenPage("Vermögensübersicht", "Konten, Vermögenswerte und ihre erfassten Stände.");
        var position = WealthCalculationService.Position(data, DateTime.Today);
        Cards(panel, ("Liquide Mittel", Money(position.Cash), Green), ("Investiert", Money(position.Invested), Navy),
            ("Sonstiges Vermögen", Money(position.Other), Navy), ("Nettovermögen", Money(position.Net), position.Net < 0 ? Red : Green));

        var search = new TextBox { MinHeight = 38, MaxWidth = 350, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
        panel.Children.Add(new Label { Content = "Nach Konto, Eigentümer oder Institut suchen", Target = search });
        panel.Children.Add(search);
        var tools = Actions(panel);
        var grid = Table(panel, Array.Empty<AccountRow>(), ("Konto", "Account.Name"), ("Typ", "Account.Kind"),
            ("Eigentümer", "Account.Owner"), ("Institut", "Account.Institution"), ("Wert", "Value"),
            ("Stand vom", "Date"), ("Status", "State"));
        void Filter()
        {
            string query = search.Text.Trim();
            grid.ItemsSource = data.Wealth.Accounts.Where(x =>
                    $"{x.Name} {x.Owner} {x.Institution}".Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .Select(x => new AccountRow(x, Money(x.BalanceOn(DateTime.Today)), Date(x.UpdatedOn),
                    x.Active ? "Aktiv" : "Inaktiv")).ToArray();
        }
        search.TextChanged += (_, _) => Filter();
        Filter();
        AddButton(tools, "+ Vermögenswert", () => EditAccount(null), Green);
        AddButton(tools, "Bearbeiten", () => WithAccount(EditAccount));
        AddButton(tools, "Stand und Verlauf", () => WithAccount(ShowBalanceHistory));
        AddButton(tools, "Interner Transfer", EditTransfer);

        void WithAccount(Action<AssetAccount> action)
        {
            if (grid.SelectedItem is AccountRow row)
                action(row.Account);
            else
                Error("Bitte wähle ein Konto aus.");
        }

        if (data.PortfolioSnapshots.Count > 0 && !data.Wealth.Accounts.Any(x => x.Institution.Equals("Trade Republic", StringComparison.OrdinalIgnoreCase)))
            AddButton(tools, "Trade-Republic-Stände übernehmen", () =>
            {
                if (!Confirm("Vorhandene Trade-Republic-Stände als zwei neue Vermögenskonten übernehmen?"))
                    return;
                var history = data.PortfolioSnapshots.OrderBy(x => x.Date).ToArray();
                var depot = new AssetAccount(Guid.NewGuid(), "Trade Republic · Depot", AssetKind.Depot, "",
                    "Trade Republic", history[0].Securities, 0, 0, Availability.Gebunden, false, true, "",
                    history.Select(x => new BalanceEntry(x.Date, x.Securities)).ToArray());
                var cash = depot with { Id = Guid.NewGuid(), Name = "Trade Republic · Guthaben", Kind = AssetKind.Tagesgeld,
                    OpeningValue = history[0].Cash, Availability = Availability.Kurzfristig,
                    History = history.Select(x => new BalanceEntry(x.Date, x.Cash)).ToArray() };
                if (ChangeWealth(w => w with { Accounts = w.Accounts.Concat(new[] { depot, cash }).ToArray() }))
                    ShowWealthAccounts();
            });
    }

    private void EditAccount(AssetAccount? original)
    {
        const string name = "Bezeichnung", kind = "Kontotyp", owner = "Eigentümer (Person oder gemeinsamer Haushalt)",
            provider = "Finanzinstitut", opening = "Anfangswert", value = "Aktueller Wert",
            rate = "Zins / Rendite pro Jahr (%)", monthly = "Monatliche Einzahlung", availability = "Verfügbarkeit",
            reserve = "Für den Notgroschen vorgesehen", active = "Aktiv", notes = "Bemerkungen";
        var account = original ?? new AssetAccount(Guid.NewGuid(), "", AssetKind.Girokonto, "", "", 0, 0, 0,
            Availability.Kurzfristig, false, true, "", Array.Empty<BalanceEntry>());
        Edit("Vermögenswert bearbeiten", form =>
        {
            form.Text(name, account.Name);
            form.Choice(kind, Enum.GetValues<AssetKind>(), account.Kind);
            form.Text(owner, account.Owner);
            form.Text(provider, account.Institution);
            Put(form, opening, account.OpeningValue);
            if (original is null)
                Put(form, value, 0);
            Put(form, rate, account.AnnualRate);
            Put(form, monthly, account.MonthlyDeposit);
            form.Choice(availability, Enum.GetValues<Availability>(), account.Availability);
            form.Check(reserve, account.EmergencyReserve);
            form.Check(active, account.Active);
            form.Text(notes, account.Notes);
        }, form =>
        {
            var changed = account with
            {
                Name = form.Required(name), Kind = form.Selected<AssetKind>(kind), Owner = form.Required(owner),
                Institution = form.Value(provider), OpeningValue = form.Amount(opening), AnnualRate = Signed(form, rate),
                MonthlyDeposit = form.Amount(monthly), Availability = form.Selected<Availability>(availability),
                EmergencyReserve = form.Checked(reserve), Active = form.Checked(active), Notes = form.Value(notes)
            };
            if (changed.EmergencyReserve && !WealthCalculationService.Liquid(changed))
                throw new FormatException("Der Notgroschen benötigt ein kurzfristig verfügbares Guthabenkonto.");
            if (original is null)
                changed = WealthCalculationService.WithBalance(changed, DateTime.Today, form.Amount(value));
            return ChangeWealth(w => w with { Accounts = Replace(w.Accounts, x => x.Id == changed.Id, changed) });
        });
        ShowWealthAccounts();
    }

    private void ShowBalanceHistory(AssetAccount account)
    {
        var panel = OpenPage(account.Name, "Erfasste Kontostände und verknüpfte Sparziele.");
        var buttons = Actions(panel);
        AddButton(buttons, "Zur Vermögensübersicht", ShowWealthAccounts);
        AddButton(buttons, "+ Kontostand erfassen", () =>
        {
            Edit("Kontostand erfassen", form =>
            {
                form.Date("Stichtag", DateTime.Today);
                Put(form, "Kontostand", account.BalanceOn(DateTime.Today));
            }, form =>
            {
                var day = form.RequiredDate("Stichtag");
                if (day > DateTime.Today)
                    throw new FormatException("Der Stichtag darf nicht in der Zukunft liegen.");
                var changed = WealthCalculationService.WithBalance(account, day, form.Amount("Kontostand"));
                return ChangeWealth(w => w with { Accounts = Replace(w.Accounts, x => x.Id == account.Id, changed) });
            });
            ShowBalanceHistory(data.Wealth.Accounts.Single(x => x.Id == account.Id));
        }, Green);
        Table(panel, account.History.OrderByDescending(x => x.Date).Select(x => new { Day = Date(x.Date), Value = Money(x.Value) }).ToArray(),
            ("Datum", "Day"), ("Kontostand", "Value"));
        if (account.History.Count > 1)
        {
            var points = account.History.OrderBy(x => x.Date).ToArray();
            AddChart(panel, "Kontostand im Verlauf", points.Select(x => Date(x.Date)).ToArray(),
                Line("Kontostand", points.Select(x => x.Value), new SkiaSharp.SKColor(11, 106, 96)));
        }
        var goals = data.SavingsGoals.Where(x => data.Wealth.Goals.GetValueOrDefault(x.Id)?.AccountId == account.Id).ToArray();
        if (goals.Length > 0)
        {
            Caption(panel, $"Verknüpfte Ziele · {string.Join(", ", goals.Select(x => x.Name))}");
            if (goals.Sum(x => x.Saved) > account.BalanceOn(DateTime.Today))
                Caption(panel, "Die Zielreservierungen überschreiten den aktuellen Kontostand.");
        }
        var transfers = data.Wealth.Transfers.Where(x => x.From == account.Id || x.To == account.Id).Reverse().ToArray();
        if (transfers.Length > 0)
        {
            SectionTitle(panel, "Interne Transfers");
            Table(panel, transfers.Select(x => new { Day = Date(x.Recorded),
                From = data.Wealth.Accounts.Single(a => a.Id == x.From).Name,
                To = data.Wealth.Accounts.Single(a => a.Id == x.To).Name, Amount = Money(x.Amount) }).ToArray(),
                ("Datum", "Day"), ("Von", "From"), ("Nach", "To"), ("Betrag", "Amount"));
        }
    }

    private void EditTransfer()
    {
        Edit("Internen Transfer erfassen", form =>
        {
            AccountChoice(form, "Von Konto", null);
            AccountChoice(form, "Auf Konto", null);
            Put(form, "Betrag", 0);
        }, form =>
        {
            Guid? from = form.Selected<Choice<Guid?>>("Von Konto").Value;
            Guid? to = form.Selected<Choice<Guid?>>("Auf Konto").Value;
            if (from is null || to is null)
                throw new FormatException("Bitte beide Konten auswählen.");
            decimal amount = form.Amount("Betrag", positive: true);
            WealthPlan changed;
            try { changed = WealthCalculationService.Transfer(data.Wealth, from.Value, to.Value, amount, DateTime.Today); }
            catch (ArgumentException ex) { throw new FormatException(ex.Message); }
            return ChangeWealth(_ => changed);
        });
        ShowWealthAccounts();
    }
}
