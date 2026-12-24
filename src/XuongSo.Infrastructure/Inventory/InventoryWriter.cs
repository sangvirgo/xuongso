using Microsoft.EntityFrameworkCore;
using XuongSo.Domain.Inventory;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Inventory;

public sealed record CreateStockIssue(int WorkOrderId, int MaterialId, decimal Quantity);

public sealed record SaveBomLine(decimal QuantityPerUnit, decimal WastePercent);

public sealed record IssueWriteResult(StockIssue? Issue, string? Error = null);

public sealed class InventoryWriter(ProductionDbContext db, TimeProvider clock)
{
    private const decimal MaximumQuantity = 99_999_999_999_999.9999m;
    private const decimal MaximumWastePercent = 99_999.9999m;

    public async Task<string?> SaveBomAsync(
        int productId, int materialId, SaveBomLine input, CancellationToken cancellationToken)
    {
        if (!ValidAmount(input.QuantityPerUnit, MaximumQuantity) || input.QuantityPerUnit == 0 ||
            !ValidAmount(input.WastePercent, MaximumWastePercent))
        {
            return "invalid_bom_quantities";
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var material = await LockMaterialAsync(materialId, cancellationToken);
        if (material is null || !await db.Products.AnyAsync(x => x.Id == productId, cancellationToken))
        {
            return "not_found";
        }

        var line = await db.Set<BomLine>().SingleOrDefaultAsync(
            x => x.ProductId == productId && x.MaterialId == materialId, cancellationToken);
        if (line is null)
        {
            line = new BomLine { ProductId = productId, MaterialId = materialId };
            db.Set<BomLine>().Add(line);
        }

        line.QuantityPerUnit = input.QuantityPerUnit;
        line.WastePercent = input.WastePercent;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<IssueWriteResult> CreateAsync(
        CreateStockIssue input, string actor, int? allowedLineId, CancellationToken cancellationToken)
    {
        if (!ValidAmount(input.Quantity, MaximumQuantity) || input.Quantity == 0)
        {
            return new(null, "invalid_quantity");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var material = await LockMaterialAsync(input.MaterialId, cancellationToken);
        var order = await db.WorkOrders
            .FromSql($"SELECT * FROM dbo.WorkOrders WITH (HOLDLOCK) WHERE Id = {input.WorkOrderId}")
            .AsNoTracking()
            .SingleOrDefaultAsync(x => allowedLineId == null || x.LineId == allowedLineId, cancellationToken);
        if (order is null || material is null)
        {
            return new(null, "not_found");
        }

        var bom = await db.Set<BomLine>().FromSql($"""
            SELECT * FROM dbo.BomLines WITH (HOLDLOCK)
            WHERE ProductId = {order.ProductId} AND MaterialId = {material.Id}
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (bom is null)
        {
            return new(null, "bom_required");
        }

        var alreadyIssued = await db.Set<StockIssue>().AsNoTracking()
            .Where(x => x.WorkOrderId == order.Id && x.MaterialId == material.Id && x.Status == StockIssueStatus.Approved)
            .SumAsync(x => x.Quantity, cancellationToken);
        var allowance = MaterialAllowance.Calculate(bom.QuantityPerUnit, order.Quantity, bom.WastePercent);
        var issue = new StockIssue
        {
            WorkOrderId = order.Id,
            MaterialId = material.Id,
            Quantity = input.Quantity,
            CreatedBy = actor,
            CreatedAt = clock.GetUtcNow(),
            Status = StockIssueStatus.Pending
        };

        if (!MaterialAllowance.RequiresApproval(alreadyIssued, issue.Quantity, allowance))
        {
            if (material.OnHand < issue.Quantity)
            {
                return new(null, "insufficient_stock");
            }

            material.OnHand -= issue.Quantity;
            MarkApproved(issue, actor);
        }

        db.Set<StockIssue>().Add(issue);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(issue);
    }

    public async Task<IssueWriteResult> ApproveAsync(
        int issueId, string actor, int? allowedLineId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var materialId = await (
            from issue in db.Set<StockIssue>().AsNoTracking()
            join order in db.WorkOrders.AsNoTracking() on issue.WorkOrderId equals order.Id
            where issue.Id == issueId && (allowedLineId == null || order.LineId == allowedLineId)
            select (int?)issue.MaterialId).SingleOrDefaultAsync(cancellationToken);
        if (materialId is null)
        {
            return new(null, "not_found");
        }

        var material = await LockMaterialAsync(materialId.Value, cancellationToken);
        var pending = await (
            from issue in db.Set<StockIssue>()
            join order in db.WorkOrders.FromSql($"SELECT * FROM dbo.WorkOrders WITH (HOLDLOCK)")
                on issue.WorkOrderId equals order.Id
            where issue.Id == issueId && (allowedLineId == null || order.LineId == allowedLineId)
            select issue).SingleOrDefaultAsync(cancellationToken);
        if (material is null || pending is null)
        {
            return new(null, "not_found");
        }

        if (pending.Status != StockIssueStatus.Pending)
        {
            return new(null, "issue_not_pending");
        }

        if (material.OnHand < pending.Quantity)
        {
            return new(null, "insufficient_stock");
        }

        material.OnHand -= pending.Quantity;
        await db.SaveChangesAsync(cancellationToken);
        MarkApproved(pending, actor);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(pending);
    }

    private Task<Material?> LockMaterialAsync(int materialId, CancellationToken cancellationToken) =>
        db.Set<Material>().FromSql($"SELECT * FROM dbo.Materials WITH (UPDLOCK, HOLDLOCK) WHERE Id = {materialId}")
            .SingleOrDefaultAsync(cancellationToken);

    private void MarkApproved(StockIssue issue, string actor)
    {
        issue.Status = StockIssueStatus.Approved;
        issue.ApprovedBy = actor;
        issue.ApprovedAt = clock.GetUtcNow();
    }

    private static bool ValidAmount(decimal amount, decimal maximum) =>
        amount >= 0 && amount <= maximum && decimal.Round(amount, 4) == amount;
}
