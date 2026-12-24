using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using XuongSo.Domain.Production;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Reporting;

public sealed record WorkOrderStatusChange(int WorkOrderId, int LineId, WorkOrderStatus Status);

public sealed class ReportingRefresh(ProductionDbContext db, TimeProvider clock, TimeZoneInfo timeZone)
{
    public async Task RefreshHourlyAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        const string sql = """
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = N'XuongSo.HourlyOutput', @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @lockResult < 0
                THROW 50010, 'Hourly output refresh could not acquire its lock.', 1;

            SELECT COALESCE(production.LineId, staffing.LineId) AS LineId,
                   COALESCE(production.Hour, staffing.Hour) AS Hour,
                   COALESCE(production.GoodQuantity, 0) AS GoodQuantity,
                   COALESCE(production.EarnedMinutes, 0) AS EarnedMinutes,
                   COALESCE(staffing.Headcount, 0) AS Headcount,
                   staffing.WorkingMinutes
            INTO #HourlySnapshot
            FROM dbo.vw_HourlyOutput AS production
            FULL JOIN dbo.LineStaffing AS staffing ON staffing.LineId = production.LineId AND staffing.Hour = production.Hour;
            CREATE UNIQUE CLUSTERED INDEX IX_HourlySnapshot ON #HourlySnapshot(LineId, Hour);

            UPDATE currentTotal
            SET GoodQuantity = snapshot.GoodQuantity,
                EarnedMinutes = snapshot.EarnedMinutes,
                Headcount = snapshot.Headcount,
                WorkingMinutes = snapshot.WorkingMinutes
            FROM dbo.HourlyOutput AS currentTotal
            INNER JOIN #HourlySnapshot AS snapshot ON snapshot.LineId = currentTotal.LineId
                AND snapshot.Hour = currentTotal.Hour
            WHERE currentTotal.GoodQuantity <> snapshot.GoodQuantity
               OR currentTotal.EarnedMinutes <> snapshot.EarnedMinutes
               OR currentTotal.Headcount <> snapshot.Headcount
               OR currentTotal.WorkingMinutes IS DISTINCT FROM snapshot.WorkingMinutes;

            INSERT dbo.HourlyOutput (LineId, Hour, GoodQuantity, EarnedMinutes, Headcount, WorkingMinutes)
            SELECT snapshot.LineId, snapshot.Hour, snapshot.GoodQuantity, snapshot.EarnedMinutes, snapshot.Headcount, snapshot.WorkingMinutes
            FROM #HourlySnapshot AS snapshot
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.HourlyOutput AS currentTotal
                WHERE currentTotal.LineId = snapshot.LineId AND currentTotal.Hour = snapshot.Hour
            );

            DELETE currentTotal
            FROM dbo.HourlyOutput AS currentTotal
            WHERE NOT EXISTS (
                SELECT 1 FROM #HourlySnapshot AS snapshot
                WHERE snapshot.LineId = currentTotal.LineId AND snapshot.Hour = currentTotal.Hour
            );
            DROP TABLE #HourlySnapshot;
            """;

        await db.Database.GetDbConnection().ExecuteAsync(new CommandDefinition(
            sql, transaction: transaction.GetDbTransaction(), cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkOrderStatusChange>> RefreshOrderRiskAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var pending = await db.WorkOrders.FromSql($"""
            SELECT * FROM dbo.WorkOrders WITH (UPDLOCK)
            """).ToListAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return [];
        }

        var routes = (await (
            from productId in db.WorkOrders.AsNoTracking()
                .Select(order => order.ProductId).Distinct()
            join operation in db.Operations.AsNoTracking() on productId equals operation.ProductId
            select new { operation.ProductId, operation.Sequence }).ToListAsync(cancellationToken))
            .ToLookup(x => x.ProductId, x => x.Sequence);

        var output = (await (
            from entry in db.OutputEntries.AsNoTracking()
            join bundle in db.Bundles.AsNoTracking() on entry.BundleId equals bundle.Id
            join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
            join operation in db.Operations.AsNoTracking() on entry.OperationId equals operation.Id
            where entry.WorkDate <= today
            group entry by new { order.Id, operation.Sequence, entry.WorkDate } into recorded
            select new
            {
                OrderId = recorded.Key.Id,
                Output = new OperationOutput(recorded.Key.Sequence, recorded.Key.WorkDate,
                    recorded.Sum(x => x.GoodQuantity))
            }).ToListAsync(cancellationToken)).ToLookup(x => x.OrderId, x => x.Output);

        var changes = new List<WorkOrderStatusChange>();
        foreach (var order in pending)
        {
            var sequences = routes[order.ProductId].ToArray();
            if (sequences.Length == 0)
            {
                continue;
            }

            var actual = output[order.Id];
            if (order.Status == WorkOrderStatus.New && order.DueDate > today && !actual.Any())
            {
                continue;
            }

            var progress = WorkOrderProgress.Calculate(order.Quantity, sequences, actual, today, order.DueDate);
            var status = progress.FinishedQuantity >= order.Quantity
                ? WorkOrderStatus.Completed
                : progress.AtRisk ? WorkOrderStatus.AtRisk : WorkOrderStatus.InProgress;
            if (order.Status != status)
            {
                order.Status = status;
                changes.Add(new(order.Id, order.LineId, status));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changes;
    }
}
