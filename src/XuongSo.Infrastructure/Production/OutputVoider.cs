using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Payroll;

namespace XuongSo.Infrastructure.Production;

public sealed class OutputVoider(ProductionDbContext db)
{
    public async Task<OutputWriteResult> VoidAsync(int entryId, int? scope, string reason, bool enforceSequence,
        CancellationToken cancellationToken)
    {
        var target = await (
            from entry in db.OutputEntries.AsNoTracking()
            join bundle in db.Bundles.AsNoTracking() on entry.BundleId equals bundle.Id
            join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
            join operation in db.Operations.AsNoTracking() on entry.OperationId equals operation.Id
            where entry.Id == entryId && (scope == null || order.LineId == scope)
            select new { entry.BundleId, entry.WorkDate, order.LineId, order.ProductId, operation.Sequence })
            .SingleOrDefaultAsync(cancellationToken);
        if (target is null)
        {
            return new(null, null, "not_found");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.PayPeriods.HoldForDate(target.WorkDate).AnyAsync(p => p.LockedAt != null, cancellationToken))
        {
            return new(null, null, "period_locked");
        }

        await db.Bundles.FromSql($"""
            SELECT * FROM dbo.Bundles WITH (UPDLOCK, HOLDLOCK) WHERE Id = {target.BundleId}
            """).AsNoTracking().SingleAsync(cancellationToken);

        var current = await db.OutputEntries.SingleOrDefaultAsync(x => x.Id == entryId, cancellationToken);
        if (current is null)
        {
            return new(null, null, "not_found");
        }

        if (current.Status == OutputStatus.Approved || current.AdjustsEntryId != null)
        {
            return new(null, null, "immutable_entry");
        }

        var remaining = await db.OutputEntries.Where(x =>
            x.BundleId == current.BundleId && x.OperationId == current.OperationId && x.Id != current.Id)
            .SumAsync(x => (long)x.GoodQuantity, cancellationToken);
        if (remaining < 0)
        {
            return new(null, null, "negative_operation_total");
        }

        if (enforceSequence)
        {
            var next = await db.Operations.Where(x => x.ProductId == target.ProductId && x.Sequence > target.Sequence)
                .OrderBy(x => x.Sequence).Select(x => (int?)x.Id).FirstOrDefaultAsync(cancellationToken);
            if (next is int operationId && await db.OutputEntries.Where(x =>
                    x.BundleId == current.BundleId && x.OperationId == operationId)
                .SumAsync(x => (long)x.GoodQuantity, cancellationToken) > remaining)
            {
                return new(null, null, "operation_sequence_violation");
            }
        }

        current.IsVoided = true;
        current.VoidReason = reason;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(current, target.LineId);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(null, null, "stale_version");
        }
    }
}
