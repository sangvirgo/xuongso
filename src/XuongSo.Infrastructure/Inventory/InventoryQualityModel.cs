using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Infrastructure.Inventory;

public static class InventoryQualityModel
{
    public static void AddInventoryQuality(this ModelBuilder model)
    {
        model.Entity<Material>(entity =>
        {
            entity.ToTable("Materials", table => table.HasCheckConstraint("CK_Materials_OnHand", "[OnHand] >= 0"));
            entity.Property(x => x.Code).HasMaxLength(60);
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.Property(x => x.Unit).HasMaxLength(30);
            entity.Property(x => x.OnHand).HasPrecision(18, 4);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasQueryFilter(x => !x.IsDeleted);
        });

        model.Entity<BomLine>(entity =>
        {
            entity.ToTable("BomLines", table => table.HasCheckConstraint("CK_BomLines_Quantities",
                "[QuantityPerUnit] > 0 AND [WastePercent] >= 0"));
            entity.HasKey(x => new { x.ProductId, x.MaterialId });
            entity.Property(x => x.QuantityPerUnit).HasPrecision(18, 4);
            entity.Property(x => x.WastePercent).HasPrecision(9, 4);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<StockIssue>(entity =>
        {
            entity.ToTable("StockIssues", table =>
            {
                table.HasCheckConstraint("CK_StockIssues_Quantity", "[Quantity] > 0");
                table.HasCheckConstraint("CK_StockIssues_Status", """
                    ([Status] = 2 AND [ApprovedBy] IS NOT NULL AND [ApprovedAt] IS NOT NULL)
                    OR ([Status] IN (0, 1, 3) AND [ApprovedBy] IS NULL AND [ApprovedAt] IS NULL)
                    """);
            });
            entity.Property(x => x.Quantity).HasPrecision(18, 4);
            entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.Property(x => x.ApprovedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.WorkOrderId, x.MaterialId, x.Status });
            entity.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<DefectEntry>(entity =>
        {
            entity.ToTable("DefectEntries", table => table.HasCheckConstraint("CK_DefectEntries_Quantity", "[Quantity] >= 0"));
            entity.Property(x => x.DefectCode).HasMaxLength(60).UseCollation("Latin1_General_100_BIN2");
            entity.HasIndex(x => new { x.OutputEntryId, x.DefectCode }).IsUnique();
            entity.HasOne(x => x.OutputEntry).WithMany().HasForeignKey(x => x.OutputEntryId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
