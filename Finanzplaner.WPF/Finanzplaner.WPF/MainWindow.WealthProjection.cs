using System.Windows;
using System.Windows.Controls;
using SkiaSharp;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private void WealthProjection_Click(object sender, RoutedEventArgs e) => Open(ShowWealthProjection);

    private void ShowWealthProjection()
    {
        var panel = OpenPage("Vermögensprognose", "Vergleiche Renditeannahmen, Kaufkraft und die Wirkung frei werdender Kreditraten.");
        var today = DateTime.Today;
        var context = WealthContext(today);
        var saved = data.Wealth.Strategy;
        var scenarios = data.Wealth.Scenarios;
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        panel.Children.Add(Surface(fields, new Thickness(13), new Thickness(0, 0, 0, 6)));
        var form = new FinanceForm(fields, groupFields: true);
        var horizons = new[] { 1, 5, 10, 15, 20, 25, 30 }.Select(x => new Choice<int>(x * 12, $"{x} Jahre"))
            .Append(new(0, "Individueller Zeitraum")).ToArray();
        int months = saved?.Months ?? 120;
        form.Choice("Zeitraum", horizons, horizons.FirstOrDefault(x => x.Value == months) ?? horizons[^1], displayMember: "Label");
        form.Text("Individuelle Laufzeit (Monate)", months.ToString());
        form.Text("Startkapital", (saved?.Capital ?? context.Position.Assets).ToString("0.##"));
        form.Text("Monatliche Sparrate", (saved?.Monthly ?? 0).ToString("0.##"));
        form.Text("Jährliche Sparratenerhöhung (%)", (saved?.Increase ?? 0).ToString("0.##"));
        form.Text("Einmalzahlung zum Start", (saved?.OneTime ?? 0).ToString("0.##"));
        form.Multiline("Einzahlungen (Monat:Betrag je Zeile)", string.Join("\n",
            (saved?.AdditionalDeposits ?? Array.Empty<ProjectionDeposit>()).Select(x => $"{x.Month}:{x.Amount:0.##}")));
        form.Text("Kosten pro Jahr (%)", (saved?.Cost ?? 0).ToString("0.##"));
        form.Text("Inflation pro Jahr (%)", (saved?.Inflation ?? 2).ToString("0.##"));
        form.Text("Konservativ (%)", scenarios.Conservative.ToString("0.##"));
        form.Text("Mittel (%)", scenarios.Medium.ToString("0.##"));
        form.Text("Optimistisch (%)", scenarios.Optimistic.ToString("0.##"));
        form.Check("Freie Raten weitersparen", saved?.ReinvestReleased ?? true);

        var actions = Actions(panel);
        var results = new StackPanel();
        ProjectionInput? prepared = null;
        ProjectionSettings? preparedRates = null;

        AddButton(actions, "Prognose berechnen", () =>
        {
            try
            {
                int duration = form.Selected<Choice<int>>("Zeitraum").Value;
                if (duration == 0) duration = Whole(form, "Individuelle Laufzeit (Monate)", 1, 600);
                var rates = new ProjectionSettings(Signed(form, "Konservativ (%)", -99, 50),
                    Signed(form, "Mittel (%)", -99, 50), Signed(form, "Optimistisch (%)", -99, 50));
                decimal fee = Signed(form, "Kosten pro Jahr (%)", 0, 20);
                if (Math.Min(rates.Conservative, Math.Min(rates.Medium, rates.Optimistic)) - fee <= -100)
                    throw new FormatException("Die Rendite nach Kosten muss größer als −100 % sein.");
                var input = new ProjectionInput(form.Amount("Startkapital"), form.Amount("Monatliche Sparrate"),
                    Signed(form, "Jährliche Sparratenerhöhung (%)", -99, 30), duration,
                    form.Amount("Einmalzahlung zum Start"), fee, Signed(form, "Inflation pro Jahr (%)", -20, 50),
                    form.Checked("Freie Raten weitersparen"),
                    ReadProjectionDeposits(form.Value("Einzahlungen (Monat:Betrag je Zeile)"), duration));
                RenderProjection(results, input, rates, today, context.Debts, context.Position.Debt);
                prepared = input;
                preparedRates = rates;
            }
            catch (FormatException ex) { Error(ex.Message); }
            catch (OverflowException) { Error("Die eingegebenen Annahmen ergeben Beträge außerhalb des Rechenbereichs."); }
        }, Green);
        AddButton(actions, "Berechnete Strategie übernehmen", () =>
        {
            if (prepared is null || preparedRates is null) { Error("Bitte zuerst eine Prognose berechnen."); return; }
            if (Confirm("Die zuletzt berechneten Modellannahmen für diese Ansicht übernehmen?") &&
                ChangeWealth(w => w with { Strategy = prepared, Scenarios = preparedRates }))
                Caption(results, "Die Modellannahmen wurden gespeichert.");
        });
        panel.Children.Add(results);
        Caption(panel, "Renditen sind Modellannahmen. Einzahlungen erfolgen rechnerisch am Monatsende. " +
            "Die Haushalts- und Tilgungspläne bleiben bei einer Simulation unverändert.");
    }

    private static IReadOnlyList<ProjectionDeposit> ReadProjectionDeposits(string text, int length)
    {
        var deposits = new List<ProjectionDeposit>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !int.TryParse(parts[0], out int month) || month < 1 || month > length ||
                !decimal.TryParse(parts[1], System.Globalization.NumberStyles.AllowDecimalPoint, German, out decimal amount) ||
                amount <= 0 || decimal.Round(amount, 2) != amount)
                throw new FormatException("Weitere Einzahlungen benötigen pro Zeile Monat:Betrag, z. B. 12:500,00.");
            deposits.Add(new(month, amount));
        }
        return deposits;
    }

    private void RenderProjection(StackPanel panel, ProjectionInput input, ProjectionSettings rates,
        DateTime date, List<DebtProjection> debts, decimal initialDebt)
    {
        var schedule = FinancialForecastService.Build(data, date, input.Months, debts);
        var options = new[]
        {
            (Name: "Konservativ", Rate: rates.Conservative, Input: input),
            (Name: "Mittel", Rate: rates.Medium, Input: input),
            (Name: "Optimistisch", Rate: rates.Optimistic, Input: input),
            (Name: input.ReinvestReleased ? "Mittel · ohne freie Raten" : "Mittel · mit freien Raten", Rate: rates.Medium,
                Input: input with { ReinvestReleased = !input.ReinvestReleased })
        };
        var models = options.Select(x => (x.Name, x.Rate,
            Points: CompoundGrowthService.Project(x.Input, x.Rate, schedule, initialDebt))).ToArray();
        panel.Children.Clear();
        Table(panel, models.Select(x =>
        {
            var end = x.Points.Last();
            return new { x.Name, Rate = $"{x.Rate:N1} %", Paid = Money(end.PaidIn), Gain = Money(end.Growth),
                Assets = Money(end.Value), Real = Money(end.RealValue), Debt = Money(end.RemainingDebt),
                Net = Money(end.Net), Free = Money(end.ReleasedContribution) };
        }).ToArray(), ("Szenario", "Name"), ("Renditeannahme", "Rate"), ("Eingezahlt", "Paid"), ("Wertzuwachs", "Gain"),
            ("Vermögen", "Assets"), ("Kaufkraft heute", "Real"), ("Restschuld", "Debt"),
            ("Nettovermögen", "Net"), ("Freie Rate am Ende", "Free"));
        int step = input.Months > 24 ? 12 : 1;
        var indices = Enumerable.Range(0, input.Months + 1).Where(i => i % step == 0 || i == input.Months).ToArray();
        var labels = indices.Select(i => date.AddMonths(i).ToString("MM/yy")).ToArray();
        SKColor[] colors = { new(74, 102, 147), new(11, 106, 96), new(105, 78, 161), new(156, 91, 26) };
        AddChart(panel, "Vergleich der Sparstrategien", labels,
            models.Select((model, index) => Line(model.Name, indices.Select(i => model.Points[i].Value), colors[index])).ToArray());
        var medium = models[1].Points;
        AddChart(panel, "Einzahlungen, Wertzuwachs und Kaufkraft · mittleres Szenario", labels,
            Line("Einzahlungen", indices.Select(i => medium[i].PaidIn), colors[0]),
            Line("Wertzuwachs", indices.Select(i => medium[i].Growth), colors[1]),
            Line("Kaufkraft", indices.Select(i => medium[i].RealValue), colors[2]));
        AddChart(panel, "Restschuld und Nettovermögen · mittleres Szenario", labels,
            Line("Restschuld", indices.Select(i => medium[i].RemainingDebt), new SKColor(166, 48, 62)),
            Line("Nettovermögen", indices.Select(i => medium[i].Net), colors[1]));
    }
}
