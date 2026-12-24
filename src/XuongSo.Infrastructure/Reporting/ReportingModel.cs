using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Reporting;

public sealed class HourlyOutput
{
    public int LineId { get; set; }
    public DateTime Hour { get; set; }
    public long GoodQuantity { get; set; }
    public decimal EarnedMinutes { get; set; }
    public int Headcount { get; set; }
    public int? WorkingMinutes { get; set; }
}

public sealed class LineStaffing
{
    public int LineId { get; set; }
    public DateTime Hour { get; set; }
    public int Headcount { get; set; }
    public int WorkingMinutes { get; set; }
}

public static class ReportingModel
{
    public static void AddReportingModel(this ModelBuilder model)
    {
        model.Entity<LineStaffing>(entity =>
        {
            entity.ToTable("LineStaffing");
            entity.HasKey(x => new { x.LineId, x.Hour });
            entity.Property(x => x.Hour).HasPrecision(0);
            entity.HasOne<Line>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<HourlyOutput>(entity =>
        {
            entity.ToTable("HourlyOutput");
            entity.HasKey(x => new { x.LineId, x.Hour });
            entity.HasIndex(x => new { x.Hour, x.LineId });
            entity.Property(x => x.Hour).HasPrecision(0);
            entity.Property(x => x.EarnedMinutes).HasPrecision(25, 4);
            entity.HasOne<Line>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
