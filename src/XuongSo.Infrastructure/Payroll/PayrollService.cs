using Microsoft.EntityFrameworkCore;
using XuongSo.Domain.Payroll;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Payroll;

public sealed record PayslipLine(
    int EntryId, int BundleId, string BundleQrCode, int OperationId, string OperationName, DateOnly WorkDate,
    int GoodQuantity, decimal PieceRate, int? AdjustsEntryId, string? Reason)
{
    public decimal Amount => PiecePay.Calculate(GoodQuantity, PieceRate);
}

public sealed record Payslip(int PeriodId, int WorkerId, IReadOnlyList<PayslipLine> Lines)
{
    public decimal Total => Lines.Sum(line => line.Amount);
}

public sealed class PayrollService(ProductionDbContext db, TimeProvider clock)
{
    public async Task<PayPeriod?> CreatePeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var overlaps = await db.PayPeriods.FromSql($"""
            SELECT * FROM dbo.PayPeriods WITH (UPDLOCK, HOLDLOCK)
            WHERE FromDate <= {to} AND ToDate >= {from}
            """).AnyAsync(cancellationToken);
        if (overlaps)
        {
            return null;
        }

        var period = new PayPeriod { FromDate = from, ToDate = to };
        db.PayPeriods.Add(period);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return period;
    }

    public async Task<string?> LockPeriodAsync(int id, string actor, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var period = await db.PayPeriods.FromSql($"""
            SELECT * FROM dbo.PayPeriods WITH (XLOCK, HOLDLOCK) WHERE Id = {id}
            """).SingleOrDefaultAsync(cancellationToken);
        if (period is null)
        {
            return "not_found";
        }

        if (period.LockedAt is null)
        {
            var hasUnapprovedOutput = await db.OutputEntries.AnyAsync(entry =>
                entry.WorkDate >= period.FromDate && entry.WorkDate <= period.ToDate &&
                entry.Status == OutputStatus.Open, cancellationToken);
            if (hasUnapprovedOutput)
            {
                return "unapproved_output";
            }

            period.LockedAt = clock.GetUtcNow();
            period.LockedBy = actor;
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<(int Count, string? Error)> ApproveDayAsync(
        DateOnly date, int lineId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.PayPeriods.HoldForDate(date).AnyAsync(p => p.LockedAt != null, cancellationToken))
        {
            return (0, "period_locked");
        }

        // Freeze each rate at approval. Adjustment rates are copied from their original entries.
        var rows = await (
            from entry in db.OutputEntries
            join bundle in db.Bundles on entry.BundleId equals bundle.Id
            join order in db.WorkOrders on bundle.WorkOrderId equals order.Id
            join operation in db.Operations on entry.OperationId equals operation.Id
            where entry.WorkDate == date && order.LineId == lineId && entry.Status == OutputStatus.Open
            select new { Entry = entry, operation.PieceRate }).ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            row.Entry.ApprovedPieceRate ??= row.PieceRate;
            row.Entry.Status = OutputStatus.Approved;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (rows.Count, null);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (0, "stale_output");
        }
    }

    public async Task<Payslip?> GetPayslipAsync(int periodId, int workerId, CancellationToken cancellationToken)
    {
        var period = await db.PayPeriods.AsNoTracking().SingleOrDefaultAsync(p => p.Id == periodId, cancellationToken);
        if (period is null || !await db.Workers.AnyAsync(x => x.Id == workerId, cancellationToken))
        {
            return null;
        }

        var lines = await (
            from entry in db.OutputEntries.AsNoTracking()
            join bundle in db.Bundles.AsNoTracking() on entry.BundleId equals bundle.Id
            join operation in db.Operations.AsNoTracking() on entry.OperationId equals operation.Id
            where entry.WorkerId == workerId && entry.WorkDate >= period.FromDate && entry.WorkDate <= period.ToDate
                && entry.Status == OutputStatus.Approved && entry.ApprovedPieceRate != null
            orderby entry.WorkDate, entry.Id
            select new PayslipLine(entry.Id, bundle.Id, bundle.QrCode, operation.Id, operation.Name,
                entry.WorkDate, entry.GoodQuantity, entry.ApprovedPieceRate!.Value, entry.AdjustsEntryId, entry.Reason))
            .ToListAsync(cancellationToken);

        return new Payslip(periodId, workerId, lines);
    }
}
