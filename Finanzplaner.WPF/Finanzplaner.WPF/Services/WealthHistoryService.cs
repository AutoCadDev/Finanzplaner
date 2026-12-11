namespace Finanzplaner_Wpf;

public static class WealthHistoryService
{
    public static IEnumerable<MonthClose> Latest(IEnumerable<MonthClose> records) =>
        records.GroupBy(x => x.Month).Select(g => g.OrderBy(x => x.Recorded).Last()).OrderBy(x => x.Month);

    public static decimal Variance(MonthClose record) =>
        (record.ActualIncome - record.ActualCosts) - (record.PlanIncome - record.PlanCosts);

    public static readonly IReadOnlyList<string> Checklist = new[]
    {
        "Einnahmen kontrolliert", "Ausgaben kontrolliert", "Kreditraten überprüft",
        "Restschulden aktualisiert", "Kontostände aktualisiert", "Depotwerte aktualisiert",
        "Sparpläne kontrolliert", "Rücklagen überprüft", "Soll/Ist-Abweichung geprüft",
        "Sparbeträge für den Folgemonat berechnet"
    };
}
