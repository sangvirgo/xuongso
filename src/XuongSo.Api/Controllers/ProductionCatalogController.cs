using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/production")]
[Authorize(Policy = ProductionAccess.Read)]
public sealed class ProductionCatalogController(ProductionDbContext db) : ControllerBase
{
    [HttpGet("lines")]
    public async Task<IActionResult> Lines(CancellationToken cancellationToken)
    {
        var scope = ProductionAccess.AllowedLine(User);
        return Ok(await db.Lines.AsNoTracking().Where(line => scope == null || line.Id == scope)
            .OrderBy(line => line.Id).ToListAsync(cancellationToken));
    }

    [HttpGet("lines/{id:int}/workers")]
    public async Task<IActionResult> Workers(int id, CancellationToken cancellationToken)
    {
        if (ProductionAccess.AllowedLine(User) is int lineId && lineId != id)
        {
            return NotFound();
        }

        return Ok(await db.Workers.AsNoTracking().Where(x => x.LineId == id && x.IsActive)
            .OrderBy(x => x.Code).Select(x => new { x.Id, x.Code, x.Name }).ToListAsync(cancellationToken));
    }

    [HttpGet("orders")]
    public async Task<IActionResult> Orders(CancellationToken cancellationToken)
    {
        var scope = ProductionAccess.AllowedLine(User);
        var orders =
            from order in db.WorkOrders.AsNoTracking()
            join product in db.Products.IgnoreQueryFilters() on order.ProductId equals product.Id
            join line in db.Lines.AsNoTracking() on order.LineId equals line.Id
            where scope == null || line.Id == scope
            orderby order.DueDate, order.Id
            select new { order.Id, order.Code, order.ProductId, productName = product.Name, order.LineId,
                lineName = line.Name, order.Quantity, order.DueDate, status = order.Status.ToString() };
        return Ok(await orders.ToListAsync(cancellationToken));
    }

    [HttpGet("orders/{id:int}/route")]
    public async Task<IActionResult> OrderRoute(int id, CancellationToken cancellationToken)
    {
        var scope = ProductionAccess.AllowedLine(User);
        var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == id && (scope == null || x.LineId == scope), cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        return Ok(await db.Operations.AsNoTracking().Where(x => x.ProductId == order.ProductId)
            .OrderBy(x => x.Sequence).Select(x => new { x.Id, x.Sequence, x.Name, x.SamMinutes, x.PieceRate })
            .ToListAsync(cancellationToken));
    }

    [HttpGet("orders/{id:int}/bundles")]
    public async Task<IActionResult> Bundles(int id, CancellationToken cancellationToken)
    {
        var scope = ProductionAccess.AllowedLine(User);
        if (!await db.WorkOrders.AnyAsync(x => x.Id == id && (scope == null || scope == x.LineId), cancellationToken))
        {
            return NotFound();
        }

        return Ok(await db.Bundles.AsNoTracking().Where(x => x.WorkOrderId == id).OrderBy(x => x.Number)
            .ToListAsync(cancellationToken));
    }

    [HttpPost("orders")]
    [Authorize(Policy = "catalog.manage")]
    public async Task<IActionResult> CreateOrder(CreateWorkOrder request, CancellationToken cancellationToken)
    {
        if (request.DueDate == default || request.BundleQuantities.Length is 0 or > 1000 ||
            request.BundleQuantities.Any(x => x <= 0) ||
            request.BundleQuantities.Sum(x => (long)x) != request.Quantity)
        {
            return Problem(statusCode: 422, title: "Bundle quantities must add up to the work order quantity.");
        }

        if (!await db.Products.AnyAsync(x => x.Id == request.ProductId, cancellationToken) ||
            !await db.Lines.AnyAsync(x => x.Id == request.LineId, cancellationToken) ||
            !await db.Operations.AnyAsync(x => x.ProductId == request.ProductId, cancellationToken))
        {
            return Problem(statusCode: 422, title: "A valid line and product route are required.");
        }

        var code = request.Code.Trim();
        if (await db.WorkOrders.AnyAsync(x => x.Code == code, cancellationToken))
        {
            return Problem(statusCode: 409, title: "Work order code already exists.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var order = new WorkOrder
        {
            Code = code, ProductId = request.ProductId, Quantity = request.Quantity,
            DueDate = request.DueDate, LineId = request.LineId
        };
        db.WorkOrders.Add(order);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            db.Bundles.AddRange(request.BundleQuantities.Select((quantity, index) => new Bundle
            {
                WorkOrderId = order.Id, Number = index + 1, Quantity = quantity, QrCode = Guid.NewGuid().ToString("N")
            }));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return Problem(statusCode: 409, title: "Work order code already exists.");
        }

        return CreatedAtAction(nameof(Bundles), new { id = order.Id }, order);
    }

    [HttpGet("products")]
    public async Task<IActionResult> Products(CancellationToken cancellationToken) =>
        Ok(await db.Products.AsNoTracking().OrderBy(x => x.Code).ToListAsync(cancellationToken));

    [HttpDelete("products/{id:int}")]
    [Authorize(Policy = "catalog.manage")]
    public async Task<IActionResult> DeleteProduct(int id, CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        product.IsDeleted = true;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record CreateWorkOrder(
        [Required, StringLength(60)] string Code, int ProductId, int LineId, int Quantity,
        DateOnly DueDate, [Required] int[] BundleQuantities);
}
