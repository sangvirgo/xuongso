using Microsoft.AspNetCore.SignalR;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.Api.Reporting;

public sealed class ReportingWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IHubContext<ProductionHub, IProductionClient> hub,
    IConfiguration configuration,
    ILogger<ReportingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Reporting:EnableBackgroundRefresh", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5), clock);
        do
        {
            await RefreshAsync("hourly output", static (refresh, token) => refresh.RefreshHourlyAsync(token), stoppingToken);
            await RefreshAsync("work order risk", async (refresh, token) =>
            {
                foreach (var change in await refresh.RefreshOrderRiskAsync(token))
                {
                    await hub.Clients.Group(ProductionHub.GroupName(change.LineId))
                        .WorkOrderStatusChanged(new WorkOrderStatusEvent(change.LineId, change.WorkOrderId,
                            change.Status.ToString()));
                }
            }, stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RefreshAsync(
        string name, Func<ReportingRefresh, CancellationToken, Task> refresh, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await refresh(scope.ServiceProvider.GetRequiredService<ReportingRefresh>(), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not refresh {Report}", name);
        }
    }
}
