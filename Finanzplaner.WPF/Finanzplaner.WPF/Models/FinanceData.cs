using System.Text.Json.Serialization;

namespace Finanzplaner_Wpf;

public enum PaymentInterval { Einmalig, Monatlich, Vierteljährlich, Halbjährlich, Jährlich }
public enum ObligationStatus { Geplant, Aktiv, Pausiert, Erledigt, Archiviert }
public enum PaymentType { ReguläreRate, Sondertilgung }
public enum Payer { Unassigned, Ben, Janett, JointAccount }

public sealed record Expense(Guid Id, string Name, string Category, decimal Amount,
    PaymentInterval Interval, DateTime NextDueDate, bool IsActive, string Notes,
    Guid? LinkedObligationId = null, Payer Payer = Payer.Unassigned);

public sealed record CreditorDetails(string Contact, string Address, string Phone,
    string Email, string Iban, string Purpose, string ContractNumber);

public sealed record PaymentObligation(Guid Id, string CreditorName, string ReferenceNumber,
    string Description, decimal OriginalAmount, decimal InitialPaidAmount, decimal MonthlyInstallment,
    DateTime PaymentStartDate, int PaymentDay, DateTime? AgreedEndDate, ObligationStatus Status,
    string Notes, CreditorDetails Creditor, DateTime CreatedAt, DateTime UpdatedAt,
    DateTime? ResumeFrom = null, Payer Payer = Payer.Unassigned);

public sealed record PaymentTransaction(Guid Id, Guid ObligationId, DateTime PaymentDate,
    decimal Amount, PaymentType Type, string Notes, DateTime CreatedAt);

public sealed record PlannedRepayment(Guid Id, Guid ObligationId, DateTime Date, decimal Amount);

public sealed record SavingsGoal(Guid Id, string Name, decimal Target, decimal Saved,
    decimal MonthlyContribution, DateTime? TargetDate)
{
    [JsonIgnore]
    public decimal Remaining => Math.Max(0, Target - Saved);
    [JsonIgnore]
    public decimal Progress => Target > 0 ? Math.Min(Saved, Target) / Target * 100 : 0;
}

public sealed record PortfolioSnapshot(DateTime Date, decimal Securities, decimal Cash)
{
    [JsonIgnore]
    public decimal Total => Securities + Cash;
}

public sealed class FinanceData
{
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;
    public Dictionary<string, decimal> Income { get; set; } = new();
    public List<string> Categories { get; set; } = new()
    {
        "Wohnen", "Energie", "Kommunikation", "Versicherungen", "Mobilität", "Lebensmittel",
        "Kinder und Familie", "Freizeit", "Gesundheit", "Abonnements", "Sonstiges"
    };
    public List<Expense> Expenses { get; set; } = new();
    public List<PaymentObligation> Obligations { get; set; } = new();
    public List<PaymentTransaction> Payments { get; set; } = new();
    public List<PlannedRepayment> PlannedRepayments { get; set; } = new();
    public List<SavingsGoal> SavingsGoals { get; set; } = new();
    public List<PortfolioSnapshot> PortfolioSnapshots { get; set; } = new();
    public WealthPlan Wealth { get; set; } = new();
    public int ForecastMonths { get; set; } = 12;

    public static FinanceData CreateDefault()
    {
        var data = new FinanceData();
        (string Name, string Category)[] defaults =
        {
            ("Miete", "Wohnen"), ("Strom", "Energie"), ("Internet", "Kommunikation"),
            ("Handys", "Kommunikation"), ("Lebensmittel", "Lebensmittel"), ("Drogerie", "Gesundheit"),
            ("Tanken", "Mobilität"), ("Versicherungen", "Versicherungen"), ("Kredit 1", "Sonstiges"),
            ("Dispo Bank", "Sonstiges"), ("Amazon", "Sonstiges"), ("Netflix", "Abonnements"),
            ("Disney+", "Abonnements"), ("GEZ", "Wohnen"), ("Spotify", "Abonnements"),
            ("Autoleasing", "Mobilität"), ("Kindergarten", "Kinder und Familie"), ("Klarna", "Sonstiges")
        };
        data.Expenses.AddRange(defaults.Select(item => new Expense(Guid.NewGuid(), item.Name,
            item.Category, 0, PaymentInterval.Monatlich, DateTime.Today, true, "")));
        return data;
    }
}
