using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Testcontainers.MsSql;
using XuongSo.Infrastructure.Production;

namespace XuongSo.IntegrationTests;

[CollectionDefinition("SQL Server")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _server = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ForNewDatabase() => new SqlConnectionStringBuilder(_server.GetConnectionString())
    {
        InitialCatalog = $"XuongSoTest_{Guid.NewGuid():N}"
    }.ConnectionString;

    public Task InitializeAsync() => _server.StartAsync();

    public Task DisposeAsync() => _server.DisposeAsync().AsTask();
}

public abstract class SqlIntegrationTest(SqlServerFixture sql) : IAsyncLifetime
{
    protected static readonly DateTimeOffset Now = new(2026, 12, 24, 3, 0, 0, TimeSpan.Zero);
    protected static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);
    protected virtual bool EnforceSequence => true;
    protected WebApplicationFactory<Program> App { get; private set; } = null!;
    protected HttpClient Http { get; private set; } = null!;
    protected WorkshopData Workshop { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        App = new TestFactory(sql.ForNewDatabase(), EnforceSequence);
        Http = App.CreateClient();
        As(Http, "production.read", "production.write", "payroll.approve-output", "payroll.adjust-output",
            "payroll.manage-periods", "payroll.read");
        Workshop = await InDatabase(CreateWorkshop);
    }

    public async Task DisposeAsync()
    {
        Http.Dispose();
        await App.DisposeAsync();
    }

    protected static void As(HttpClient http, params string[] permissions) =>
        As(http, null, permissions);

    protected static void As(HttpClient http, int? lineId, params string[] permissions)
    {
        http.DefaultRequestHeaders.Remove(TestAuthentication.PermissionsHeader);
        http.DefaultRequestHeaders.Remove(TestAuthentication.LineHeader);
        http.DefaultRequestHeaders.Add(TestAuthentication.PermissionsHeader, string.Join(',', permissions));
        if (lineId is int line)
        {
            http.DefaultRequestHeaders.Add(TestAuthentication.LineHeader,
                line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    protected async Task<TResult> InDatabase<TResult>(Func<ProductionDbContext, Task<TResult>> action)
    {
        using var scope = App.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ProductionDbContext>());
    }

    protected RecordOutput Output(int quantity, int? operation = null, int? worker = null, DateOnly? date = null) =>
        new(Workshop.Bundle.Id, operation ?? Workshop.FirstOperation.Id, worker ?? Workshop.Worker.Id,
            quantity, 0, date ?? Today);

    protected Task<JsonElement> Record(RecordOutput input) =>
        ExpectJson(Http.PostAsJsonAsync("/api/production/output", input), HttpStatusCode.Created);

    protected static async Task<JsonElement> ExpectJson(
        Task<HttpResponseMessage> request, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var response = await request;
        await AssertStatus(response, status);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    protected static async Task AssertStatus(HttpResponseMessage response, HttpStatusCode status)
    {
        var detail = response.StatusCode == status ? null : await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status,
            $"Expected {(int)status}, received {(int)response.StatusCode}. {detail}");
    }

    private static async Task<WorkshopData> CreateWorkshop(ProductionDbContext db)
    {
        var line = new Line { Name = "Integration Line 1" };
        var otherLine = new Line { Name = "Integration Line 2" };
        var product = new Product { Code = "INTEGRATION-P", Name = "Integration product" };
        db.AddRange(line, otherLine, product);
        await db.SaveChangesAsync();

        var first = new Operation { ProductId = product.Id, Sequence = 10, Name = "Cut", PieceRate = 300, SamMinutes = 6 };
        var last = new Operation { ProductId = product.Id, Sequence = 20, Name = "Sew", PieceRate = 450, SamMinutes = 3 };
        var worker = new Worker { Code = "W-1", Name = "Worker One", LineId = line.Id, IsActive = true };
        var inactive = new Worker { Code = "W-2", Name = "Worker Two", LineId = line.Id };
        var otherWorker = new Worker { Code = "W-3", Name = "Worker Three", LineId = otherLine.Id, IsActive = true };
        var order = new WorkOrder
        {
            Code = "INTEGRATION-ORDER", ProductId = product.Id, LineId = line.Id, Quantity = 25,
            DueDate = Today.AddDays(2), Status = WorkOrderStatus.InProgress
        };
        var otherOrder = new WorkOrder
        {
            Code = "OTHER-ORDER", ProductId = product.Id, LineId = otherLine.Id, Quantity = 25,
            DueDate = Today.AddDays(2), Status = WorkOrderStatus.InProgress
        };
        db.AddRange(first, last, worker, inactive, otherWorker, order, otherOrder);
        await db.SaveChangesAsync();

        var bundle = new Bundle { Number = 1, QrCode = "TEST-BUNDLE", Quantity = 25, WorkOrderId = order.Id };
        var otherBundle = new Bundle { Number = 1, QrCode = "OTHER-BUNDLE", Quantity = 25, WorkOrderId = otherOrder.Id };
        db.AddRange(bundle, otherBundle);
        await db.SaveChangesAsync();
        return new WorkshopData(line, otherLine, product, first, last, worker, inactive, otherWorker, order, otherOrder,
            bundle, otherBundle);
    }

    protected sealed record WorkshopData(
        Line Line, Line OtherLine, Product Product, Operation FirstOperation, Operation LastOperation, Worker Worker,
        Worker InactiveWorker, Worker OtherWorker, WorkOrder Order, WorkOrder OtherOrder, Bundle Bundle, Bundle OtherBundle);

    private sealed class TestFactory(string connectionString, bool enforceSequence) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:Production", connectionString);
            builder.UseSetting("Authentication:SigningKey", "integration-test-signing-key-for-local-host");
            builder.UseSetting("Database:Migrate", "true");
            builder.UseSetting("Demo:Enabled", "false");
            builder.UseSetting("Reporting:EnableBackgroundRefresh", "false");
            builder.UseSetting("Production:EnforceSequence", enforceSequence.ToString());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock());
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthentication.SchemeName;
                    options.DefaultChallengeScheme = TestAuthentication.SchemeName;
                    options.DefaultForbidScheme = TestAuthentication.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthentication>(TestAuthentication.SchemeName, _ => { });
            });
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

public sealed class TestAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "IntegrationTest";
    public const string PermissionsHeader = "X-Test-Permissions";
    public const string LineHeader = "X-Test-Line";
    public const string UserId = "integration-actor";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(PermissionsHeader, out var permissions))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = permissions.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(permission => new Claim("permission", permission)).ToList();
        claims.Add(new Claim("sub", UserId));
        claims.Add(new Claim(ClaimTypes.NameIdentifier, UserId));
        if (Request.Headers.TryGetValue(LineHeader, out var line))
        {
            claims.Add(new Claim("line_id", line.ToString()));
        }
        else
        {
            claims.Add(new Claim("production_scope", "all"));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
