using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace XuongSo.Infrastructure.Security;

public sealed class AppUser : IdentityUser
{
    public int? LineId { get; set; }
}

public sealed class Permission
{
    public required string Code { get; set; }
}

public sealed class RolePermission
{
    public required string RoleId { get; set; }
    public required string PermissionCode { get; set; }
}

public sealed class AuditRecord
{
    public long Id { get; set; }
    public required string Entity { get; set; }
    public required string EntityId { get; set; }
    public required string Action { get; set; }
    public string? OldJson { get; set; }
    public string? NewJson { get; set; }
    public required string UserId { get; set; }
    public DateTimeOffset At { get; set; }
    public string? Reason { get; set; }
}

internal static class SecurityModel
{
    public static void ConfigureSecurity(this ModelBuilder model)
    {
        model.Entity<Permission>(entity =>
        {
            entity.HasKey(x => x.Code);
            entity.Property(x => x.Code).HasMaxLength(100);
        });

        model.Entity<RolePermission>(entity =>
        {
            entity.HasKey(x => new { x.RoleId, x.PermissionCode });
            entity.Property(x => x.RoleId).HasMaxLength(450);
            entity.Property(x => x.PermissionCode).HasMaxLength(100);
            entity.HasOne<IdentityRole>().WithMany().HasForeignKey(x => x.RoleId);
            entity.HasOne<Permission>().WithMany().HasForeignKey(x => x.PermissionCode);
        });

        model.Entity<AuditRecord>(entity =>
        {
            entity.Property(x => x.Entity).HasMaxLength(128);
            entity.Property(x => x.EntityId).HasMaxLength(512);
            entity.Property(x => x.Action).HasMaxLength(16);
            entity.Property(x => x.UserId).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => new { x.Entity, x.EntityId, x.At });
        });
    }
}
