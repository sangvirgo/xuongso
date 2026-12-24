using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Inventory;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/quality")]
public sealed class QualityController(ProductionDbContext db) : ControllerBase
{
    [HttpGet("pareto")]
    [Authorize(Policy = QualityPermissions.Read)]
    public async Task<ActionResult<ParetoReport>> Pareto(
        DateOnly? fromDate, DateOnly? toDate, int? lineId, int? workOrderId, CancellationToken cancellationToken)
    {
        if (fromDate > toDate)
        {
            return Problem(statusCode: 400, title: "From date must be on or before to date.");
        }

        var allowedLineId = ProductionAccess.AllowedLine(User);
        if (allowedLineId is not null && lineId is not null && lineId != allowedLineId)
        {
            return NotFound();
        }

        var selectedLineId = allowedLineId ?? lineId;
        var defects = from defect in db.Set<DefectEntry>().AsNoTracking()
                      join output in db.OutputEntries.AsNoTracking() on defect.OutputEntryId equals output.Id
                      join bundle in db.Bundles.AsNoTracking() on output.BundleId equals bundle.Id
                      join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
                      where defect.Quantity > 0
                          && (fromDate == null || output.WorkDate >= fromDate)
                          && (toDate == null || output.WorkDate <= toDate)
                          && (selectedLineId == null || order.LineId == selectedLineId)
                          && (workOrderId == null || order.Id == workOrderId)
                      select new { output.OperationId, output.WorkerId, defect.DefectCode, defect.Quantity };

        var rows = await (
            from defect in defects
            join operation in db.Operations.AsNoTracking() on defect.OperationId equals operation.Id
            join worker in db.Workers.AsNoTracking() on defect.WorkerId equals worker.Id
            group defect by new
            {
                OperationId = operation.Id, OperationName = operation.Name,
                WorkerId = worker.Id, WorkerName = worker.Name, defect.DefectCode
            } into breakdown
            select new RecordedDefect(breakdown.Key.OperationId, breakdown.Key.OperationName,
                breakdown.Key.WorkerId, breakdown.Key.WorkerName, breakdown.Key.DefectCode,
                breakdown.Sum(x => (long)x.Quantity))).ToListAsync(cancellationToken);

        var operations = rows.GroupBy(x => new { x.OperationId, x.OperationName, x.DefectCode })
            .Select(group => new DefectGroup(group.Key.OperationId, group.Key.OperationName,
                group.Key.DefectCode, group.Sum(x => x.Quantity)));
        var workers = rows.GroupBy(x => new { x.WorkerId, x.WorkerName, x.DefectCode })
            .Select(group => new DefectGroup(group.Key.WorkerId, group.Key.WorkerName,
                group.Key.DefectCode, group.Sum(x => x.Quantity)));
        var total = rows.Sum(x => x.Quantity);

        return new ParetoReport(
            Rank(operations, total, (group, percent) => new OperationDefects(
                group.Id, group.Name, group.DefectCode, group.Quantity, percent)),
            Rank(workers, total, (group, percent) => new WorkerDefects(
                group.Id, group.Name, group.DefectCode, group.Quantity, percent)));
    }

    private static IReadOnlyList<T> Rank<T>(IEnumerable<DefectGroup> rows, long total, Func<DefectGroup, decimal, T> result)
    {
        long cumulative = 0;
        var ranked = new List<T>();
        foreach (var row in rows.OrderByDescending(x => x.Quantity).ThenBy(x => x.Id)
                     .ThenBy(x => x.DefectCode, StringComparer.Ordinal))
        {
            cumulative += row.Quantity;
            ranked.Add(result(row, Math.Round(100m * cumulative / total, 2)));
        }

        return ranked;
    }

    private sealed record RecordedDefect(
        int OperationId, string OperationName, int WorkerId, string WorkerName, string DefectCode, long Quantity);

    private sealed record DefectGroup(int Id, string Name, string DefectCode, long Quantity);

    public sealed record OperationDefects(
        int OperationId, string OperationName, string DefectCode, long Quantity, decimal CumulativePercent);

    public sealed record WorkerDefects(
        int WorkerId, string WorkerName, string DefectCode, long Quantity, decimal CumulativePercent);

    public sealed record ParetoReport(IReadOnlyList<OperationDefects> ByOperation, IReadOnlyList<WorkerDefects> ByWorker);
}
