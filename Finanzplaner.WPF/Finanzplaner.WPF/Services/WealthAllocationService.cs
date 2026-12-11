namespace Finanzplaner_Wpf;

public sealed record AllocationSource(string Key, string Name, bool Recurring, decimal Amount);
public sealed record AllocationDraft(decimal Budget, IReadOnlyList<AllocationLine> Lines, IReadOnlyList<string> Messages)
{
    public decimal Left => Budget - Lines.Sum(x => x.Amount);
}

public static class WealthAllocationService
{
    public static IEnumerable<ApprovedAllocation> ActiveApprovals(WealthPlan plan, DateTime month) =>
        plan.Approvals.Where(x => x.Recurring ? x.Month <= month : x.Month == month);

    private static decimal Cents(decimal value) => decimal.Floor(value * 100) / 100;

    public static IEnumerable<AllocationSource> Sources(FinanceData data, DateTime month, decimal surplus)
    {
        yield return new("surplus", "Haushaltsüberschuss", true, Math.Max(0, surplus));
        foreach (var item in data.Wealth.Funding.Where(x => x.Recurring ? x.Month <= month : x.Month == month))
            yield return new(item.Id.ToString(), item.Name, item.Recurring, item.Amount);
        var lastPayments = data.Payments.GroupBy(x => x.ObligationId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.PaymentDate));
        foreach (var item in data.Obligations.Where(x => PaymentCalculationService.Remaining(data, x) == 0))
            if (lastPayments.TryGetValue(item.Id, out DateTime paid) && PaymentCalculationService.Month(paid) <= month)
                yield return new($"debt:{item.Id}", $"Entfallene Rate · {item.CreditorName}", true, item.MonthlyInstallment);
    }

    private static decimal Capacity(FinanceData data, AllocationRule rule, DateTime date, decimal budget)
    {
        switch (rule.Target)
        {
            case AllocationTarget.Notgroschen:
                return Math.Max(0, WealthCalculationService.EmergencyTarget(data) -
                    WealthCalculationService.Position(data, date).Reserve);
            case AllocationTarget.Schuldentilgung:
                return data.Obligations.Where(x => x.Status is ObligationStatus.Aktiv or ObligationStatus.Geplant)
                    .Where(x => data.Wealth.Debts.FirstOrDefault(d => d.ObligationId == x.Id)?.AllowExtra != false)
                    .Sum(x => PaymentCalculationService.Remaining(data, x));
            case AllocationTarget.Sparziel:
                var goal = data.SavingsGoals.FirstOrDefault(x => x.Id == rule.TargetId);
                var detail = goal is null ? null : data.Wealth.Goals.GetValueOrDefault(goal.Id);
                return detail?.Status is PlanStatus.Pausiert or PlanStatus.Abgeschlossen ? 0 : goal?.Remaining ?? 0;
            case AllocationTarget.Sparplan:
                return data.Wealth.Investments.Any(x => x.Id == rule.TargetId && x.Status == PlanStatus.Aktiv) ? budget : 0;
            default:
                return budget;
        }
    }

    public static AllocationDraft Propose(FinanceData data, DateTime month, AllocationSource source, decimal surplus,
        int phase, bool critical, DateTime today, ISet<Guid>? excluded = null)
    {
        var warnings = new List<string>();
        var approved = ActiveApprovals(data.Wealth, month).ToArray();
        if (approved.Any(x => x.SourceKey == source.Key))
            return new(0, Array.Empty<AllocationLine>(), new[] { "Für diese Quelle wurde bereits ein Vorschlag bestätigt." });
        if (source.Recurring && data.Wealth.Approvals.Any(x => x.Recurring && x.Month > month))
            return new(0, Array.Empty<AllocationLine>(), new[] { "Es bestehen bereits spätere Daueraufträge. Wähle deren Startmonat oder prüfe die bestehenden Bestätigungen." });
        if (surplus < 0 || critical)
            return new(0, Array.Empty<AllocationLine>(), new[] { "Unterdeckung oder kritische Fälligkeiten haben Vorrang. Es wird kein zusätzlicher Sparbetrag vorgeschlagen." });

        decimal available = source.Recurring
            ? Math.Min(source.Amount, Math.Max(0, surplus - approved.Where(x => x.Recurring).SelectMany(x => x.Lines).Sum(x => x.Amount)))
            : source.Amount;
        decimal budget = Cents(Math.Max(0, available));
        var active = data.Wealth.Rules.Where(x => x.Enabled && (x.Phase is null || x.Phase == phase) &&
            (source.Recurring || x.OneTimeAllowed) && excluded?.Contains(x.Id) != true)
            .OrderBy(x => x.Priority).ThenBy(x => x.Id).ToArray();
        if (active.Length == 0) warnings.Add("Keine passenden aktiven Regeln gefunden.");
        if (active.Where(x => x.Kind == AllocationKind.Prozent).Sum(x => x.Amount) > 100)
            warnings.Add("Die Prozentregeln überschreiten 100 %. Beträge wurden nach Priorität begrenzt.");

        var consumed = approved.SelectMany(x => x.Lines)
            .GroupBy(x => (x.Target, x.TargetId))
            .ToDictionary(x => x.Key, x => x.Sum(line => line.Amount));
        decimal left = budget;
        decimal reusable = 0;
        var lines = new List<AllocationLine>();
        foreach (var rule in active)
        {
            var key = (rule.Target, rule.TargetId);
            decimal cap = Math.Max(0, Capacity(data, rule, today, budget) - consumed.GetValueOrDefault(key));
            decimal desired = rule.Kind == AllocationKind.Prozent ? budget * rule.Amount / 100 : rule.Amount;
            decimal maximum = rule.Maximum ?? budget;
            decimal amount = Cents(Math.Min(left, Math.Min(cap, Math.Min(maximum, Math.Max(rule.Minimum, desired)))));
            if (amount < rule.Minimum || amount <= 0)
            {
                if (cap <= 0) warnings.Add($"„{rule.Name}“: Ziel ist erreicht, inaktiv oder fehlt.");
                else if (rule.Minimum > 0) warnings.Add($"„{rule.Name}“: Mindestbetrag nicht verfügbar.");
                reusable += Cents(Math.Min(desired, maximum));
                continue;
            }

            left -= amount;
            consumed[key] = consumed.GetValueOrDefault(key) + amount;
            lines.Add(new(rule.Id, rule.Name, rule.Target, rule.TargetId, amount));
            if (cap < desired) reusable += Cents(desired - cap);
        }

        // Freigewordene Anteile aus abgeschlossenen Zielen gehen nach Priorität an offene Prozentregeln.
        foreach (var rule in active.Where(x => x.Kind == AllocationKind.Prozent))
        {
            var key = (rule.Target, rule.TargetId);
            int index = lines.FindIndex(x => x.RuleId == rule.Id);
            decimal already = index >= 0 ? lines[index].Amount : 0;
            decimal room = Math.Min((rule.Maximum ?? budget) - already,
                Capacity(data, rule, today, budget) - consumed.GetValueOrDefault(key));
            decimal extra = Cents(Math.Max(0, Math.Min(left, Math.Min(reusable, room))));
            if (extra <= 0 || extra + already < rule.Minimum) continue;
            if (index >= 0) lines[index] = lines[index] with { Amount = already + extra };
            else lines.Add(new(rule.Id, rule.Name, rule.Target, rule.TargetId, extra));
            left -= extra;
            reusable -= extra;
            consumed[key] = consumed.GetValueOrDefault(key) + extra;
        }
        return new(budget, lines, warnings);
    }
}
