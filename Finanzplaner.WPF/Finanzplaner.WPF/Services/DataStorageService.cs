using System.IO;
using System.Text.Json;

namespace Finanzplaner_Wpf;

public sealed class DataStorageService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public DataStorageService(string path) => Path = path;
    public string Path { get; }
    public string BackupPath => Path + ".bak";
    public string MigrationBackupPath => Path + ".v1.bak";

    public FinanceData Load() => File.Exists(Path) ? Read(Path) :
        File.Exists(BackupPath) ? Read(BackupPath) : FinanceData.CreateDefault();

    public FinanceData Read(string source)
    {
        var data = JsonSerializer.Deserialize<FinanceData>(File.ReadAllText(source), Options);
        if (data is null || data.Version is < 1 or > FinanceData.CurrentVersion)
            throw new InvalidDataException("Die Datei hat ein unbekanntes Finanzplaner-Datenformat.");

        if (data.Income is null || data.Categories is null || data.Expenses is null ||
            data.Obligations is null || data.Payments is null || data.PlannedRepayments is null ||
            data.SavingsGoals is null || data.PortfolioSnapshots is null || data.Wealth is null)
            throw new InvalidDataException("Die Datei enthält unvollständige Finanzdaten.");

        var obligations = data.Obligations.ToDictionary(x => x.Id);
        if (data.Expenses.Select(x => x.Id).Distinct().Count() != data.Expenses.Count ||
            data.Payments.Select(x => x.Id).Distinct().Count() != data.Payments.Count ||
            data.PlannedRepayments.Select(x => x.Id).Distinct().Count() != data.PlannedRepayments.Count ||
            data.Expenses.Any(x => x.Amount < 0 || !Enum.IsDefined(x.Interval) || !Enum.IsDefined(x.Payer) ||
                x.LinkedObligationId is Guid id && !obligations.ContainsKey(id)) ||
            data.Obligations.Any(x => x.PaymentDay is < 1 or > 31 || x.OriginalAmount <= 0 ||
                x.MonthlyInstallment <= 0 || x.InitialPaidAmount < 0 || x.Creditor is null ||
                !Enum.IsDefined(x.Status) || !Enum.IsDefined(x.Payer) || x.AgreedEndDate < x.PaymentStartDate) ||
            data.Payments.Any(x => x.Amount <= 0 || !Enum.IsDefined(x.Type) ||
                !obligations.ContainsKey(x.ObligationId)) ||
            data.PlannedRepayments.Any(x => x.Amount <= 0 || !obligations.ContainsKey(x.ObligationId)) ||
            data.SavingsGoals.Select(x => x.Id).Distinct().Count() != data.SavingsGoals.Count ||
            data.SavingsGoals.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Target <= 0 ||
                x.Saved < 0 || x.MonthlyContribution < 0) ||
            data.PortfolioSnapshots.Select(x => x.Date.Date).Distinct().Count() != data.PortfolioSnapshots.Count ||
            data.PortfolioSnapshots.Any(x => x.Date > DateTime.Today || x.Securities < 0 || x.Cash < 0) ||
            data.Income.Values.Any(x => x < 0) ||
            data.Payments.Any(x => x.PaymentDate.Date > DateTime.Today) ||
            data.Obligations.Any(x =>
            {
                decimal paid = PaymentCalculationService.TotalPaid(data, x);
                return paid > x.OriginalAmount || (x.Status == ObligationStatus.Erledigt && paid != x.OriginalAmount);
            }))
            throw new InvalidDataException("Die Finanzdaten enthalten ungültige Beträge, IDs oder Zuordnungen.");

        WealthDataValidation.Validate(data);
        data.Version = FinanceData.CurrentVersion;
        return data;
    }

    public void Save(FinanceData data, bool preserveBackup = false)
    {
        if (File.Exists(Path) && !File.Exists(MigrationBackupPath))
        {
            // Der Originalstand bleibt auch nach weiteren Speichervorgängen erhalten.
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(Path));
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty(nameof(FinanceData.Version), out var version) &&
                    version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int number) && number == 1)
                    File.Copy(Path, MigrationBackupPath);
            }
            catch (JsonException) when (preserveBackup) { }
        }
        Write(Path, data, preserveBackup ? null : BackupPath);
    }

    public void Export(string destination, FinanceData data)
    {
        string fullPath = System.IO.Path.GetFullPath(destination);
        if (StringComparer.OrdinalIgnoreCase.Equals(fullPath, Path) ||
            StringComparer.OrdinalIgnoreCase.Equals(fullPath, BackupPath) ||
            StringComparer.OrdinalIgnoreCase.Equals(fullPath, MigrationBackupPath))
            throw new InvalidOperationException("Bitte wähle für den Export eine separate Datei.");
        Write(fullPath, data, null);
    }

    private static void Write(string destination, FinanceData data, string? backup)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, data, Options);
                stream.Flush(flushToDisk: true);
            }

            // Die bisherige Datei bleibt bis zum vollständigen Schreiben des neuen Stands erhalten.
            if (File.Exists(destination))
                File.Replace(temporary, destination, backup);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
