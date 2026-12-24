using Microsoft.AspNetCore.SignalR;

namespace XuongSo.Api.Production;

public sealed class OutputNotifications(
    IHubContext<ProductionHub, IProductionClient> hub,
    ILogger<OutputNotifications> logger)
{
    public async Task BroadcastAsync(int lineId, int bundleId, int entryId)
    {
        try
        {
            await hub.Clients.Group(ProductionHub.GroupName(lineId))
                .OutputChanged(new OutputChangedEvent(lineId, bundleId, entryId));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not broadcast committed output {EntryId}", entryId);
        }
    }
}
