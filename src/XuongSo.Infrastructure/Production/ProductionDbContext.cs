using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Payroll;

namespace XuongSo.Infrastructure.Production;

public sealed class ProductionDbContext(DbContextOptions<ProductionDbContext> options) : DbContext(options)
{
    public DbSet<Line> Lines => Set<Line>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Operation> Operations => Set<Operation>();
    public DbSet<Worker> Workers => Set<Worker>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<Bundle> Bundles => Set<Bundle>();
    public DbSet<OutputEntry> OutputEntries => Set<OutputEntry>();

    public DbSet<PayPeriod> PayPeriods => Set<PayPeriod>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("dbo");

        model.Entity<Line>().Property(x => x.Name).HasMaxLength(160);

        model.Entity<Product>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(60);
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasQueryFilter(x => !x.IsDeleted);
        });

        model.Entity<Operation>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.Property(x => x.SamMinutes).HasPrecision(12, 4);
            entity.Property(x => x.PieceRate).HasPrecision(18, 4);
            entity.HasIndex(x => new { x.ProductId, x.Sequence }).IsUnique();
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Worker>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(60);
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasOne<Line>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<WorkOrder>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(60);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.LineId);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Line>().WithMany().HasForeignKey(x => x.LineId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Bundle>(entity =>
        {
            entity.Property(x => x.QrCode).HasMaxLength(100);
            entity.HasIndex(x => x.QrCode).IsUnique();
            entity.HasIndex(x => new { x.WorkOrderId, x.Number }).IsUnique();
            entity.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<PayPeriod>(entity =>
        {
            entity.Property(x => x.LockedBy).HasMaxLength(200);
            entity.HasIndex(x => x.FromDate).IsUnique();
        });

        model.Entity<OutputEntry>(entity =>
        {
            entity.Property(x => x.RecordedBy).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ApprovedPieceRate).HasPrecision(18, 4);
            entity.HasOne<OutputEntry>().WithMany().HasForeignKey(x => x.AdjustsEntryId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.WorkDate, x.BundleId });
            entity.HasIndex(x => new { x.WorkerId, x.WorkDate });
            entity.HasIndex(x => new { x.BundleId, x.OperationId });
            entity.HasOne<Bundle>().WithMany().HasForeignKey(x => x.BundleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Operation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Worker>().WithMany().HasForeignKey(x => x.WorkerId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
