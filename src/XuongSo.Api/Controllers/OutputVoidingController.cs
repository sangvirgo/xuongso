using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/production/output")]
[Authorize(Policy = ProductionAccess.Write)]
public sealed class OutputVoidingController(
    OutputVoider output,
    IConfiguration configuration,
    IHubContext<ProductionHub, IProductionClient> hub,
    ILogger<OutputVoidingController> logger) : ControllerBase
{
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Void(int id, [FromQuery] string? reason, CancellationToken cancellationToken)
    {
        if (reason?.Length > 500)
        {
            return Problem(statusCode: 400, title: "The reason must fit in 500 characters.");
        }

        var result = await output.VoidAsync(id, ProductionAccess.AllowedLine(User),
            string.IsNullOrWhiteSpace(reason) ? "Output voided" : reason.Trim(),
            configuration.GetValue("Production:EnforceSequence", true), cancellationToken);
        if (result.Entry is not { } entry || result.LineId is not int lineId)
        {
            return Problem(statusCode: result.Error == "not_found" ? 404 : 409, title: "Output could not be voided.",
                detail: result.Error);
        }

        try
        {
            await hub.Clients.Group(ProductionHub.GroupName(lineId))
                .OutputChanged(new OutputChangedEvent(lineId, entry.BundleId, entry.Id));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not broadcast voided output {EntryId}", entry.Id);
        }

        return NoContent();
    }
}
