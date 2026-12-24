using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class PayrollTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Payroll_counts_only_approved_output()
    {
        var periodId = await CreatePeriod(Today.AddDays(-1), Today);
        var approved = await Record(Output(4, date: Today.AddDays(-1)));
        await Record(Output(5));
        await ApproveDay(Today.AddDays(-1));

        var payslip = await Payslip(periodId);

        Assert.Equal(1_200m, payslip.GetProperty("total").GetDecimal());
        var line = Assert.Single(payslip.GetProperty("lines").EnumerateArray());
        Assert.Equal(approved.GetProperty("id").GetInt32(), line.GetProperty("entryId").GetInt32());
    }

    [Fact]
    public async Task Approved_entry_cannot_be_edited_or_deleted()
    {
        var entry = await Record(Output(3));
        await ApproveDay(Today);
        var route = $"/api/production/output/{entry.GetProperty("id").GetInt32()}";
        var approved = await ExpectJson(Http.GetAsync(route));

        var edit = await ExpectJson(Http.PutAsJsonAsync(route, new
        {
            output = Output(4),
            rowVersion = approved.GetProperty("rowVersion").GetString()
        }), HttpStatusCode.Conflict);
        using var deleted = await Http.DeleteAsync(route);

        Assert.Equal("approved_entry", edit.GetProperty("detail").GetString());
        await AssertStatus(deleted, HttpStatusCode.Conflict);
        Assert.Equal(3, (await ExpectJson(Http.GetAsync(route))).GetProperty("goodQuantity").GetInt32());
    }

    [Fact]
    public async Task Locked_period_rejects_edit()
    {
        var periodId = await CreatePeriod(Today, Today);
        var entry = await Record(Output(3));
        var lockRoute = $"/api/payroll/periods/{periodId}/lock";
        var refused = await ExpectJson(Http.PutAsync(lockRoute, null), HttpStatusCode.Conflict);
        Assert.Equal("unapproved_output", refused.GetProperty("detail").GetString());
        await ApproveDay(Today);
        var outputRoute = $"/api/production/output/{entry.GetProperty("id").GetInt32()}";
        var approved = await ExpectJson(Http.GetAsync(outputRoute));
        using var locked = await Http.PutAsync(lockRoute, null);
        await AssertStatus(locked, HttpStatusCode.NoContent);

        var error = await ExpectJson(Http.PutAsJsonAsync(outputRoute, new
        {
            output = Output(1),
            rowVersion = approved.GetProperty("rowVersion").GetString()
        }), HttpStatusCode.Conflict);

        Assert.Equal("period_locked", error.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Adjustment_requires_reason_and_lands_in_open_period()
    {
        var yesterday = Today.AddDays(-1);
        var originalPeriod = await CreatePeriod(yesterday, yesterday);
        var openPeriod = await CreatePeriod(Today, Today);
        var original = await Record(Output(5, date: yesterday));
        await ApproveDay(yesterday);
        using var locked = await Http.PutAsync($"/api/payroll/periods/{originalPeriod}/lock", null);
        await AssertStatus(locked, HttpStatusCode.NoContent);
        var route = $"/api/payroll/output/{original.GetProperty("id").GetInt32()}/adjustments";

        await ExpectJson(Http.PostAsJsonAsync(route, new { goodQuantityDelta = -1, workDate = Today, reason = " " }),
            HttpStatusCode.UnprocessableEntity);
        await ExpectJson(Http.PostAsJsonAsync(route, new { goodQuantityDelta = -1, workDate = yesterday, reason = "Recount" }),
            HttpStatusCode.Conflict);
        var adjustment = await ExpectJson(Http.PostAsJsonAsync(route,
            new { goodQuantityDelta = -1, workDate = Today, reason = "Recount" }), HttpStatusCode.Created);
        await ApproveDay(Today);

        Assert.Equal(original.GetProperty("id").GetInt32(), adjustment.GetProperty("adjustsEntryId").GetInt32());
        Assert.Equal("Recount", adjustment.GetProperty("reason").GetString());
        Assert.Equal(1_500m, (await Payslip(originalPeriod)).GetProperty("total").GetDecimal());
        Assert.Equal(-300m, (await Payslip(openPeriod)).GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Payslip_lines_trace_back_to_bundles()
    {
        var periodId = await CreatePeriod(Today, Today);
        var entry = await Record(Output(2));
        await ApproveDay(Today);

        var line = Assert.Single((await Payslip(periodId)).GetProperty("lines").EnumerateArray());

        Assert.Equal(entry.GetProperty("id").GetInt32(), line.GetProperty("entryId").GetInt32());
        Assert.Equal(Workshop.Bundle.Id, line.GetProperty("bundleId").GetInt32());
        Assert.Equal(Workshop.Bundle.QrCode, line.GetProperty("bundleQrCode").GetString());
        Assert.Equal(Workshop.FirstOperation.Name, line.GetProperty("operationName").GetString());
        Assert.Equal(600m, line.GetProperty("amount").GetDecimal());
    }

    private async Task<int> CreatePeriod(DateOnly fromDate, DateOnly toDate)
    {
        var period = await ExpectJson(Http.PostAsJsonAsync("/api/payroll/periods", new { fromDate, toDate }),
            HttpStatusCode.Created);
        return period.GetProperty("id").GetInt32();
    }

    private Task<JsonElement> ApproveDay(DateOnly date) =>
        ExpectJson(Http.PostAsJsonAsync("/api/payroll/approvals", new { workDate = date, lineId = Workshop.Line.Id }));

    private Task<JsonElement> Payslip(int periodId) =>
        ExpectJson(Http.GetAsync($"/api/payroll/periods/{periodId}/workers/{Workshop.Worker.Id}/payslip"));
}
