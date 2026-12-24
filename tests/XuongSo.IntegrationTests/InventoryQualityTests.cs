using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Inventory;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class InventoryQualityTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Issue_within_norm_auto_approved()
    {
        var material = await AddMaterial();
        AsInventory();

        var issue = await CreateIssue(material.Id, 55);

        Assert.Equal("Approved", issue.GetProperty("status").GetString());
        Assert.Equal(45m, await Stock(material.Id));
    }

    [Fact]
    public async Task Over_norm_issue_goes_pending()
    {
        var material = await AddMaterial();
        AsInventory();
        await CreateIssue(material.Id, 54);

        var issue = await CreateIssue(material.Id, 2);

        Assert.Equal("Pending", issue.GetProperty("status").GetString());
        Assert.Equal(46m, await Stock(material.Id));
    }

    [Fact]
    public async Task Pending_issue_needs_overissue_permission()
    {
        var material = await AddMaterial();
        AsInventory();
        var issue = await CreateIssue(material.Id, 56);
        var route = $"/api/inventory/issues/{issue.GetProperty("id").GetInt32()}/approve";

        using var forbidden = await Http.PostAsync(route, null);
        await AssertStatus(forbidden, HttpStatusCode.Forbidden);
        Assert.Equal(100m, await Stock(material.Id));

        AsInventory(canApprove: true);
        var approved = await ExpectJson(Http.PostAsync(route, null));
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal(44m, await Stock(material.Id));
    }

    [Fact]
    public async Task Stock_never_negative()
    {
        var material = await AddMaterial(onHand: 10);
        AsInventory();
        var pending = await CreateIssue(material.Id, 56);
        AsInventory(canApprove: true);

        var route = $"/api/inventory/issues/{pending.GetProperty("id").GetInt32()}/approve";
        using var response = await Http.PostAsync(route, null);
        await AssertStatus(response, HttpStatusCode.Conflict);
        Assert.Equal(10m, await Stock(material.Id));
        Assert.Equal("Pending", await IssueStatus(pending.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Approval_and_stock_deduction_are_atomic()
    {
        var material = await AddMaterial();
        AsInventory(canApprove: true);
        var pending = await CreateIssue(material.Id, 56);
        var issueId = pending.GetProperty("id").GetInt32();
        // Force the issue update to fail after the material balance has been written in the transaction.
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE dbo.StockIssues ADD CONSTRAINT CK_Integration_RejectApproval CHECK (Status <> 2)
            """));

        using var response = await Http.PostAsync($"/api/inventory/issues/{issueId}/approve", null);

        await AssertStatus(response, HttpStatusCode.InternalServerError);
        Assert.Equal(100m, await Stock(material.Id));
        Assert.Equal("Pending", await IssueStatus(issueId));
    }

    [Fact]
    public async Task Defect_pareto_groups_by_operation_and_worker()
    {
        var secondWorker = await InDatabase(async db =>
        {
            var worker = new XuongSo.Infrastructure.Production.Worker
            {
                Code = "W-4", Name = "Worker Four", IsActive = true, LineId = Workshop.Line.Id
            };
            db.Workers.Add(worker);
            await db.SaveChangesAsync();
            return worker;
        });
        await RecordDefects(Workshop.FirstOperation.Id, Workshop.Worker.Id, 12, "CUT", 3);
        await RecordDefects(Workshop.FirstOperation.Id, Workshop.Worker.Id, 2, "CUT", 1);
        await RecordDefects(Workshop.LastOperation.Id, secondWorker.Id, 8, "SEAM", 2);
        As(Http, "quality.read");

        var date = Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var report = await ExpectJson(Http.GetAsync(
            $"/api/quality/pareto?fromDate={date}&toDate={date}&lineId={Workshop.Line.Id}&workOrderId={Workshop.Order.Id}"));

        Assert.Collection(report.GetProperty("byOperation").EnumerateArray(),
            row => AssertGroup(row, "operationId", Workshop.FirstOperation.Id, "CUT", 4),
            row => AssertGroup(row, "operationId", Workshop.LastOperation.Id, "SEAM", 2));
        Assert.Collection(report.GetProperty("byWorker").EnumerateArray(),
            row => AssertGroup(row, "workerId", Workshop.Worker.Id, "CUT", 4),
            row => AssertGroup(row, "workerId", secondWorker.Id, "SEAM", 2));
    }

    private Task<Material> AddMaterial(decimal onHand = 100) =>
        InDatabase(async db =>
        {
            var material = new Material { Code = "FABRIC-A", Name = "Test fabric", Unit = "m", OnHand = onHand };
            db.Add(material);
            await db.SaveChangesAsync();
            db.Add(new BomLine
            {
                ProductId = Workshop.Product.Id, MaterialId = material.Id, QuantityPerUnit = 2, WastePercent = 10
            });
            await db.SaveChangesAsync();
            return material;
        });

    private void AsInventory(bool canApprove = false) =>
        As(Http, canApprove
            ? ["inventory.read", "inventory.issue", "inventory.approve-overissue"]
            : ["inventory.read", "inventory.issue"]);

    private Task<JsonElement> CreateIssue(int materialId, decimal quantity) =>
        ExpectJson(Http.PostAsJsonAsync("/api/inventory/issues", new { workOrderId = Workshop.Order.Id, materialId, quantity }),
            HttpStatusCode.Created);

    private async Task<decimal> Stock(int materialId)
    {
        var materials = await ExpectJson(Http.GetAsync("/api/inventory/materials"));
        return materials.EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == materialId)
            .GetProperty("onHand").GetDecimal();
    }

    private async Task<string?> IssueStatus(int issueId)
    {
        var issues = await ExpectJson(Http.GetAsync($"/api/inventory/issues?workOrderId={Workshop.Order.Id}"));
        return issues.EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == issueId)
            .GetProperty("status").GetString();
    }

    private Task<JsonElement> RecordDefects(int operationId, int workerId, int goodQuantity, string defectCode, int quantity) =>
        ExpectJson(Http.PostAsJsonAsync("/api/production/output", new
        {
            bundleId = Workshop.Bundle.Id, operationId, workerId, goodQuantity, defectQuantity = quantity, workDate = Today,
            defects = new[] { new { defectCode, quantity } }
        }), HttpStatusCode.Created);

    private static void AssertGroup(JsonElement row, string field, int id, string code, int quantity)
    {
        Assert.Equal(id, row.GetProperty(field).GetInt32());
        Assert.Equal(code, row.GetProperty("defectCode").GetString());
        Assert.Equal(quantity, row.GetProperty("quantity").GetInt32());
    }
}
