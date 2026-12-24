using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Payroll;

public sealed class AdjustmentWriter(ProductionDbContext db, TimeProvider clock)
{
    public async Task<OutputWriteResult> CreateAsync(
        int originalId, int delta, DateOnly workDate, string reason, string actor,
        int? allowedLine, bool enforceSequence, CancellationToken cancellationToken)
    {
        if (delta == 0 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500 || workDate == default)
        {
            return new(null, null, "invalid_adjustment");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await db.PayPeriods.HoldForDate(workDate).AnyAsync(p => p.LockedAt == null, cancellationToken))
        {
            return new(null, null, "open_period_required");
        }

        var source = await (
            from entry in db.OutputEntries.AsNoTracking()
            join sourceBundle in db.Bundles.AsNoTracking() on entry.BundleId equals sourceBundle.Id
            join order in db.WorkOrders.AsNoTracking() on sourceBundle.WorkOrderId equals order.Id
            join operation in db.Operations.AsNoTracking() on entry.OperationId equals operation.Id
            where entry.Id == originalId && (allowedLine == null || order.LineId == allowedLine)
            select new { Entry = entry, Order = order, Operation = operation }).SingleOrDefaultAsync(cancellationToken);

        if (source is null)
        {
            return new(null, null, "not_found");
        }

        var original = source.Entry;
        if (original.AdjustsEntryId is not null)
        {
            return new(null, null, "original_entry_required");
        }

        if (original.Status != OutputStatus.Approved &&
            !await db.PayPeriods.HoldForDate(original.WorkDate).AnyAsync(p => p.LockedAt != null, cancellationToken))
        {
            return new(null, null, "original_not_finalized");
        }

        var bundle = await db.Bundles.FromSql($"""
            SELECT * FROM dbo.Bundles WITH (UPDLOCK, HOLDLOCK) WHERE Id = {original.BundleId}
            """).AsNoTracking().SingleAsync(cancellationToken);

        var earlierAdjustments = await db.OutputEntries.AsNoTracking()
            .Where(x => x.AdjustsEntryId == original.Id)
            .SumAsync(x => (long)x.GoodQuantity, cancellationToken);
        if (original.GoodQuantity + earlierAdjustments + delta < 0)
        {
            return new(null, null, "negative_original_total");
        }

        var route = await db.Operations.AsNoTracking().Where(x => x.ProductId == source.Order.ProductId)
            .OrderBy(x => x.Sequence).Select(x => x.Id).ToListAsync(cancellationToken);
        var index = route.IndexOf(original.OperationId);
        if (index < 0)
        {
            return new(null, null, "operation_not_in_route");
        }

        var totals = await db.OutputEntries.AsNoTracking().Where(x => x.BundleId == bundle.Id)
            .GroupBy(x => x.OperationId)
            .Select(group => new { Operation = group.Key, Quantity = group.Sum(x => (long)x.GoodQuantity) })
            .ToDictionaryAsync(x => x.Operation, x => x.Quantity, cancellationToken);

        var proposedTotal = totals.GetValueOrDefault(original.OperationId) + delta;
        if (proposedTotal < 0 || proposedTotal > bundle.Quantity)
        {
            return new(null, null, "adjustment_outside_bundle_quantity");
        }

        if (enforceSequence &&
            ((index > 0 && proposedTotal > totals.GetValueOrDefault(route[index - 1])) ||
             (index < route.Count - 1 && proposedTotal < totals.GetValueOrDefault(route[index + 1]))))
        {
            return new(null, null, "operation_sequence_violation");
        }

        var adjustment = new OutputEntry
        {
            BundleId = original.BundleId,
            OperationId = original.OperationId,
            WorkerId = original.WorkerId,
            GoodQuantity = delta,
            WorkDate = workDate,
            RecordedBy = actor,
            RecordedAt = clock.GetUtcNow(),
            AdjustsEntryId = original.Id,
            Reason = reason.Trim(),
            ApprovedPieceRate = original.ApprovedPieceRate ?? source.Operation.PieceRate
        };
        db.OutputEntries.Add(adjustment);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(adjustment, source.Order.LineId);
    }
}
