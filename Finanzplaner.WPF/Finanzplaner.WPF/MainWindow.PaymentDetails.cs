using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private sealed record PlanRow(string Date, string Amount, string Balance, string Status);
    private sealed record BookingRow(PaymentTransaction Item, string Date, string Amount, string Type);
    private sealed record SpecialRow(PlannedRepayment Item, string Date, string Amount);

    private void ShowObligationDetail(PaymentObligation item)
    {
        var panel = OpenPage(item.CreditorName, "Zahlungsplan, Buchungen und Gläubigerinformationen");
        AddButton(Actions(panel), "Zur Übersicht", () => ShowObligations(item.Id));
        var creditor = item.Creditor;
        foreach (var (label, text) in new[]
        {
            ("Aktenzeichen", item.ReferenceNumber), ("Beschreibung", item.Description),
            ("Ansprechpartner", creditor.Contact), ("Anschrift", creditor.Address), ("Telefon", creditor.Phone),
            ("E-Mail", creditor.Email), ("IBAN", creditor.Iban), ("Verwendungszweck", creditor.Purpose),
            ("Vertragsnummer", creditor.ContractNumber), ("Bemerkungen", item.Notes)
        })
            if (!string.IsNullOrWhiteSpace(text))
                Caption(panel, $"{label} · {text}");

        Caption(panel, $"Vereinbartes Zahlungsende · {Date(item.AgreedEndDate)}");
        Caption(panel, $"Vor Erfassung gezahlt · {Money(item.InitialPaidAmount)}");
        Caption(panel, "Zahlungsplan als Prognose für den vereinbarten Gesamtbetrag. Zukünftige Zinsen und Gebühren sind nicht eingerechnet.");
        var projection = PaymentCalculationService.Project(data, item, DateTime.Today);
        var actual = data.Payments.Where(x => x.ObligationId == item.Id)
            .OrderBy(x => x.PaymentDate).ThenBy(x => x.CreatedAt).ToArray();
        decimal balance = item.OriginalAmount - item.InitialPaidAmount;
        var historical = actual.Select(x =>
        {
            balance -= x.Amount;
            string description = x.Type == PaymentType.Sondertilgung ? "Bezahlt · Sondertilgung" : "Bezahlt · Reguläre Rate";
            return new PlanRow(Date(x.PaymentDate), Money(x.Amount), Money(balance), description);
        }).ToList();
        var projectedRows = projection.Rates.Select(x => (x.Date, Row:
            new PlanRow(Date(x.Date), Money(x.Amount), Money(x.Remaining), x.Status)))
            .Concat(projection.Specials.Select(x => (x.Date, Row: new PlanRow(
                Date(x.Date), Money(x.Amount), Money(x.Remaining), "Geplante Sondertilgung"))))
            .OrderBy(x => x.Date).Select(x => x.Row);
        var plan = historical.Concat(projectedRows).ToArray();
        var planTable = Table(panel, plan, ("Fälligkeit / Buchung", "Date"), ("Betrag", "Amount"),
            ("Restschuld danach", "Balance"), ("Status", "Status"));
        var style = new Style(typeof(DataGridRow));
        var overdue = new DataTrigger { Binding = new Binding("Status"), Value = "Überfällig" };
        overdue.Setters.Add(new Setter(Control.ForegroundProperty, Red));
        overdue.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
        style.Triggers.Add(overdue);
        planTable.RowStyle = style;

        SectionTitle(panel, "Zahlungshistorie");
        var bookingActions = Actions(panel);
        var bookings = Table(panel, actual.Select(x => new BookingRow(x, Date(x.PaymentDate), Money(x.Amount),
            x.Type == PaymentType.ReguläreRate ? "Reguläre Rate" : "Sondertilgung")).ToArray(),
            ("Buchungsdatum", "Date"), ("Betrag", "Amount"), ("Zahlungsart", "Type"), ("Notizen", "Item.Notes"));
        AddButton(bookingActions, "Zahlung korrigieren", () =>
        {
            if (bookings.SelectedItem is BookingRow row)
                EditPayment(item, row.Item.Type, original: row.Item, detail: true);
            else
                Error("Bitte wähle eine Zahlung aus.");
        });
        AddButton(bookingActions, "Zahlung löschen", () =>
        {
            if (bookings.SelectedItem is not BookingRow row)
            {
                Error("Bitte wähle eine Zahlung aus.");
                return;
            }

            if (Confirm($"Zahlung über {row.Amount} vom {row.Date} löschen?") && Change(d =>
            {
                d.Payments.Remove(row.Item);
                ReopenIfNeeded(d, item);
            }))
                ShowObligationDetail(data.Obligations.First(x => x.Id == item.Id));
        }, Red);

        SectionTitle(panel, "Geplante Sondertilgungen");
        var specialActions = Actions(panel);
        var specialTable = Table(panel, data.PlannedRepayments.Where(x => x.ObligationId == item.Id)
            .OrderBy(x => x.Date).Select(x => new SpecialRow(x, Date(x.Date), Money(x.Amount))).ToArray(),
            ("Termin", "Date"), ("Betrag", "Amount"));
        AddButton(specialActions, "+ Sondertilgung planen", () => EditSpecial(item, null), Green);
        AddButton(specialActions, "Bearbeiten", () =>
        {
            if (specialTable.SelectedItem is SpecialRow row)
                EditSpecial(item, row.Item);
            else
                Error("Bitte wähle eine geplante Sondertilgung aus.");
        });
        AddButton(specialActions, "Als Zahlung erfassen", () =>
        {
            if (specialTable.SelectedItem is SpecialRow row)
                EditPayment(item, PaymentType.Sondertilgung,
                    suggestedAmount: Math.Min(row.Item.Amount, PaymentCalculationService.Remaining(data, item)),
                    plan: row.Item, detail: true);
            else
                Error("Bitte wähle eine geplante Sondertilgung aus.");
        });
        AddButton(specialActions, "Planung löschen", () =>
        {
            if (specialTable.SelectedItem is SpecialRow row)
            {
                if (Confirm("Diese geplante Sondertilgung löschen?") && Change(d => d.PlannedRepayments.Remove(row.Item)))
                    ShowObligationDetail(item);
            }
            else
                Error("Bitte wähle eine geplante Sondertilgung aus.");
        }, Red);
    }

    private void EditSpecial(PaymentObligation item, PlannedRepayment? original)
    {
        const string date = "Geplanter Termin", amount = "Betrag";
        Edit("Sondertilgung planen", form =>
        {
            form.Date(date, original?.Date ?? DateTime.Today.AddMonths(1));
            form.Text(amount, (original?.Amount ?? 0).ToString("N2"));
        }, form =>
        {
            DateTime day = form.RequiredDate(date);
            decimal value = form.Amount(amount, positive: true);
            if (day < DateTime.Today)
                throw new FormatException("Wähle heute oder einen zukünftigen Termin.");
            if (value > PaymentCalculationService.Remaining(data, item))
                throw new FormatException("Die geplante Sondertilgung darf die aktuelle Restschuld nicht überschreiten.");

            var planned = new PlannedRepayment(original?.Id ?? Guid.NewGuid(), item.Id, day, value);
            return Change(d =>
            {
                if (original is null)
                    d.PlannedRepayments.Add(planned);
                else
                    d.PlannedRepayments[d.PlannedRepayments.IndexOf(original)] = planned;
            });
        });
        ShowObligationDetail(item);
    }
}
