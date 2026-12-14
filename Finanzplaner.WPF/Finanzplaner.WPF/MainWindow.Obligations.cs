using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record ObligationRow(PaymentObligation Item, string Original, string Paid, string Remaining,
        string Rate, string Start, string End, decimal Count, string Next, double Progress, string Status, Brush Color, string PayerName);

    private static ObligationStatus Status(PaymentObligation item, decimal remaining) =>
        item.Status == ObligationStatus.Archiviert ? item.Status :
        remaining == 0 ? ObligationStatus.Erledigt : item.Status;

    private List<DebtProjection> Projections() => data.Obligations
        .Select(x => PaymentCalculationService.Project(data, x, DateTime.Today)).ToList();

    private void ShowObligations(Guid? selection = null)
    {
        var panel = OpenPage("Zahlungsverpflichtungen", "Raten, Restschulden und Tilgungen im Überblick.");
        var projections = Projections();
        var rows = projections.Select(x =>
        {
            var item = x.Obligation;
            var next = x.Rates.FirstOrDefault();
            decimal paid = PaymentCalculationService.TotalPaid(data, item);
            decimal remaining = PaymentCalculationService.Remaining(data, item);
            var status = Status(item, remaining);
            bool overdue = next?.Status == "Überfällig";
            Brush color = overdue ? Red : status switch
            {
                ObligationStatus.Erledigt => Green,
                ObligationStatus.Aktiv => Orange,
                _ => System.Windows.Media.Brushes.SlateGray
            };
            return new ObligationRow(item, Money(item.OriginalAmount), Money(paid), Money(remaining),
                Money(item.MonthlyInstallment), Date(item.PaymentStartDate), Date(x.EndDate),
                PaymentCalculationService.RemainingInstallments(data, item), Date(next?.Date),
                (double)PaymentCalculationService.Progress(data, item), overdue ? $"{status} · Überfällig" : status.ToString(), color, PayerName(item.Payer));
        }).ToArray();

        Cards(panel,
            ("Ursprünglicher Gesamtbetrag", Money(data.Obligations.Sum(x => x.OriginalAmount)), Navy),
            ("Offene Restschuld", Money(data.Obligations.Sum(x => PaymentCalculationService.Remaining(data, x))), Red),
            ("Monatliche Ratenbelastung", Money(ActiveInstallments()), Orange),
            ("Bereits getilgt", Money(data.Obligations.Sum(x => PaymentCalculationService.TotalPaid(data, x))), Green));

        var buttons = Actions(panel);
        var more = Actions(DetailSection(panel, "Weitere Aktionen und Schuldenstrategie"));
        AddButton(more, "Schuldenstrategie und Fristen", ShowDebtStrategy);
        var table = Table(panel, rows, ("Gläubiger", "Item.CreditorName"), ("Aktenzeichen", "Item.ReferenceNumber"),
            ("Beschreibung", "Item.Description"), ("Zahlt", "PayerName"), ("Gesamtbetrag", "Original"), ("Getilgt", "Paid"),
            ("Restschuld", "Remaining"), ("Monatliche Rate", "Rate"), ("Zahlungsbeginn", "Start"),
            ("Prognoseende", "End"), ("Restraten", "Count"), ("Nächste Rate", "Next"), ("Status", "Status"));
        var progress = new FrameworkElementFactory(typeof(ProgressBar));
        progress.SetValue(FrameworkElement.HeightProperty, 14d);
        progress.SetBinding(ProgressBar.ValueProperty, new Binding("Progress") { Mode = BindingMode.OneWay });
        progress.SetBinding(Control.ForegroundProperty, new Binding("Color"));
        progress.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Progress") { StringFormat = "{0:N1} %" });
        table.Columns.Add(new DataGridTemplateColumn
        {
            Header = "Tilgung", MinWidth = 100, CellTemplate = new DataTemplate { VisualTree = progress }
        });
        table.SelectedItem = rows.FirstOrDefault(x => x.Item.Id == selection);

        void WithSelection(Action<PaymentObligation> action)
        {
            if (table.SelectedItem is ObligationRow row)
                action(row.Item);
            else
                Error("Bitte wähle eine Zahlungsverpflichtung aus.");
        }

        AddButton(buttons, "+ Zahlungsverpflichtung hinzufügen", () => EditObligation(null), Green);
        AddButton(buttons, "Bearbeiten", () => WithSelection(EditObligation));
        AddButton(buttons, "Zahlung erfassen", () => WithSelection(x => EditPayment(x, PaymentType.ReguläreRate)));
        AddButton(more, "Rate als bezahlt erfassen", () => WithSelection(x =>
        {
            var next = projections.First(p => p.Obligation.Id == x.Id).Rates.FirstOrDefault();
            if (next is null)
                Error("Für diese Verpflichtung ist keine Rate eingeplant.");
            else
                EditPayment(x, PaymentType.ReguläreRate, suggestedAmount: next.Amount);
        }));
        AddButton(more, "Sondertilgung erfassen", () => WithSelection(x => EditPayment(x, PaymentType.Sondertilgung)));
        AddButton(buttons, "Zahlungsplan und Details", () => WithSelection(ShowObligationDetail));
        AddButton(more, "Als erledigt markieren", () => WithSelection(MarkCompleted));
        AddButton(more, "Pausieren / fortsetzen", () => WithSelection(x =>
        {
            if (x.Status is ObligationStatus.Archiviert or ObligationStatus.Erledigt ||
                PaymentCalculationService.Remaining(data, x) == 0)
            {
                Error("Nur offene, nicht archivierte Verpflichtungen lassen sich pausieren oder fortsetzen.");
                return;
            }

            SetStatus(x, x.Status == ObligationStatus.Pausiert ? ObligationStatus.Aktiv : ObligationStatus.Pausiert);
        }));
        AddButton(more, "Archivieren", () => WithSelection(x =>
        {
            if (Confirm($"„{x.CreditorName}“ archivieren? Offene Restschulden bleiben sichtbar, die Ratenplanung endet."))
                SetStatus(x, ObligationStatus.Archiviert);
        }));
        AddButton(more, "Löschen", () => WithSelection(x =>
        {
            bool linked = data.Expenses.Any(e => e.LinkedObligationId == x.Id);
            string message = $"„{x.CreditorName}“ mit allen Buchungen und geplanten Sondertilgungen löschen?";
            if (linked)
                message += " Zugeordnete Ausgaben werden getrennt und deaktiviert.";
            if (Confirm(message) && Change(d =>
            {
                d.Obligations.Remove(x);
                d.Wealth = d.Wealth with { Debts = d.Wealth.Debts.Where(y => y.ObligationId != x.Id).ToArray() };
                d.Payments.RemoveAll(p => p.ObligationId == x.Id);
                d.PlannedRepayments.RemoveAll(p => p.ObligationId == x.Id);
                for (int i = 0; i < d.Expenses.Count; i++)
                    if (d.Expenses[i].LinkedObligationId == x.Id)
                        d.Expenses[i] = d.Expenses[i] with { LinkedObligationId = null, IsActive = false };
            }))
                ShowObligations();
        }), Red);
    }

    private void SetStatus(PaymentObligation item, ObligationStatus status)
    {
        var changed = item with
        {
            Status = status, UpdatedAt = DateTime.Now,
            ResumeFrom = status == ObligationStatus.Aktiv && item.Status == ObligationStatus.Pausiert
                ? (item.PaymentStartDate > DateTime.Today ? item.PaymentStartDate : DateTime.Today)
                : item.ResumeFrom
        };
        if (Change(d => d.Obligations[d.Obligations.IndexOf(item)] = changed))
            ShowObligations(item.Id);
    }

    private void MarkCompleted(PaymentObligation item)
    {
        decimal remaining = PaymentCalculationService.Remaining(data, item);
        if (remaining > 0)
        {
            if (Confirm($"Die Restschuld beträgt {Money(remaining)}. Möchtest du die tatsächlich erfolgte Schlusszahlung erfassen?"))
                EditPayment(item, PaymentType.Sondertilgung, suggestedAmount: remaining);
        }
        else
            SetStatus(item, ObligationStatus.Erledigt);
    }

    private void EditObligation(PaymentObligation? original)
    {
        const string creditor = "Gläubiger", reference = "Aktenzeichen", description = "Beschreibung",
            total = "Gesamtbetrag", initial = "Bereits vor Erfassung gezahlt", rate = "Monatlicher Ratenbetrag",
            start = "Zahlungsbeginn", day = "Monatlicher Zahlungstag (1–31)", end = "Vereinbartes Zahlungsende",
            status = "Status", notes = "Bemerkungen", contact = "Ansprechpartner", address = "Anschrift",
            phone = "Telefon", email = "E-Mail", iban = "IBAN", purpose = "Verwendungszweck",
            contract = "Vertragsnummer";
        DateTime now = DateTime.Now;
        var item = original ?? new PaymentObligation(Guid.NewGuid(), "", "", "", 0, 0, 0, now.Date,
            now.Day, null, ObligationStatus.Aktiv, "", new("", "", "", "", "", "", ""), now, now);
        Edit(original is null ? "Zahlungsverpflichtung hinzufügen" : "Zahlungsverpflichtung bearbeiten", form =>
        {
            form.Text(creditor, item.CreditorName);
            form.Text(reference, item.ReferenceNumber);
            form.Text(description, item.Description);
            form.Text(total, item.OriginalAmount.ToString("N2"));
            form.Text(initial, item.InitialPaidAmount.ToString("N2"));
            form.Text(rate, item.MonthlyInstallment.ToString("N2"));
            form.Date(start, item.PaymentStartDate);
            form.Text(day, item.PaymentDay.ToString());
            form.Date(end, item.AgreedEndDate);
            form.Choice(status, Enum.GetValues<ObligationStatus>(), item.Status);
            AddPayerChoice(form, item.Payer);
            form.Text(contact, item.Creditor.Contact);
            form.Text(address, item.Creditor.Address);
            form.Text(phone, item.Creditor.Phone);
            form.Text(email, item.Creditor.Email);
            form.Text(iban, item.Creditor.Iban);
            form.Text(purpose, item.Creditor.Purpose);
            form.Text(contract, item.Creditor.ContractNumber);
            form.Text(notes, item.Notes);
        }, form =>
        {
            string name = form.Required(creditor);
            decimal principal = form.Amount(total, positive: true);
            decimal paid = form.Amount(initial);
            DateTime beginning = form.RequiredDate(start);
            DateTime? ending = form.OptionalDate(end);
            ObligationStatus selected = form.Selected<ObligationStatus>(status);
            decimal registered = data.Payments.Where(x => x.ObligationId == item.Id).Sum(x => x.Amount);
            if (paid + registered > principal)
                throw new FormatException("Die bereits gezahlten Beträge dürfen den Gesamtbetrag nicht überschreiten.");
            if (!int.TryParse(form.Value(day), out int dueDay) || dueDay is < 1 or > 31)
                throw new FormatException("Der Zahlungstag muss zwischen 1 und 31 liegen.");
            if (ending < beginning)
                throw new FormatException("Das vereinbarte Zahlungsende darf nicht vor dem Zahlungsbeginn liegen.");
            if (selected == ObligationStatus.Erledigt && paid + registered != principal)
                throw new FormatException("Erledigte Verpflichtungen müssen vollständig getilgt sein.");

            var modified = item with
            {
                CreditorName = name, ReferenceNumber = form.Value(reference), Description = form.Value(description),
                OriginalAmount = principal, InitialPaidAmount = paid, MonthlyInstallment = form.Amount(rate, positive: true),
                PaymentStartDate = beginning, PaymentDay = dueDay, AgreedEndDate = ending, Status = selected,
                Notes = form.Value(notes), UpdatedAt = DateTime.Now, Payer = ReadPayer(form),
                ResumeFrom = selected == ObligationStatus.Aktiv && item.Status == ObligationStatus.Pausiert
                    ? (beginning > now.Date ? beginning : now.Date) : item.ResumeFrom,
                Creditor = new(form.Value(contact), form.Value(address), form.Value(phone), form.Value(email),
                    form.Value(iban), form.Value(purpose), form.Value(contract))
            };
            return Change(d =>
            {
                if (original is null)
                    d.Obligations.Add(modified);
                else
                    d.Obligations[d.Obligations.IndexOf(item)] = modified;
            });
        });
        ShowObligations(item.Id);
    }

    private void EditPayment(PaymentObligation item, PaymentType type, PaymentTransaction? original = null,
        decimal? suggestedAmount = null, PlannedRepayment? plan = null, bool detail = false)
    {
        const string amount = "Betrag", date = "Zahlungsdatum", notes = "Notizen", kind = "Zahlungsart";
        decimal available = PaymentCalculationService.Remaining(data, item) + (original?.Amount ?? 0);
        if (available == 0)
        {
            Error("Diese Verpflichtung ist vollständig getilgt.");
            return;
        }

        string[] types = { "Reguläre Rate", "Sondertilgung" };
        Edit(original is not null ? "Zahlung korrigieren" : "Zahlung erfassen", form =>
        {
            form.Choice(kind, types, types[(int)type]);
            form.Text(amount, (original?.Amount ?? suggestedAmount ??
                (type == PaymentType.ReguläreRate ? Math.Min(item.MonthlyInstallment, available) : 0)).ToString("N2"));
            form.Date(date, original?.PaymentDate ?? DateTime.Today);
            form.Text(notes, original?.Notes);
        }, form =>
        {
            decimal value = form.Amount(amount, positive: true);
            DateTime paidOn = form.RequiredDate(date);
            if (value > available)
                throw new FormatException($"Die maximal buchbare Restschuld beträgt {Money(available)}.");
            if (paidOn > DateTime.Today)
                throw new FormatException("Das Buchungsdatum darf nicht in der Zukunft liegen.");
            var category = (PaymentType)Array.IndexOf(types, form.Selected<string>(kind));
            if (data.Payments.Any(x => x.Id != original?.Id && x.ObligationId == item.Id &&
                x.Type == category && x.PaymentDate == paidOn && x.Amount == value) &&
                !Confirm("Für diesen Tag besteht bereits eine Buchung mit gleicher Zahlungsart und gleichem Betrag. Trotzdem speichern?"))
                return false;

            var payment = new PaymentTransaction(original?.Id ?? Guid.NewGuid(), item.Id, paidOn,
                value, category, form.Value(notes), original?.CreatedAt ?? DateTime.Now);
            return Change(d =>
            {
                if (original is null)
                    d.Payments.Add(payment);
                else
                    d.Payments[d.Payments.IndexOf(original)] = payment;

                if (plan is not null)
                    d.PlannedRepayments.Remove(plan);
                ReopenIfNeeded(d, item);
            });
        });

        if (detail)
            ShowObligationDetail(data.Obligations.First(x => x.Id == item.Id));
        else
            ShowObligations(item.Id);
    }

    private static void ReopenIfNeeded(FinanceData d, PaymentObligation item)
    {
        if (item.Status == ObligationStatus.Erledigt && PaymentCalculationService.Remaining(d, item) > 0)
            d.Obligations[d.Obligations.IndexOf(item)] = item with { Status = ObligationStatus.Aktiv, UpdatedAt = DateTime.Now };
    }
}
