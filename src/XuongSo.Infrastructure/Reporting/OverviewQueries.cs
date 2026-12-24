using System.Data;
using Dapper;
using Microsoft.EntityFrameworkCore;
using XuongSo.Domain.Production;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Reporting;

public sealed record OverviewLine(int Id, string Name);

public sealed record OverviewDay(
    int LineId, DateOnly Date, long FinishedQuantity, long GoodQuantity, long DefectQuantity, decimal? Efficiency);

public sealed record OverviewOrder(
    int Id, string Code, string ProductName, string LineName, int Quantity, int FinishedQuantity,
    DateOnly DueDate, decimal DailyPace, decimal RequiredPace, string Status);

public sealed record OverviewDefect(string DefectCode, long Quantity, decimal CumulativePercent);

public sealed record OverviewActivity(
    int Id, DateTimeOffset RecordedAt, string LineName, string OrderCode, string OperationName,
    string WorkerName, int GoodQuantity, int DefectQuantity);

public sealed record OverviewReport(
    DateOnly Date, IReadOnlyList<OverviewLine> Lines, IReadOnlyList<OverviewDay> Days,
    IReadOnlyList<OverviewOrder> Orders, IReadOnlyList<OverviewDefect> Defects,
    IReadOnlyList<OverviewActivity> Activity);

public sealed class OverviewQueries(ProductionDbContext db, ReportQueries reports)
{
    private const int PaceDays = 3;

    public async Task<OverviewReport> GetAsync(
        DateOnly today, int days, int? lineId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT Id, Name FROM dbo.Lines WHERE @LineId IS NULL OR Id = @LineId ORDER BY Id;

            SELECT orders.LineId, entry.WorkDate,
                   SUM(CONVERT(bigint, CASE WHEN operation.Sequence = route.LastSequence THEN entry.GoodQuantity ELSE 0 END))
                       AS FinishedQuantity,
                   SUM(CONVERT(bigint, entry.GoodQuantity)) AS GoodQuantity,
                   SUM(CONVERT(bigint, entry.DefectQuantity)) AS DefectQuantity
            FROM dbo.OutputEntries AS entry
            INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
            INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
            INNER JOIN dbo.Operations AS operation ON operation.Id = entry.OperationId
            INNER JOIN (SELECT ProductId, MAX(Sequence) AS LastSequence FROM dbo.Operations GROUP BY ProductId) AS route
                ON route.ProductId = orders.ProductId
            WHERE entry.IsVoided = 0 AND entry.WorkDate BETWEEN @From AND @Today
              AND (@LineId IS NULL OR orders.LineId = @LineId)
            GROUP BY orders.LineId, entry.WorkDate
            ORDER BY entry.WorkDate, orders.LineId;

            SELECT orders.Id, orders.Code, product.Name AS ProductName, line.Name AS LineName, orders.Quantity,
                   orders.DueDate, orders.Status, route.LastSequence
            FROM dbo.WorkOrders AS orders
            INNER JOIN dbo.Products AS product ON product.Id = orders.ProductId
            INNER JOIN dbo.Lines AS line ON line.Id = orders.LineId
            INNER JOIN (SELECT ProductId, MAX(Sequence) AS LastSequence FROM dbo.Operations GROUP BY ProductId) AS route
                ON route.ProductId = orders.ProductId
            WHERE @LineId IS NULL OR orders.LineId = @LineId
            ORDER BY orders.DueDate, orders.Id;

            SELECT bundle.WorkOrderId, entry.WorkDate, SUM(entry.GoodQuantity) AS GoodQuantity
            FROM dbo.OutputEntries AS entry
            INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
            INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
            INNER JOIN dbo.Operations AS operation ON operation.Id = entry.OperationId
            WHERE entry.IsVoided = 0 AND entry.WorkDate <= @Today AND (@LineId IS NULL OR orders.LineId = @LineId)
              AND operation.Sequence = (SELECT MAX(Sequence) FROM dbo.Operations WHERE ProductId = orders.ProductId)
            GROUP BY bundle.WorkOrderId, entry.WorkDate;

            SELECT defect.DefectCode, SUM(CONVERT(bigint, defect.Quantity)) AS Quantity
            FROM dbo.DefectEntries AS defect
            INNER JOIN dbo.OutputEntries AS entry ON entry.Id = defect.OutputEntryId
            INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
            INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
            WHERE entry.IsVoided = 0 AND defect.Quantity > 0 AND entry.WorkDate BETWEEN @From AND @Today
              AND (@LineId IS NULL OR orders.LineId = @LineId)
            GROUP BY defect.DefectCode
            ORDER BY SUM(CONVERT(bigint, defect.Quantity)) DESC, defect.DefectCode;

            SELECT TOP (8) entry.Id, entry.RecordedAt, line.Name AS LineName, orders.Code AS OrderCode,
                   operation.Name AS OperationName, worker.Name AS WorkerName, entry.GoodQuantity, entry.DefectQuantity
            FROM dbo.OutputEntries AS entry
            INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
            INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
            INNER JOIN dbo.Lines AS line ON line.Id = orders.LineId
            INNER JOIN dbo.Operations AS operation ON operation.Id = entry.OperationId
            INNER JOIN dbo.Workers AS worker ON worker.Id = entry.WorkerId
            WHERE entry.IsVoided = 0 AND (@LineId IS NULL OR orders.LineId = @LineId)
            ORDER BY entry.Id DESC;
            """;
        var from = today.AddDays(1 - days);
        var parameters = new DynamicParameters();
        parameters.Add("From", from.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("Today", today.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("LineId", lineId, DbType.Int32);

        List<OverviewLine> lines;
        List<DayRow> output;
        List<OrderRow> orders;
        ILookup<int, FinishedRow> finished;
        List<DefectRow> defects;
        List<OverviewActivity> activity;
        await using (var results = await db.Database.GetDbConnection().QueryMultipleAsync(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)))
        {
            lines = (await results.ReadAsync<OverviewLine>()).AsList();
            output = (await results.ReadAsync<DayRow>()).AsList();
            orders = (await results.ReadAsync<OrderRow>()).AsList();
            finished = (await results.ReadAsync<FinishedRow>()).ToLookup(row => row.WorkOrderId);
            defects = (await results.ReadAsync<DefectRow>()).AsList();
            activity = (await results.ReadAsync<OverviewActivity>()).AsList();
        }

        var efficiency = (await reports.GetEfficiencyAsync(from, today, lineId, cancellationToken)).Daily
            .ToDictionary(day => (day.LineId, day.Date), day => day.Efficiency);
        var totalDefects = defects.Sum(defect => defect.Quantity);
        long cumulative = 0;

        return new OverviewReport(today, lines,
            output.Select(row =>
            {
                var date = DateOnly.FromDateTime(row.WorkDate);
                return new OverviewDay(row.LineId, date, row.FinishedQuantity, row.GoodQuantity, row.DefectQuantity,
                    efficiency.GetValueOrDefault((row.LineId, date)));
            }).ToArray(),
            orders.Select(order => Forecast(order, finished[order.Id], today)).ToArray(),
            defects.Select(defect =>
            {
                cumulative += defect.Quantity;
                return new OverviewDefect(defect.DefectCode, defect.Quantity,
                    Math.Round(100m * cumulative / totalDefects, 1));
            }).ToArray(),
            activity);
    }

    private static OverviewOrder Forecast(OrderRow order, IEnumerable<FinishedRow> finished, DateOnly today)
    {
        var dueDate = DateOnly.FromDateTime(order.DueDate);
        var output = finished.Select(row => new OperationOutput(
            order.LastSequence, DateOnly.FromDateTime(row.WorkDate), row.GoodQuantity)).ToArray();
        var progress = WorkOrderProgress.Calculate(order.Quantity, [order.LastSequence], output, today, dueDate);
        var recent = output.Where(row => row.WorkDate > today.AddDays(-PaceDays)).Sum(row => row.GoodQuantity);
        var remaining = Math.Max(0, order.Quantity - progress.FinishedQuantity);
        var status = remaining == 0 ? WorkOrderStatus.Completed
            : order.Status == WorkOrderStatus.New ? WorkOrderStatus.New
            : progress.AtRisk ? WorkOrderStatus.AtRisk : WorkOrderStatus.InProgress;

        return new OverviewOrder(order.Id, order.Code, order.ProductName, order.LineName, order.Quantity,
            progress.FinishedQuantity, dueDate, Math.Round((decimal)recent / PaceDays, 1),
            Math.Round((decimal)remaining / Math.Max(1, dueDate.DayNumber - today.DayNumber), 1), status.ToString());
    }

    private sealed record DayRow(
        int LineId, DateTime WorkDate, long FinishedQuantity, long GoodQuantity, long DefectQuantity);

    private sealed record OrderRow(
        int Id, string Code, string ProductName, string LineName, int Quantity, DateTime DueDate,
        WorkOrderStatus Status, int LastSequence);

    private sealed record FinishedRow(int WorkOrderId, DateTime WorkDate, int GoodQuantity);

    private sealed record DefectRow(string DefectCode, long Quantity);
}
