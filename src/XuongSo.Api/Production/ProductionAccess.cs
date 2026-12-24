using System.Globalization;
using System.Security.Claims;

namespace XuongSo.Api.Production;

internal static class ProductionAccess
{
    public const string Read = "production.read";
    public const string Write = "production.write";

    public static bool CanAccessProduction(ClaimsPrincipal user) =>
        user.HasClaim("production_scope", "all") || AssignedLine(user).HasValue;

    public static int? AllowedLine(ClaimsPrincipal user) =>
        user.HasClaim("production_scope", "all") ? null : AssignedLine(user);

    private static int? AssignedLine(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("line_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var line)
        && line > 0 ? line : null;
}
