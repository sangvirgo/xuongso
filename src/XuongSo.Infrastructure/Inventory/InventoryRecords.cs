namespace XuongSo.Infrastructure.Inventory;

public sealed class Material
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Unit { get; set; }
    public decimal OnHand { get; set; }
    public bool IsDeleted { get; set; }
}

public sealed class BomLine
{
    public int ProductId { get; set; }
    public int MaterialId { get; set; }
    public decimal QuantityPerUnit { get; set; }
    public decimal WastePercent { get; set; }
}

public enum StockIssueStatus
{
    Draft,
    Pending,
    Approved,
    Rejected
}

public sealed class StockIssue
{
    public int Id { get; set; }
    public int WorkOrderId { get; set; }
    public int MaterialId { get; set; }
    public decimal Quantity { get; set; }
    public StockIssueStatus Status { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
}
