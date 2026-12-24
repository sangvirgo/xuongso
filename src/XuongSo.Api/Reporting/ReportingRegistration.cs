using QuestPDF.Infrastructure;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;
using XuongSo.Infrastructure.Spreadsheets;

namespace XuongSo.Api.Reporting;

public static class ReportingRegistration
{
    public const string ImportPermission = "catalog.import";

    public static IServiceCollection AddReporting(this IServiceCollection services)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        services.AddScoped<WorkbookImporter>();
        services.AddScoped<ReportQueries>();
        services.AddScoped<OverviewQueries>();
        services.AddScoped(provider =>
        {
            var timeZoneId = provider.GetRequiredService<IConfiguration>()["Production:TimeZone"] ?? "Asia/Ho_Chi_Minh";
            return new ReportingRefresh(provider.GetRequiredService<ProductionDbContext>(),
                provider.GetRequiredService<TimeProvider>(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
        });
        services.AddHostedService<ReportingWorker>();
        services.AddAuthorizationBuilder().AddPolicy(ImportPermission,
            policy => policy.RequireAuthenticatedUser().RequireClaim("permission", ImportPermission)
                .RequireClaim("production_scope", "all"));

        return services;
    }
}
