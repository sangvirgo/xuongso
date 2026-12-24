using Microsoft.AspNetCore.Authentication.JwtBearer;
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
builder.Services.AddDbContext<ProductionDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Production")));
builder.Services.AddScoped<OutputWriter>();
builder.Services.AddScoped<PayrollService>();
builder.Services.AddScoped<AdjustmentWriter>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = builder.Configuration["Authentication:Authority"];
    options.Audience = builder.Configuration["Authentication:Audience"];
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

app.Run();

public partial class Program;
