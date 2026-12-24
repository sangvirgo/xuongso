using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Security;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/security")]
[Authorize(Policy = "security.manage")]
public sealed class SecurityController(ProductionDbContext db) : ControllerBase
{
    [HttpGet("roles")]
    public async Task<IActionResult> Roles(CancellationToken cancellationToken)
    {
        var roles = await db.Roles.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new { x.Id, x.Name }).ToListAsync(cancellationToken);
        var grants = await db.RolePermissions.AsNoTracking().ToListAsync(cancellationToken);
        var permissions = await db.Permissions.AsNoTracking().OrderBy(x => x.Code)
            .Select(x => x.Code).ToListAsync(cancellationToken);
        return Ok(new
        {
            roles = roles.Select(role => new { role.Id, role.Name,
                permissions = grants.Where(grant => grant.RoleId == role.Id).Select(grant => grant.PermissionCode) }),
            permissions
        });
    }

    [HttpPut("roles/{roleId}/permissions/{permission}")]
    public async Task<IActionResult> UpdateRolePermission(string roleId, string permission,
        PermissionChange change, CancellationToken cancellationToken)
    {
        if (!await db.Roles.AnyAsync(x => x.Id == roleId, cancellationToken) ||
            !await db.Permissions.AnyAsync(x => x.Code == permission, cancellationToken))
        {
            return NotFound();
        }

        var grant = await db.RolePermissions.FindAsync([roleId, permission], cancellationToken);
        if (change.Granted && grant is null)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionCode = permission });
        }
        else if (!change.Granted && grant is not null)
        {
            db.RolePermissions.Remove(grant);
        }

        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] string? entity, CancellationToken cancellationToken)
    {
        var records = await db.AuditRecords.AsNoTracking()
            .Where(x => entity == null || x.Entity == entity)
            .OrderByDescending(x => x.Id).Take(200).ToListAsync(cancellationToken);
        return Ok(records);
    }

    public sealed record PermissionChange(bool Granted);
}
