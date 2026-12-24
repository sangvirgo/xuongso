using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class ReportingExchangeTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Valid_excel_imports_all_rows()
    {
        using var book = new XLWorkbook();
        var products = book.Worksheets.Add("Products");
        Headers(products, "Code", "Name");
        products.Cell(2, 1).Value = "IMPORT-A";
        products.Cell(2, 2).Value = "Imported product A";
        products.Cell(3, 1).Value = "IMPORT-B";
        products.Cell(3, 2).Value = "Imported product B";
        var operations = book.Worksheets.Add("Operations");
        Headers(operations, "ProductCode", "Sequence", "Name", "SamMinutes", "PieceRate");
        for (var row = 2; row <= 3; row++)
        {
            operations.Cell(row, 1).Value = products.Cell(row, 1).GetString();
            operations.Cell(row, 2).Value = 1;
            operations.Cell(row, 3).Value = "Cut";
            operations.Cell(row, 4).Value = 3.5;
            operations.Cell(row, 5).Value = 400;
        }

        As(Http, "catalog.import");
        using var content = ExcelUpload(book);
        var response = await ExpectJson(Http.PostAsync("/api/import/catalog", content));

        Assert.Equal(4, response.GetProperty("importedRows").GetInt32());
        var imported = await InDatabase(async db =>
        {
            var ids = await db.Products.Where(x => x.Code.StartsWith("IMPORT-")).Select(x => x.Id).ToListAsync();
            return (Products: ids.Count, Operations: await db.Operations.CountAsync(x => ids.Contains(x.ProductId)));
        });
        Assert.Equal((2, 2), imported);
    }

    [Fact]
    public async Task Invalid_excel_reports_row_number_and_imports_nothing()
    {
        using var book = new XLWorkbook();
        var workers = book.Worksheets.Add("Workers");
        Headers(workers, "Code", "Name", "LineId", "IsActive");
        for (var row = 2; row <= 7; row++)
        {
            workers.Cell(row, 1).Value = $"IMPORT-W{row}";
            workers.Cell(row, 2).Value = "Imported worker";
            workers.Cell(row, 3).Value = row == 7 ? int.MaxValue : Workshop.Line.Id;
            workers.Cell(row, 4).Value = true;
        }

        As(Http, "catalog.import");
        using var content = ExcelUpload(book);
        var response = await ExpectJson(Http.PostAsync("/api/import/workers", content), HttpStatusCode.UnprocessableEntity);

        Assert.Contains(response.GetProperty("errors").EnumerateArray(),
            error => error.GetProperty("row").GetInt32() == 7 && error.GetProperty("worksheet").GetString() == "Workers");
        Assert.False(await InDatabase(db => db.Workers.AnyAsync(x => x.Code.StartsWith("IMPORT-W"))));
    }

    [Fact]
    public async Task Daily_report_export_opens_in_closedxml_with_expected_totals()
    {
        await ExpectJson(Http.PostAsJsonAsync("/api/production/output", new
        {
            bundleId = Workshop.Bundle.Id, operationId = Workshop.FirstOperation.Id, workerId = Workshop.Worker.Id,
            goodQuantity = 6, defectQuantity = 2, workDate = Today,
            defects = new[] { new { defectCode = "CUT", quantity = 2 } }
        }), HttpStatusCode.Created);
        await Record(Output(4, Workshop.LastOperation.Id));

        using var response = await Http.GetAsync($"/api/reports/daily.xlsx?date={DateParameter(Today)}&lineId={Workshop.Line.Id}");
        await AssertStatus(response, HttpStatusCode.OK);
        await using var bytes = await response.Content.ReadAsStreamAsync();
        using var book = new XLWorkbook(bytes);
        var sheet = book.Worksheet("Daily output");
        var totals = sheet.LastRowUsed()!;

        Assert.Equal("Totals", totals.Cell(1).GetString());
        Assert.Equal(10, totals.Cell(7).GetValue<int>());
        Assert.Equal(2, totals.Cell(8).GetValue<int>());
        Assert.Equal(48m, totals.Cell(9).GetValue<decimal>());
    }

    [Fact]
    public async Task Payslip_pdf_generated_non_empty()
    {
        var periodId = await RecordApprovedPayroll();

        using var response = await Http.GetAsync($"/api/reports/payroll/{periodId}/workers/{Workshop.Worker.Id}/payslip.pdf");
        await AssertStatus(response, HttpStatusCode.OK);
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.True(bytes.Length > 100);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public async Task Efficiency_matches_hand_calculation()
    {
        var secondWorkerId = await InDatabase(async db =>
        {
            var worker = new Worker
            {
                Code = "EFF-02", Name = "Second operator", LineId = Workshop.Line.Id, IsActive = true
            };
            db.Workers.Add(worker);
            await db.SaveChangesAsync();
            return worker.Id;
        });
        await Record(Output(10));
        await Record(Output(10, Workshop.LastOperation.Id, secondWorkerId));
        As(Http, "production.read", "catalog.manage");
        using var staffing = await Http.PutAsJsonAsync("/api/reports/staffing", new
        {
            lineId = Workshop.Line.Id, workDate = Today, hour = 10, headcount = 3, workingMinutes = 40
        });
        await AssertStatus(staffing, HttpStatusCode.NoContent);
        await RefreshHourly();

        // 10 × 6 SAM + 10 × 3 SAM = 90 earned minutes. Three staffed workers × 40 minutes = 120.
        var report = await ExpectJson(Http.GetAsync(EfficiencyRoute()));
        var hourly = Assert.Single(report.GetProperty("hourly").EnumerateArray());
        var daily = Assert.Single(report.GetProperty("daily").EnumerateArray());
        Assert.Equal(90m, hourly.GetProperty("earnedMinutes").GetDecimal());
        Assert.Equal(3, hourly.GetProperty("headcount").GetInt32());
        Assert.Equal(40, hourly.GetProperty("workingMinutes").GetInt32());
        Assert.Equal(120, hourly.GetProperty("workerMinutes").GetInt32());
        Assert.Equal(0.75m, hourly.GetProperty("efficiency").GetDecimal());
        Assert.Equal(0.75m, daily.GetProperty("efficiency").GetDecimal());
    }

    [Fact]
    public async Task Hourly_aggregate_job_is_idempotent()
    {
        await Record(Output(4));
        await RefreshHourly();
        var before = await ExpectJson(Http.GetAsync(EfficiencyRoute()));

        await RefreshHourly();
        var after = await ExpectJson(Http.GetAsync(EfficiencyRoute()));

        Assert.Equal(before.GetRawText(), after.GetRawText());
        var stored = await InDatabase(db => db.Set<HourlyOutput>().SingleAsync(x => x.LineId == Workshop.Line.Id));
        Assert.Equal(4L, stored.GoodQuantity);
        Assert.Equal(24m, stored.EarnedMinutes);
    }

    [Fact]
    public async Task Stored_procedure_payroll_matches_ef_calculation()
    {
        var periodId = await RecordApprovedPayroll();
        await Record(Output(3, date: Today.AddDays(1)));

        var ef = await ExpectJson(Http.GetAsync($"/api/payroll/periods/{periodId}/workers/{Workshop.Worker.Id}/payslip"));
        using var exported = await Http.GetAsync($"/api/reports/payroll/{periodId}.xlsx");
        await AssertStatus(exported, HttpStatusCode.OK);
        await using var bytes = await exported.Content.ReadAsStreamAsync();
        using var book = new XLWorkbook(bytes);
        var payroll = book.Worksheet("Payroll");

        Assert.Equal(Workshop.Worker.Id, payroll.Cell(2, 1).GetValue<int>());
        Assert.Equal(2, payroll.Cell(2, 4).GetValue<int>());
        var sqlTotal = payroll.Cell(2, 6).GetValue<decimal>();
        Assert.Equal(1_950m, sqlTotal);
        Assert.Equal(ef.GetProperty("total").GetDecimal(), sqlTotal);
    }

    private async Task<int> RecordApprovedPayroll()
    {
        var period = await ExpectJson(Http.PostAsJsonAsync("/api/payroll/periods",
            new { fromDate = Today, toDate = Today.AddDays(1) }), HttpStatusCode.Created);
        await Record(Output(5));
        await Record(Output(1, Workshop.LastOperation.Id));
        await ExpectJson(Http.PostAsJsonAsync("/api/payroll/approvals",
            new { workDate = Today, lineId = Workshop.Line.Id }));
        return period.GetProperty("id").GetInt32();
    }

    private string EfficiencyRoute() =>
        $"/api/reports/efficiency?from={DateParameter(Today)}&to={DateParameter(Today)}&lineId={Workshop.Line.Id}";

    private async Task RefreshHourly()
    {
        using var scope = App.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ReportingRefresh>().RefreshHourlyAsync(CancellationToken.None);
    }

    private static string DateParameter(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Headers(IXLWorksheet sheet, params string[] headers)
    {
        for (var index = 0; index < headers.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = headers[index];
        }
    }

    private static MultipartFormDataContent ExcelUpload(XLWorkbook book)
    {
        using var buffer = new MemoryStream();
        book.SaveAs(buffer);
        var content = new MultipartFormDataContent();
        var workbook = new ByteArrayContent(buffer.ToArray());
        workbook.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(workbook, "file", "integration.xlsx");
        return content;
    }
}
