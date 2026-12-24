using Microsoft.EntityFrameworkCore;
using XuongSo.Domain.Production;
using XuongSo.Infrastructure.Payroll;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Infrastructure.Production;

public sealed record RecordOutput(
    int BundleId, int OperationId, int WorkerId, int GoodQuantity, int DefectQuantity, DateOnly WorkDate,
    IReadOnlyList<DefectQuantity?>? Defects = null);

public sealed record OutputEdit(int EntryId, byte[] RowVersion);

public sealed record OutputWriteResult(OutputEntry? Entry, int? LineId, string? Error = null,
    IReadOnlyList<DefectQuantity>? Defects = null);

public sealed class OutputWriter(ProductionDbContext db, TimeProvider clock)
{
    public async Task<OutputWriteResult> SaveAsync(
        RecordOutput input,
        OutputEdit? edit,
        string actor,
        int? allowedLineId,
        bool enforceSequence,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await db.PayPeriods.HoldForDate(input.WorkDate).AnyAsync(period => period.LockedAt != null, cancellationToken))
        {
            return new(null, null, "period_locked");
        }

        // Lock this bundle before calculating totals so different entries cannot race past the quota.
        var bundle = await db.Bundles
            .FromSql($"SELECT * FROM dbo.Bundles WITH (UPDLOCK, HOLDLOCK) WHERE Id = {input.BundleId}")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (bundle is null)
        {
            return new(null, null, "not_found");
        }

        var order = await db.WorkOrders.AsNoTracking()
            .SingleAsync(x => x.Id == bundle.WorkOrderId, cancellationToken);
        if (allowedLineId is int lineId && lineId != order.LineId)
        {
            return new(null, null, "not_found");
        }

        OutputEntry? entry = null;
        if (edit is not null)
        {
            entry = await db.OutputEntries.SingleOrDefaultAsync(
                x => x.Id == edit.EntryId && x.BundleId == bundle.Id, cancellationToken);
            if (entry is null)
            {
                return new(null, null, "not_found");
            }

            if (!entry.RowVersion.AsSpan().SequenceEqual(edit.RowVersion))
            {
                return new(null, null, "stale_version");
            }

            if (entry.AdjustsEntryId is not null)
            {
                return new(null, null, "immutable_adjustment");
            }

            if (entry.Status == OutputStatus.Approved)
            {
                return new(null, null, "approved_entry");
            }

            if (entry.OperationId != input.OperationId || entry.WorkDate != input.WorkDate)
            {
                return new(null, null, "immutable_output_fields");
            }
        }

        var operations = await db.Operations.AsNoTracking().Where(x => x.ProductId == order.ProductId)
            .OrderBy(x => x.Sequence).Select(x => x.Id).ToListAsync(cancellationToken);
        var operationIndex = operations.IndexOf(input.OperationId);
        if (operationIndex < 0)
        {
            return new(null, null, "operation_not_in_route");
        }

        var worker = await db.Workers.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == input.WorkerId, cancellationToken);
        if (worker is null)
        {
            return new(null, null, "worker_not_found");
        }

        var excludedId = entry?.Id ?? 0;
        var totals = await db.OutputEntries.AsNoTracking()
            .Where(x => x.BundleId == bundle.Id && x.Id != excludedId)
            .GroupBy(x => x.OperationId)
            .Select(group => new { OperationId = group.Key, Good = group.Sum(x => x.GoodQuantity) })
            .ToDictionaryAsync(x => x.OperationId, x => x.Good, cancellationToken);

        int? previous = operationIndex == 0 ? null : totals.GetValueOrDefault(operations[operationIndex - 1]);
        int? next = operationIndex == operations.Count - 1 ? null : totals.GetValueOrDefault(operations[operationIndex + 1]);
        var violation = OutputRules.Validate(
            input.GoodQuantity, input.DefectQuantity, totals.GetValueOrDefault(input.OperationId),
            bundle.Quantity, previous, next, worker.IsActive, worker.LineId, order.LineId, enforceSequence);
        if (violation is not null)
        {
            return new(null, null, violation.Value.ToString());
        }

        List<DefectEntry> currentDefects = entry is null ? [] : await db.Set<DefectEntry>()
            .Where(x => x.OutputEntryId == excludedId).ToListAsync(cancellationToken);
        var defects = ValidateDefects(input, currentDefects, entry?.DefectQuantity ?? 0);
        if (defects is null)
        {
            return new(null, null, "invalid_defect_breakdown");
        }

        if (entry is null)
        {
            entry = new OutputEntry
            {
                BundleId = bundle.Id,
                OperationId = input.OperationId,
                WorkDate = input.WorkDate,
                RecordedBy = actor,
                RecordedAt = clock.GetUtcNow()
            };
            db.OutputEntries.Add(entry);
        }

        entry.WorkerId = input.WorkerId;
        entry.GoodQuantity = input.GoodQuantity;
        entry.DefectQuantity = input.DefectQuantity;
        if (edit is not null)
        {
            // Changing only the defect code distribution must also advance the output's row version.
            db.Entry(entry).Property(x => x.DefectQuantity).IsModified = true;
        }

        foreach (var prior in currentDefects)
        {
            prior.Quantity = defects.GetValueOrDefault(prior.DefectCode);
        }

        var existingCodes = currentDefects.Select(x => x.DefectCode).ToHashSet(StringComparer.Ordinal);
        foreach (var (code, quantity) in defects)
        {
            if (!existingCodes.Contains(code))
            {
                db.Set<DefectEntry>().Add(new DefectEntry
                {
                    OutputEntry = entry,
                    DefectCode = code,
                    Quantity = quantity
                });
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(null, null, "stale_version");
        }

        return new(entry, order.LineId, Defects: defects.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new DefectQuantity(x.Key, x.Value)).ToArray());
    }

    private static Dictionary<string, int>? ValidateDefects(
        RecordOutput input, IReadOnlyList<DefectEntry> currentDefects, int previousDefectQuantity)
    {
        if (input.Defects is null && input.DefectQuantity == previousDefectQuantity)
        {
            return currentDefects.Where(x => x.Quantity > 0)
                .ToDictionary(x => x.DefectCode, x => x.Quantity, StringComparer.Ordinal);
        }

        var proposed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var defect in input.Defects ?? [])
        {
            var code = defect?.DefectCode?.Trim().ToUpperInvariant();
            if (code is null || code.Length is 0 or > 60 || code.Any(char.IsControl) || defect is not { Quantity: > 0 } ||
                !proposed.TryAdd(code, defect.Quantity))
            {
                return null;
            }
        }

        return proposed.Values.Sum(quantity => (long)quantity) == input.DefectQuantity ? proposed : null;
    }
}
