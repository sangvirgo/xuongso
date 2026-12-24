using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Inventory;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Inventory;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/inventory")]
public sealed class InventoryController(ProductionDbContext db, InventoryWriter writer) : ControllerBase
{
    [HttpGet("materials")]
    [Authorize(Policy = InventoryPermissions.Read)]
    public async Task<ActionResult<IReadOnlyList<MaterialDetails>>> Materials(CancellationToken cancellationToken) =>
        Ok(await db.Set<Material>().AsNoTracking().OrderBy(x => x.Code)
            .Select(x => new MaterialDetails(x.Id, x.Code, x.Name, x.Unit, x.OnHand)).ToListAsync(cancellationToken));

    [HttpGet("products/{productId:int}/bom")]
    [Authorize(Policy = InventoryPermissions.Read)]
    public async Task<ActionResult<IReadOnlyList<BomDetails>>> Bom(int productId, CancellationToken cancellationToken)
    {
        if (!await db.Products.AnyAsync(x => x.Id == productId, cancellationToken))
        {
            return NotFound();
        }

        return Ok(await (
            from line in db.Set<BomLine>().AsNoTracking()
            join material in db.Set<Material>().AsNoTracking() on line.MaterialId equals material.Id
            where line.ProductId == productId
            orderby material.Code
            select new BomDetails(line.ProductId, line.MaterialId, material.Code, material.Name,
                material.Unit, line.QuantityPerUnit, line.WastePercent)).ToListAsync(cancellationToken));
    }

    [HttpPut("products/{productId:int}/bom/{materialId:int}")]
    [Authorize(Policy = InventoryPermissions.ManageBom)]
    public async Task<IActionResult> SaveBom(
        int productId, int materialId, SaveBomLine input, CancellationToken cancellationToken)
    {
        var error = await writer.SaveBomAsync(productId, materialId, input, cancellationToken);
        return error is null ? NoContent() : Problem(statusCode: error == "not_found" ? 404 : 422,
            title: "BOM could not be saved.", detail: error);
    }

    [HttpGet("issues")]
    [Authorize(Policy = InventoryPermissions.Read)]
    public async Task<ActionResult<IReadOnlyList<IssueDetails>>> Issues(
        int? workOrderId, CancellationToken cancellationToken)
    {
        var issues = await AccessibleIssues().Where(x => workOrderId == null || x.WorkOrderId == workOrderId)
            .OrderByDescending(x => x.Id).ToListAsync(cancellationToken);
        return Ok(issues.Select(ToResponse).ToArray());
    }

    [HttpGet("issues/{id:int}")]
    [Authorize(Policy = InventoryPermissions.Read)]
    public async Task<ActionResult<IssueDetails>> GetIssue(int id, CancellationToken cancellationToken)
    {
        var issue = await AccessibleIssues().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return issue is null ? NotFound() : Ok(ToResponse(issue));
    }

    [HttpPost("issues")]
    [Authorize(Policy = InventoryPermissions.Issue)]
    public async Task<ActionResult<IssueDetails>> CreateIssue(CreateStockIssue input, CancellationToken cancellationToken)
    {
        var actor = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200)
        {
            return Forbid();
        }

        var result = await writer.CreateAsync(input, actor, ProductionAccess.AllowedLine(User), cancellationToken);
        return result.Issue is { } issue
            ? CreatedAtAction(nameof(GetIssue), new { id = issue.Id }, ToResponse(issue))
            : IssueProblem(result.Error);
    }

    [HttpPost("issues/{id:int}/approve")]
    [Authorize(Policy = InventoryPermissions.ApproveOverissue)]
    public async Task<ActionResult<IssueDetails>> ApproveIssue(int id, CancellationToken cancellationToken)
    {
        var actor = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200)
        {
            return Forbid();
        }

        var result = await writer.ApproveAsync(id, actor, ProductionAccess.AllowedLine(User), cancellationToken);
        return result.Issue is { } issue ? Ok(ToResponse(issue)) : IssueProblem(result.Error);
    }

    private IQueryable<StockIssue> AccessibleIssues()
    {
        var allowedLineId = ProductionAccess.AllowedLine(User);
        return from issue in db.Set<StockIssue>().AsNoTracking()
               join order in db.WorkOrders.AsNoTracking() on issue.WorkOrderId equals order.Id
               where allowedLineId == null || order.LineId == allowedLineId
               select issue;
    }

    private ObjectResult IssueProblem(string? error) => Problem(statusCode: error switch
    {
        "not_found" => 404,
        "insufficient_stock" or "issue_not_pending" => 409,
        _ => 422
    }, title: "Stock issue could not be saved.", detail: error);

    private static IssueDetails ToResponse(StockIssue issue) =>
        new(issue.Id, issue.WorkOrderId, issue.MaterialId, issue.Quantity, issue.Status.ToString(),
            issue.CreatedBy, issue.CreatedAt, issue.ApprovedBy, issue.ApprovedAt);

    public sealed record MaterialDetails(int Id, string Code, string Name, string Unit, decimal OnHand);

    public sealed record BomDetails(int ProductId, int MaterialId, string Code, string Name,
        string Unit, decimal QuantityPerUnit, decimal WastePercent);

    public sealed record IssueDetails(int Id, int WorkOrderId, int MaterialId, decimal Quantity, string Status,
        string CreatedBy, DateTimeOffset CreatedAt, string? ApprovedBy, DateTimeOffset? ApprovedAt);
}
