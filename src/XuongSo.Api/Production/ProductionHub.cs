using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace XuongSo.Api.Production;

[Authorize(Policy = ProductionAccess.Read)]
public sealed class ProductionHub : Hub<IProductionClient>
{
    internal static string GroupName(int lineId) =>
        FormattableString.Invariant($"line:{lineId}");

    public async Task SubscribeToLine(int lineId)
    {
        var user = Context.User;
        if (user is null || !ProductionAccess.CanAccessProduction(user) ||
            lineId <= 0 || ProductionAccess.AllowedLine(user) is int assigned && assigned != lineId)
        {
            throw new HubException("Line access denied.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(lineId), Context.ConnectionAborted);
    }

    public Task UnsubscribeFromLine(int lineId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(lineId), Context.ConnectionAborted);
}

public interface IProductionClient
{
    Task OutputChanged(OutputChangedEvent change);
    Task WorkOrderStatusChanged(WorkOrderStatusEvent change);
}

public sealed record OutputChangedEvent(int LineId, int BundleId, int EntryId);

public sealed record WorkOrderStatusEvent(int LineId, int WorkOrderId, string Status);
