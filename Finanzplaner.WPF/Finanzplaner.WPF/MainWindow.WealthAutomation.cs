using System.Windows;
using System.Windows.Controls;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record RuleRow(AllocationRule Rule, string Amount, string State, string Phase);

    private void Automation_Click(object sender, RoutedEventArgs e) => Open(ShowAutomation);

    private void ShowAutomation()
    {
        var panel = OpenPage("Finanzautomatisierung", "Erstellt Vorschläge für Daueraufträge, Sonderzahlungen und Sparpläne. Die Ausführung erfolgt bei deiner Bank.");
        var today = DateTime.Today;
        var context = WealthContext(today);
        var months = FinancialForecastService.Build(data, today, 12, context.Debts);
        int phase = data.Wealth.Stability.OverridePhase ?? context.Suggested;
        bool critical = WealthCalculationService.HasCriticalDebt(data, today, context.Debts);
        var selectors = Actions(panel);
        var monthPicker = new ComboBox { ItemsSource = months.Select(x => new Choice<ForecastMonth>(x, x.Month.ToString("MMMM yyyy"))).ToArray(),
            DisplayMemberPath = "Label", SelectedIndex = 0, MinWidth = 160 };
        var sourcePicker = new ComboBox { DisplayMemberPath = "Name", MinWidth = 245, Margin = new Thickness(8, 0, 0, 0) };
        selectors.Children.Add(new Label { Content = "Monat", Target = monthPicker });
        selectors.Children.Add(monthPicker);
        selectors.Children.Add(new Label { Content = "Verteilungsquelle", Target = sourcePicker });
        selectors.Children.Add(sourcePicker);
        var tools = Actions(panel);
        AddButton(tools, "+ Geldquelle", () => EditFunding(null), Green);
        AddButton(tools, "Geldquelle bearbeiten", () =>
        {
            if (sourcePicker.SelectedItem is AllocationSource source &&
                Guid.TryParse(source.Key, out Guid id) && data.Wealth.Funding.FirstOrDefault(x => x.Id == id) is FundingEvent item)
                EditFunding(item);
            else Error("Wähle eine manuell erfasste Geldquelle aus.");
        });
        var result = new StackPanel();
        panel.Children.Add(result);

        void RefreshDraft()
        {
            result.Children.Clear();
            if (monthPicker.SelectedItem is not Choice<ForecastMonth> selected ||
                sourcePicker.SelectedItem is not AllocationSource source) return;
            var excluded = new HashSet<Guid>();
            var preview = new StackPanel();
            result.Children.Add(preview);
            void ShowPreview()
            {
                preview.Children.Clear();
                var draft = WealthAllocationService.Propose(data, selected.Value.Month, source,
                    selected.Value.Surplus, phase, critical, today, excluded);
                Cards(preview, ("Verfügbarer Betrag", Money(draft.Budget), Navy),
                    ("Vorgeschlagen", Money(draft.Budget - draft.Left), Green), ("Unverteilt", Money(draft.Left), Orange),
                    ("Rhythmus", source.Recurring ? "Monatlich" : "Einmalig", Navy));
                foreach (string message in draft.Messages) Caption(preview, message);
                Table(preview, draft.Lines.Select(x => new { x.Name, x.Target, Value = Money(x.Amount) }).ToArray(),
                    ("Vorgeschlagener Auftrag", "Name"), ("Zieltyp", "Target"), ("Betrag", "Value"));
                var actions = Actions(preview);
                AddButton(actions, "Ausnahmen für diesen Vorschlag", () =>
                {
                    Edit("Regeln für diesen Vorschlag auswählen", form =>
                    {
                        foreach (var rule in data.Wealth.Rules.Where(x => x.Enabled))
                            form.Check($"{rule.Name} · {rule.Priority} · {rule.Id.ToString()[..8]}", !excluded.Contains(rule.Id));
                    }, form =>
                    {
                        excluded = data.Wealth.Rules.Where(x => x.Enabled &&
                            !form.Checked($"{x.Name} · {x.Priority} · {x.Id.ToString()[..8]}")).Select(x => x.Id).ToHashSet();
                        return true;
                    });
                    ShowPreview();
                });
                if (draft.Lines.Count > 0)
                    AddButton(actions, "Vorschlag bestätigen", () =>
                    {
                        if (!Confirm("Diesen Vorschlag für den gewählten Monat im Finanzplaner speichern?")) return;
                        var item = new ApprovedAllocation(Guid.NewGuid(), selected.Value.Month, source.Key, source.Name,
                            source.Recurring, draft.Budget, draft.Lines, DateTime.Now);
                        if (ChangeWealth(w => w with { Approvals = w.Approvals.Append(item).ToArray() }))
                            RefreshDraft();
                    }, Green);
            }
            ShowPreview();

            var saved = WealthAllocationService.ActiveApprovals(data.Wealth, selected.Value.Month).ToArray();
            if (saved.Where(x => x.Recurring).SelectMany(x => x.Lines).Sum(x => x.Amount) > Math.Max(0, selected.Value.Surplus))
                Caption(result, "Die bestätigten monatlichen Beträge überschreiten den aktuellen Haushaltsüberschuss. Prüfe die bestehenden Aufträge.");
            var confirmed = DetailSection(result, $"Bestätigte Bankaufträge ({saved.Length})");
            Table(confirmed, saved.SelectMany(x => x.Lines.Select(line => new
            {
                x.SourceName, line.Name, Timing = x.Recurring ? "Monatlich" : "Einmalig", Amount = Money(line.Amount)
            })).ToArray(), ("Quelle", "SourceName"), ("Auftrag", "Name"), ("Rhythmus", "Timing"), ("Betrag", "Amount"));
            if (saved.Length > 0)
            {
                var options = saved.Select(x => new Choice<Guid>(x.Id, x.SourceName)).ToArray();
                var picker = new ComboBox { ItemsSource = options, DisplayMemberPath = "Label", SelectedIndex = 0 };
                var bar = Actions(confirmed);
                bar.Children.Add(picker);
                AddButton(bar, "Bestätigung zurücknehmen", () =>
                {
                    if (picker.SelectedItem is Choice<Guid> selectedApproval && Confirm("Gespeicherte Bestätigung zurücknehmen?") &&
                        ChangeWealth(w => w with { Approvals = w.Approvals.Where(x => x.Id != selectedApproval.Value).ToArray() }))
                        RefreshDraft();
                });
            }
        }

        void LoadSources()
        {
            if (monthPicker.SelectedItem is not Choice<ForecastMonth> selected) return;
            sourcePicker.ItemsSource = WealthAllocationService.Sources(data, selected.Value.Month, selected.Value.Surplus).ToArray();
            sourcePicker.SelectedIndex = 0;
        }
        monthPicker.SelectionChanged += (_, _) => LoadSources();
        sourcePicker.SelectionChanged += (_, _) => RefreshDraft();
        LoadSources();

        var ruleSection = DetailSection(panel, $"Verteilungsregeln ({data.Wealth.Rules.Count})");
        var rules = Actions(ruleSection);
        var grid = Table(ruleSection, data.Wealth.Rules.OrderBy(x => x.Priority).Select(x => new RuleRow(x,
            x.Kind == AllocationKind.Prozent ? $"{x.Amount:N2} %" : Money(x.Amount),
            x.Enabled ? "Aktiv" : "Inaktiv", x.Phase?.ToString() ?? "Alle")).ToArray(), ("Regel", "Rule.Name"), ("Ziel", "Rule.Target"), ("Betrag", "Amount"),
            ("Priorität", "Rule.Priority"), ("Phase", "Phase"), ("Status", "State"));
        AddButton(rules, "+ Regel", () => EditAllocationRule(null), Green);
        AddButton(rules, "Regel bearbeiten", () =>
        {
            if (grid.SelectedItem is RuleRow row) EditAllocationRule(row.Rule);
            else Error("Bitte eine Regel auswählen.");
        });
    }

    private void EditFunding(FundingEvent? original)
    {
        var item = original ?? new FundingEvent(Guid.NewGuid(), "", FundingKind.Zusatzeinnahme, DateTime.Today, 0, false);
        var kinds = Enum.GetValues<FundingKind>().Where(x => x is not (FundingKind.Haushaltsüberschuss or FundingKind.EntfalleneRate)).ToArray();
        Edit("Verteilungsquelle erfassen", form =>
        {
            form.Text("Bezeichnung", item.Name);
            form.Choice("Quelle", kinds, item.Kind);
            form.Date("Wirksam ab", item.Month);
            Put(form, "Betrag", item.Amount);
            form.Check("Dauerhaft monatlich (im Haushaltsüberschuss enthalten)", item.Recurring);
        }, form =>
        {
            var kind = form.Selected<FundingKind>("Quelle");
            bool recurring = form.Checked("Dauerhaft monatlich (im Haushaltsüberschuss enthalten)");
            if (recurring && kind is FundingKind.Sonderzahlung or FundingKind.Steuerrückerstattung)
                throw new FormatException("Sonderzahlungen und Steuerrückerstattungen sind einmalige Quellen.");
            var changed = item with { Name = form.Required("Bezeichnung"), Kind = kind, Recurring = recurring,
                Amount = form.Amount("Betrag", positive: true), Month = PaymentCalculationService.Month(form.RequiredDate("Wirksam ab")) };
            return ChangeWealth(w => w with { Funding = Replace(w.Funding, x => x.Id == changed.Id, changed) });
        });
        ShowAutomation();
    }

    private void EditAllocationRule(AllocationRule? original)
    {
        var rule = original ?? new AllocationRule(Guid.NewGuid(), "", AllocationTarget.Notgroschen, null,
            AllocationKind.Prozent, 0, 0, null, 10, null, true, true);
        var targets = new List<Choice<(AllocationTarget Kind, Guid? Id)>>
        {
            new((AllocationTarget.Notgroschen, null), "Notgroschen"),
            new((AllocationTarget.Schuldentilgung, null), "Zusätzliche Schuldentilgung"),
            new((AllocationTarget.Sonstiges, null), "Sonstiger Auftrag")
        };
        targets.AddRange(data.SavingsGoals.Select(x => new Choice<(AllocationTarget, Guid?)>((AllocationTarget.Sparziel, x.Id), $"Sparziel · {x.Name}")));
        targets.AddRange(data.Wealth.Investments.Select(x => new Choice<(AllocationTarget, Guid?)>((AllocationTarget.Sparplan, x.Id), $"Sparplan · {x.Name}")));
        Edit("Verteilungsregel bearbeiten", form =>
        {
            form.Text("Bezeichnung", rule.Name);
            form.Choice("Ziel", targets, targets.FirstOrDefault(x => x.Value == (rule.Target, rule.TargetId)) ?? targets[0],
                displayMember: "Label");
            form.Choice("Verteilung", Enum.GetValues<AllocationKind>(), rule.Kind);
            Put(form, "Wert (Euro oder Prozent)", rule.Amount);
            Put(form, "Mindestbetrag", rule.Minimum);
            form.Text("Maximalbetrag (optional)", rule.Maximum?.ToString("0.##"));
            Put(form, "Priorität (1 = zuerst)", rule.Priority);
            Put(form, "Phase (0 = alle)", rule.Phase ?? 0);
            form.Check("Aktiv", rule.Enabled);
            form.Check("Auch bei einmaligem Geldzufluss anwenden", rule.OneTimeAllowed);
        }, form =>
        {
            var kind = form.Selected<AllocationKind>("Verteilung");
            var target = form.Selected<Choice<(AllocationTarget Kind, Guid? Id)>>("Ziel").Value;
            decimal amount = form.Amount("Wert (Euro oder Prozent)", positive: true);
            decimal minimum = form.Amount("Mindestbetrag");
            decimal? maximum = string.IsNullOrEmpty(form.Value("Maximalbetrag (optional)")) ? null :
                form.Amount("Maximalbetrag (optional)", positive: true);
            if (kind == AllocationKind.Prozent && amount > 100) throw new FormatException("Ein Prozentwert darf höchstens 100 betragen.");
            if (maximum < minimum) throw new FormatException("Der Maximalbetrag muss mindestens so hoch wie der Mindestbetrag sein.");
            int phase = Whole(form, "Phase (0 = alle)", 0, 5);
            var changed = new AllocationRule(rule.Id, form.Required("Bezeichnung"), target.Kind, target.Id, kind, amount, minimum,
                maximum, Whole(form, "Priorität (1 = zuerst)", 1, 999), phase == 0 ? null : phase,
                form.Checked("Aktiv"), form.Checked("Auch bei einmaligem Geldzufluss anwenden"));
            return ChangeWealth(w => w with { Rules = Replace(w.Rules, x => x.Id == changed.Id, changed) });
        });
        ShowAutomation();
    }
}
