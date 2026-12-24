using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Api.Demo;

/// <summary>
/// Records output on the running demo orders so the screens move without anyone typing.
/// Entries go through <see cref="OutputWriter"/>, so every production rule and lock still applies.
/// </summary>
public sealed class ShopFloorSimulator(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    OutputNotifications notifications,
    IConfiguration configuration,
    ILogger<ShopFloorSimulator> logger) : BackgroundService
{
    private static readonly string[] DefectCodes = ["BỎ MŨI", "LỆCH ĐƯỜNG MAY", "Ố BẨN", "ĐỨT CHỈ"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Demo:Enabled", false) || !configuration.GetValue("Demo:Simulate", false))
        {
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("Demo:SimulateSeconds", 3), 1, 3600));
        using var timer = new PeriodicTimer(interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RecordNextAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Could not simulate shop floor output");
            }
        }
    }

    private async Task RecordNextAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ProductionDbContext>();
        var candidates = await FindWorkAsync(db, cancellationToken);
        if (candidates.Count == 0)
        {
            return;
        }

        var work = candidates[Random.Shared.Next(candidates.Count)];
        var workers = await db.Workers.AsNoTracking()
            .Where(worker => worker.LineId == work.LineId && worker.IsActive)
            .Select(worker => worker.Id).ToListAsync(cancellationToken);
        if (workers.Count == 0)
        {
            return;
        }

        var good = Random.Shared.Next(1, Math.Min(work.Available, 4) + 1);
        DefectQuantity[] defects = Random.Shared.Next(12) == 0
            ? [new DefectQuantity(DefectCodes[Random.Shared.Next(DefectCodes.Length)], 1)]
            : [];
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(
            configuration["Production:TimeZone"] ?? "Asia/Ho_Chi_Minh");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);
        var result = await scope.ServiceProvider.GetRequiredService<OutputWriter>().SaveAsync(
            new RecordOutput(work.BundleId, work.OperationId, workers[Random.Shared.Next(workers.Count)],
                good, defects.Length, today, defects),
            null, "simulator", null, enforceSequence: true, cancellationToken);
        if (result is { Entry: { } entry, LineId: int lineId })
        {
            await notifications.BroadcastAsync(lineId, entry.BundleId, entry.Id);
        }
    }

    // An operation has work when the previous one has passed more pieces than it has finished.
    private static async Task<List<PendingWork>> FindWorkAsync(
        ProductionDbContext db, CancellationToken cancellationToken)
    {
        var bundles = await (
            from bundle in db.Bundles.AsNoTracking()
            join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
            where order.Status == WorkOrderStatus.InProgress || order.Status == WorkOrderStatus.AtRisk
            select new { bundle.Id, bundle.Quantity, order.LineId, order.ProductId }).ToListAsync(cancellationToken);
        var products = bundles.Select(bundle => bundle.ProductId).Distinct().ToArray();
        var bundleIds = bundles.Select(bundle => bundle.Id).ToArray();
        var routes = (await db.Operations.AsNoTracking().Where(step => products.Contains(step.ProductId))
            .OrderBy(step => step.Sequence).Select(step => new { step.Id, step.ProductId })
            .ToListAsync(cancellationToken)).ToLookup(step => step.ProductId, step => step.Id);
        var totals = await db.OutputEntries.AsNoTracking().Where(entry => bundleIds.Contains(entry.BundleId))
            .GroupBy(entry => new { entry.BundleId, entry.OperationId })
            .Select(group => new { group.Key.BundleId, group.Key.OperationId, Good = group.Sum(x => x.GoodQuantity) })
            .ToDictionaryAsync(x => (x.BundleId, x.OperationId), x => x.Good, cancellationToken);

        var work = new List<PendingWork>();
        foreach (var bundle in bundles)
        {
            var passed = bundle.Quantity;
            foreach (var operationId in routes[bundle.ProductId])
            {
                var finished = totals.GetValueOrDefault((bundle.Id, operationId));
                if (passed > finished)
                {
                    work.Add(new PendingWork(bundle.Id, operationId, bundle.LineId, passed - finished));
                }

                passed = finished;
            }
        }

        return work;
    }

    private sealed record PendingWork(int BundleId, int OperationId, int LineId, int Available);
}
