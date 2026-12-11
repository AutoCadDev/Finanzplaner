using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record InvestmentRow(InvestmentPlan Plan, string Value, string Capital, string Gain,
        string Change, string Monthly, string Estimate, string Share);

    private void Investments_Click(object sender, RoutedEventArgs e) => Open(ShowInvestments);

    private void ShowInvestments()
    {
        var panel = OpenPage("Sparpläne und Investitionen", "Produktneutrale Anlageplanung mit manuell gepflegten Werten.");
        decimal total = WealthCalculationService.Position(data, DateTime.Today).Assets;
        var rows = data.Wealth.Investments.Select(x =>
        {
            decimal gain = x.CurrentValue - x.PaidCapital;
            decimal estimate = CompoundGrowthService.Project(new(x.CurrentValue,
                x.Status == PlanStatus.Aktiv ? x.MonthlyRate : 0, 0, x.Years * 12, 0, x.AnnualCost, 0, false),
                x.AnnualReturn).Last().Value;
            return new InvestmentRow(x, Money(x.CurrentValue), Money(x.PaidCapital), Money(gain),
                x.PaidCapital == 0 ? "–" : $"{gain / x.PaidCapital:P1}", Money(x.MonthlyRate), Money(estimate),
                total <= 0 || !x.AccountId.HasValue ? "–" : $"{x.CurrentValue / total:P1}");
        }).ToArray();
        var search = new TextBox { MinWidth = 250, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 38 };
        panel.Children.Add(new Label { Content = "Nach Bezeichnung, Kennung oder Anbieter suchen", Target = search });
        panel.Children.Add(search);
        var toolbar = Actions(panel);
        var grid = Table(panel, rows, ("Anlage", "Plan.Name"), ("Anlageklasse", "Plan.Kind"), ("Status", "Plan.Status"),
            ("Wert", "Value"), ("Einzahlungen", "Capital"), ("Gewinn / Verlust", "Gain"),
            ("Einfache Entwicklung", "Change"), ("Sparrate", "Monthly"), ("Prognose", "Estimate"), ("Vermögensanteil", "Share"));
        search.TextChanged += (_, _) => grid.ItemsSource = rows.Where(x =>
            $"{x.Plan.Name} {x.Plan.Identifier} {x.Plan.Provider}".Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        AddButton(toolbar, "+ Anlage oder Sparplan", () => EditInvestment(null), Green);
        AddButton(toolbar, "Bearbeiten", () =>
        {
            if (grid.SelectedItem is InvestmentRow row) EditInvestment(row.Plan);
            else Error("Bitte eine Anlage wählen.");
        });
        Caption(panel, "Einfache Wertentwicklung = (aktueller Wert − Einzahlungen) ÷ Einzahlungen. Sie ist nicht annualisiert. " +
            "Im Gesamtvermögen zählt der erfasste Kontostand. Verknüpfe vorhandene Bestände mit ihrem Konto.");
    }

    private void EditInvestment(InvestmentPlan? original)
    {
        var item = original ?? new InvestmentPlan(Guid.NewGuid(), "", "", InvestmentKind.ETF, "", null,
            0, 0, 0, 6, 0, DateTime.Today, 1, 10, PlanStatus.Aktiv);
        Edit("Anlage bearbeiten", form =>
        {
            form.Text("Bezeichnung", item.Name);
            form.Text("ISIN / WKN", item.Identifier);
            form.Choice("Anlageklasse", Enum.GetValues<InvestmentKind>(), item.Kind);
            form.Text("Anbieter", item.Provider);
            AccountChoice(form, "Zugeordnetes Konto", item.AccountId);
            Put(form, "Aktueller Wert", item.CurrentValue);
            Put(form, "Investiertes Kapital", item.PaidCapital);
            Put(form, "Sparrate / Monat", item.MonthlyRate);
            Put(form, "Rendite / Jahr (%)", item.AnnualReturn);
            Put(form, "Laufende Kosten / Jahr (%)", item.AnnualCost);
            form.Date("Startdatum", item.Start);
            Put(form, "Ausführungstag", item.Day);
            Put(form, "Horizont (Jahre)", item.Years);
            form.Choice("Status", Enum.GetValues<PlanStatus>(), item.Status);
        }, form =>
        {
            decimal rate = Signed(form, "Rendite / Jahr (%)");
            decimal cost = Signed(form, "Laufende Kosten / Jahr (%)", 0);
            if (rate - cost <= -100) throw new FormatException("Die Rendite nach Kosten muss größer als −100 % sein.");
            Guid? accountId = form.Selected<Choice<Guid?>>("Zugeordnetes Konto").Value;
            decimal value = form.Amount("Aktueller Wert");
            if (accountId is Guid id)
            {
                var account = data.Wealth.Accounts.Single(x => x.Id == id);
                decimal assigned = data.Wealth.Investments.Where(x => x.AccountId == id && x.Id != item.Id).Sum(x => x.CurrentValue);
                if (value + assigned > account.BalanceOn(DateTime.Today))
                    throw new FormatException("Die zugeordneten Anlagewerte überschreiten den Kontostand. Aktualisiere zunächst den Kontostand.");
            }
            var changed = new InvestmentPlan(item.Id, form.Required("Bezeichnung"), form.Value("ISIN / WKN"),
                form.Selected<InvestmentKind>("Anlageklasse"), form.Value("Anbieter"), accountId, value,
                form.Amount("Investiertes Kapital"), form.Amount("Sparrate / Monat"), rate, cost,
                form.RequiredDate("Startdatum"), Whole(form, "Ausführungstag", 1, 31), Whole(form, "Horizont (Jahre)", 1, 50),
                form.Selected<PlanStatus>("Status"));
            return ChangeWealth(w => w with { Investments = Replace(w.Investments, x => x.Id == changed.Id, changed) });
        });
        ShowInvestments();
    }
}
