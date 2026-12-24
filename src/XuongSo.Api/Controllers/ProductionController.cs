using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Production;
using XuongSo.Domain.Production;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/production")]
public sealed class ProductionController(
    ProductionDbContext db,
    OutputWriter writer,
    IValidator<RecordOutput> inputValidator,
    IHubContext<ProductionHub, IProductionClient> hub,
    TimeProvider clock,
    IConfiguration configuration,
    ILogger<ProductionController> logger) : ControllerBase
{
    [HttpGet("bundles/by-qr/{qrCode}")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<BundleDetails>> FindBundle(string qrCode, CancellationToken cancellationToken)
    {
        var line = ProductionAccess.AllowedLine(User);
        var bundle = await (
            from bundle in db.Bundles.AsNoTracking()
            join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
            where bundle.QrCode == qrCode && (line == null || order.LineId == line)
            select new BundleDetails(bundle.Id, order.Id, order.LineId, bundle.Number, bundle.Quantity))
            .SingleOrDefaultAsync(cancellationToken);

        return bundle is null ? NotFound() : Ok(bundle);
    }

    [HttpGet("orders/{id:int}/progress")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<WorkOrderProgress>> Progress(int id, CancellationToken cancellationToken)
    {
        var line = ProductionAccess.AllowedLine(User);
        var order = await db.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && (line == null || x.LineId == line), cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        var sequences = await db.Operations.AsNoTracking().Where(x => x.ProductId == order.ProductId)
            .OrderBy(x => x.Sequence).Select(x => x.Sequence).ToListAsync(cancellationToken);
        if (sequences.Count == 0)
        {
            return Problem(statusCode: 409, title: "The product has no operation route.");
        }

        var outputs = await (
            from entry in db.OutputEntries.AsNoTracking()
            join bundle in db.Bundles.AsNoTracking() on entry.BundleId equals bundle.Id
            join operation in db.Operations.AsNoTracking() on entry.OperationId equals operation.Id
            where bundle.WorkOrderId == order.Id
            group entry by new { operation.Sequence, entry.WorkDate } into recorded
            select new OperationOutput(recorded.Key.Sequence, recorded.Key.WorkDate, recorded.Sum(x => x.GoodQuantity)))
            .ToListAsync(cancellationToken);

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(
            configuration["Production:TimeZone"] ?? "Asia/Ho_Chi_Minh");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);
        return WorkOrderProgress.Calculate(order.Quantity, sequences, outputs, today, order.DueDate);
    }

    [HttpGet("output/{entryId:int}")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<RecordedOutput>> GetOutput(int entryId, CancellationToken cancellationToken)
    {
        var line = ProductionAccess.AllowedLine(User);
        var entry = await (
            from entry in db.OutputEntries.AsNoTracking()
            join bundle in db.Bundles.AsNoTracking() on entry.BundleId equals bundle.Id
            join order in db.WorkOrders.AsNoTracking() on bundle.WorkOrderId equals order.Id
            where entry.Id == entryId && (line == null || order.LineId == line)
            select new
            {
                Entry = entry,
                Defects = db.Set<DefectEntry>().Where(x => x.OutputEntryId == entry.Id && x.Quantity > 0)
                    .OrderBy(x => x.DefectCode).Select(x => new DefectQuantity(x.DefectCode, x.Quantity)).ToList()
            }).SingleOrDefaultAsync(cancellationToken);

        return entry is null ? NotFound() : Ok(ToResponse(entry.Entry, entry.Defects));
    }

    [HttpPost("output")]
    [Authorize(Policy = ProductionAccess.Write)]
    public Task<ActionResult<RecordedOutput>> Record(RecordOutput input, CancellationToken cancellationToken) =>
        SaveOutput(input, null, cancellationToken);

    [HttpPut("output/{entryId:int}")]
    [Authorize(Policy = ProductionAccess.Write)]
    public async Task<ActionResult<RecordedOutput>> Edit(
        int entryId, EditOutput input, CancellationToken cancellationToken)
    {
        if (input.RowVersion is not { Length: 8 })
        {
            return Problem(statusCode: 400, title: "A SQL Server row version is required.");
        }

        return await SaveOutput(input.Output, new OutputEdit(entryId, input.RowVersion), cancellationToken);
    }

    private async Task<ActionResult<RecordedOutput>> SaveOutput(
        RecordOutput input, OutputEdit? edit, CancellationToken cancellationToken)
    {
        var actor = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200)
        {
            return Forbid();
        }

        var validation = await inputValidator.ValidateAsync(input, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary())
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Output data is invalid."
            });
        }

        var result = await writer.SaveAsync(input, edit, actor, ProductionAccess.AllowedLine(User),
            configuration.GetValue("Production:EnforceSequence", true), cancellationToken);
        if (result.Entry is not { } entry || result.LineId is not int lineId)
        {
            var statusCode = result.Error switch
            {
                "not_found" => 404,
                "stale_version" or "approved_entry" or "period_locked" or
                    "immutable_adjustment" or "immutable_output_fields" => 409,
                _ => 422
            };
            return Problem(statusCode: statusCode, title: "Output could not be saved.", detail: result.Error);
        }

        try
        {
            await hub.Clients.Group(ProductionHub.GroupName(lineId))
                .OutputChanged(new OutputChangedEvent(lineId, entry.BundleId, entry.Id));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not broadcast committed output {EntryId}", entry.Id);
        }

        var body = ToResponse(entry, result.Defects ?? []);
        return edit is null ? CreatedAtAction(nameof(GetOutput), new { entryId = entry.Id }, body) : Ok(body);
    }

    private static RecordedOutput ToResponse(OutputEntry entry, IReadOnlyList<DefectQuantity> defects) =>
        new(entry.Id, entry.BundleId, entry.OperationId, entry.WorkerId, entry.GoodQuantity,
            entry.DefectQuantity, entry.WorkDate, entry.RowVersion, defects);

    public sealed record BundleDetails(int BundleId, int WorkOrderId, int LineId, int Number, int Quantity);
    public sealed record EditOutput(RecordOutput Output, byte[] RowVersion);
    public sealed record RecordedOutput(
        int Id, int BundleId, int OperationId, int WorkerId, int GoodQuantity, int DefectQuantity,
        DateOnly WorkDate, byte[] RowVersion, IReadOnlyList<DefectQuantity> Defects);
}
