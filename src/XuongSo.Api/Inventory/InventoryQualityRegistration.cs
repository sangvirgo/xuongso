using XuongSo.Api.Production;
using XuongSo.Infrastructure.Inventory;

namespace XuongSo.Api.Inventory;

public static class InventoryPermissions
{
    public const string Read = "inventory.read";
    public const string Issue = "inventory.issue";
    public const string ManageBom = "inventory.manage-bom";
    public const string ApproveOverissue = "inventory.approve-overissue";
}

public static class QualityPermissions
{
    public const string Read = "quality.read";
}

public static class InventoryQualityRegistration
{
    public static IServiceCollection AddInventoryQuality(this IServiceCollection services)
    {
        services.AddScoped<InventoryWriter>();

        var authorization = services.AddAuthorizationBuilder();
        foreach (var permission in new[]
                 {
                     InventoryPermissions.Read, InventoryPermissions.Issue,
                     InventoryPermissions.ApproveOverissue, QualityPermissions.Read
                 })
        {
            authorization.AddPolicy(permission, policy => policy.RequireAuthenticatedUser()
                .RequireClaim("permission", permission)
                .RequireAssertion(context => ProductionAccess.CanAccessProduction(context.User)));
        }

        authorization.AddPolicy(InventoryPermissions.ManageBom, policy => policy.RequireAuthenticatedUser()
            .RequireClaim("permission", InventoryPermissions.ManageBom)
            .RequireClaim("production_scope", "all"));
        return services;
    }
}
