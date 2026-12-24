namespace XuongSo.Infrastructure.Production;

public sealed class Line
{
    public int Id { get; set; }
    public required string Name { get; set; }
}

public sealed class Product
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public bool IsDeleted { get; set; }
}

public sealed class Operation
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int Sequence { get; set; }
    public required string Name { get; set; }
    public decimal SamMinutes { get; set; }
    public decimal PieceRate { get; set; }
}

public sealed class Worker
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int LineId { get; set; }
    public bool IsActive { get; set; }
}

public enum WorkOrderStatus
{
    New,
    InProgress,
    AtRisk,
    Completed
}

public sealed class WorkOrder
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public DateOnly DueDate { get; set; }
    public int LineId { get; set; }
    public WorkOrderStatus Status { get; set; }
}

public sealed class Bundle
{
    public int Id { get; set; }
    public int WorkOrderId { get; set; }
    public int Number { get; set; }
    public int Quantity { get; set; }
    public required string QrCode { get; set; }
}

public enum OutputStatus
{
    Open,
    Approved
}

public sealed class OutputEntry
{
    public int Id { get; set; }
    public int BundleId { get; set; }
    public int OperationId { get; set; }
    public int WorkerId { get; set; }
    public int GoodQuantity { get; set; }
    public int DefectQuantity { get; set; }
    public DateOnly WorkDate { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public OutputStatus Status { get; set; }
    public bool IsVoided { get; set; }
    public string? VoidReason { get; set; }
    public int? AdjustsEntryId { get; set; }
    public string? Reason { get; set; }
    public decimal? ApprovedPieceRate { get; set; }
    public required string RecordedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
