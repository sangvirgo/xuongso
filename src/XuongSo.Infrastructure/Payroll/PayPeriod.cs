namespace XuongSo.Infrastructure.Payroll;

public sealed class PayPeriod
{
    public int Id { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public string? LockedBy { get; set; }
}
