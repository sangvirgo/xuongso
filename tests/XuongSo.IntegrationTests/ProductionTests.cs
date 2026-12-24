using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class ProductionTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Progress_uses_last_operation_good_qty()
    {
        await Record(Output(20));
        await Record(Output(5, Workshop.LastOperation.Id));

        var progress = await ExpectJson(Http.GetAsync($"/api/production/orders/{Workshop.Order.Id}/progress"));

        Assert.Equal(5, progress.GetProperty("finishedQuantity").GetInt32());
        Assert.Equal(20m, progress.GetProperty("completionPercentage").GetDecimal());
        var byOperation = progress.GetProperty("percentageByOperation");
        Assert.Equal(80m, byOperation.GetProperty("10").GetDecimal());
        Assert.Equal(20m, byOperation.GetProperty("20").GetDecimal());
    }

    [Fact]
    public async Task Order_marked_at_risk_when_pace_too_slow()
    {
        await Record(Output(2));
        await Record(Output(2, Workshop.LastOperation.Id));

        var progress = await ExpectJson(Http.GetAsync($"/api/production/orders/{Workshop.Order.Id}/progress"));

        progress.GetProperty("atRisk").GetBoolean().Should().BeTrue();
        using var scope = App.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ReportingRefresh>().RefreshOrderRiskAsync(CancellationToken.None);
        var order = await InDatabase(db => db.WorkOrders.SingleAsync(x => x.Id == Workshop.Order.Id));
        Assert.Equal(WorkOrderStatus.AtRisk, order.Status);
    }

    [Fact]
    public async Task Cannot_record_more_than_bundle_quantity()
    {
        await Record(Output(Workshop.Bundle.Quantity - 1));
        await Record(Output(1));

        var error = await ExpectJson(Http.PostAsJsonAsync("/api/production/output", Output(1)),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("BundleQuantityExceeded", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Later_operation_cannot_exceed_previous_when_sequence_enforced()
    {
        await Record(Output(5));
        await Record(Output(5, Workshop.LastOperation.Id));

        var error = await ExpectJson(Http.PostAsJsonAsync("/api/production/output", Output(1, Workshop.LastOperation.Id)),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("PreviousOperationExceeded", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Inactive_worker_rejected()
    {
        var error = await ExpectJson(Http.PostAsJsonAsync("/api/production/output", Output(1, worker: Workshop.InactiveWorker.Id)),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("InactiveWorker", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Worker_from_other_line_rejected()
    {
        var error = await ExpectJson(Http.PostAsJsonAsync("/api/production/output", Output(1, worker: Workshop.OtherWorker.Id)),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("WorkerFromOtherLine", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Concurrent_edit_returns_409()
    {
        var recorded = await Record(Output(2));
        var route = $"/api/production/output/{recorded.GetProperty("id").GetInt32()}";
        var firstRead = await ExpectJson(Http.GetAsync(route));
        var secondRead = await ExpectJson(Http.GetAsync(route));

        await ExpectJson(Http.PutAsJsonAsync(route, new
        {
            output = Output(3),
            rowVersion = firstRead.GetProperty("rowVersion").GetString()
        }));
        var error = await ExpectJson(Http.PutAsJsonAsync(route, new
        {
            output = Output(4),
            rowVersion = secondRead.GetProperty("rowVersion").GetString()
        }), HttpStatusCode.Conflict);

        Assert.Equal("stale_version", error.GetProperty("detail").GetString());
        var saved = await ExpectJson(Http.GetAsync(route));
        Assert.Equal(3, saved.GetProperty("goodQuantity").GetInt32());
    }

    [Fact]
    public async Task Recording_output_pushes_signalr_event()
    {
        var signal = new TaskCompletionSource<OutputChangedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(App.Server.BaseAddress, "/hubs/production"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => App.Server.CreateHandler();
                options.Headers[TestAuthentication.PermissionsHeader] = "production.read";
                options.Headers[TestAuthentication.LineHeader] = Workshop.Line.Id.ToString(CultureInfo.InvariantCulture);
            }).Build();
        using var subscription = connection.On<OutputChangedEvent>("OutputChanged", change => { signal.TrySetResult(change); });
        await connection.StartAsync();
        await connection.InvokeAsync("SubscribeToLine", Workshop.Line.Id);

        var entry = await Record(Output(1));
        var change = await signal.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(new OutputChangedEvent(Workshop.Line.Id, Workshop.Bundle.Id, entry.GetProperty("id").GetInt32()), change);
    }
}

[Collection("SQL Server")]
public sealed class SequenceDisabledTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    protected override bool EnforceSequence => false;

    [Fact]
    public async Task Sequence_check_skipped_when_disabled()
    {
        var entry = await Record(Output(1, Workshop.LastOperation.Id));

        Assert.Equal(Workshop.LastOperation.Id, entry.GetProperty("operationId").GetInt32());
        Assert.Equal(1, entry.GetProperty("goodQuantity").GetInt32());
    }
}
