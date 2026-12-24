using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using XuongSo.Api.Demo;
using XuongSo.Api.Security;
using XuongSo.Api.Reporting;
using FluentValidation;
using XuongSo.Api.Validation;
using XuongSo.Api.Inventory;
using XuongSo.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Payroll;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Payroll;
using XuongSo.Infrastructure.Production;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSignalR();
builder.Services.AddSingleton<OutputNotifications>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddDbContext<ProductionDbContext>((services, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Production"))
        .AddInterceptors(services.GetRequiredService<AuditInterceptor>()));
builder.Services.AddIdentityCore<AppUser>()
    .AddRoles<IdentityRole>()
    .AddSignInManager()
    .AddEntityFrameworkStores<ProductionDbContext>();
builder.Services.AddScoped<OutputWriter>();
builder.Services.AddScoped<OutputVoider>();
builder.Services.AddScoped<PayrollService>();
builder.Services.AddScoped<AdjustmentWriter>();
builder.Services.AddInventoryQuality();
builder.Services.AddReporting();
builder.Services.AddHostedService<ShopFloorSimulator>();
builder.Services.AddScoped<IValidator<RecordOutput>, RecordOutputValidator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = builder.Configuration["Authentication:Authority"];
    var tokens = new LocalTokens(builder.Configuration, TimeProvider.System);
    options.Audience = tokens.Audience;
    if (string.IsNullOrWhiteSpace(options.Authority) && tokens.SigningKey is { } key)
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = tokens.Issuer,
            ValidateAudience = true,
            ValidAudience = tokens.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    }
    options.MapInboundClaims = false;
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            if (context.HttpContext.Request.Path.StartsWithSegments("/hubs/production") &&
                context.Request.Query.TryGetValue("access_token", out var token))
            {
                context.Token = token.ToString();
            }

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ProductionAccess.Read, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", ProductionAccess.Read)
        .RequireAssertion(context => ProductionAccess.CanAccessProduction(context.User)))
    .AddPolicy(ProductionAccess.Write, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", ProductionAccess.Write)
        .RequireAssertion(context => ProductionAccess.CanAccessProduction(context.User)))
    .AddPolicy(PayrollPermissions.Approve, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", PayrollPermissions.Approve)
        .RequireAssertion(context => ProductionAccess.CanAccessProduction(context.User)))
    .AddPolicy(PayrollPermissions.Adjust, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", PayrollPermissions.Adjust)
        .RequireAssertion(context => ProductionAccess.CanAccessProduction(context.User)))
    .AddPolicy(PayrollPermissions.Manage, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", PayrollPermissions.Manage)
        .RequireClaim("production_scope", "all"))
    .AddPolicy(PayrollPermissions.Read, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("permission", PayrollPermissions.Read)
        .RequireClaim("production_scope", "all"))
    .AddPolicy("security.manage", policy => policy.RequireClaim("permission", "security.manage")
        .RequireClaim("production_scope", "all"))
    .AddPolicy("catalog.manage", policy => policy.RequireClaim("permission", "catalog.manage")
        .RequireClaim("production_scope", "all"));

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<ProductionHub>("/hubs/production", options => options.CloseOnAuthenticationExpiration = true);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (app.Configuration.GetValue<bool>("Database:Migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ProductionDbContext>();
    await db.Database.MigrateAsync();
    if (app.Configuration.GetValue<bool>("Demo:Enabled"))
    {
        await DemoSeed.RunAsync(scope.ServiceProvider, app.Configuration);
    }
}

app.Run();

public partial class Program;
