using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class OverviewTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Overview_counts_finished_goods_from_last_operation_and_ranks_defects()
    {
        await RecordWithDefects(8, ("SKIP", 3), ("STAIN", 1));
        await Record(Output(6, Workshop.LastOperation.Id));

        var report = await ExpectJson(Http.GetAsync("/api/reports/overview"));

        var day = Assert.Single(report.GetProperty("days").EnumerateArray());
        Assert.Equal(6, day.GetProperty("finishedQuantity").GetInt32());
        Assert.Equal(14, day.GetProperty("goodQuantity").GetInt32());
        Assert.Equal(4, day.GetProperty("defectQuantity").GetInt32());

        var defects = report.GetProperty("defects").EnumerateArray().ToArray();
        Assert.Equal(["SKIP", "STAIN"], defects.Select(x => x.GetProperty("defectCode").GetString()));
        Assert.Equal([75m, 100m], defects.Select(x => x.GetProperty("cumulativePercent").GetDecimal()));

        var activity = report.GetProperty("activity").EnumerateArray().ToArray();
        Assert.Equal(["Sew", "Cut"], activity.Select(x => x.GetProperty("operationName").GetString()));
    }

    [Fact]
    public async Task Overview_compares_recent_pace_with_the_pace_needed_for_the_due_date()
    {
        // 25 pieces due in 2 days, 9 finished today: pace 9 / 3 = 3 a day, 16 left over 2 days = 8 a day.
        await Record(Output(9));
        await Record(Output(9, Workshop.LastOperation.Id));

        var order = OrderNamed(await ExpectJson(Http.GetAsync("/api/reports/overview")), Workshop.Order.Code);

        Assert.Equal(9, order.GetProperty("finishedQuantity").GetInt32());
        Assert.Equal(3m, order.GetProperty("dailyPace").GetDecimal());
        Assert.Equal(8m, order.GetProperty("requiredPace").GetDecimal());
        Assert.Equal("AtRisk", order.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Overview_shows_team_lead_only_their_line()
    {
        await Record(Output(5));
        As(Http, Workshop.OtherLine.Id, "production.read");

        var report = await ExpectJson(Http.GetAsync("/api/reports/overview"));

        Assert.Equal(Workshop.OtherLine.Id, Assert.Single(report.GetProperty("lines").EnumerateArray())
            .GetProperty("id").GetInt32());
        Assert.Equal(Workshop.OtherOrder.Code, Assert.Single(report.GetProperty("orders").EnumerateArray())
            .GetProperty("code").GetString());
        Assert.Empty(report.GetProperty("days").EnumerateArray());
        Assert.Empty(report.GetProperty("activity").EnumerateArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public async Task Overview_rejects_days_outside_the_limit(int days)
    {
        using var response = await Http.GetAsync($"/api/reports/overview?days={days}");
        await AssertStatus(response, HttpStatusCode.BadRequest);
    }

    private static JsonElement OrderNamed(JsonElement report, string code) =>
        report.GetProperty("orders").EnumerateArray().Single(x => x.GetProperty("code").GetString() == code);

    private async Task RecordWithDefects(int good, params (string Code, int Quantity)[] defects) =>
        await ExpectJson(Http.PostAsJsonAsync("/api/production/output", new
        {
            bundleId = Workshop.Bundle.Id, operationId = Workshop.FirstOperation.Id, workerId = Workshop.Worker.Id,
            goodQuantity = good, defectQuantity = defects.Sum(x => x.Quantity), workDate = Today,
            defects = defects.Select(x => new { defectCode = x.Code, quantity = x.Quantity })
        }), HttpStatusCode.Created);
}
