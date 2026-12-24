using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace XuongSo.IntegrationTests;

[Collection("SQL Server")]
public sealed class AuthorizationTests(SqlServerFixture sql) : SqlIntegrationTest(sql)
{
    [Fact]
    public async Task Endpoint_without_permission_returns_403()
    {
        As(Http, "production.read");

        using var response = await Http.PostAsJsonAsync("/api/production/output", Output(1));

        await AssertStatus(response, HttpStatusCode.Forbidden);
        Assert.False(await InDatabase(db => db.OutputEntries.AnyAsync()));
    }

    [Fact]
    public async Task Team_lead_sees_only_own_line()
    {
        As(Http, Workshop.Line.Id, "production.read", "production.write");

        var bundle = await ExpectJson(Http.GetAsync($"/api/production/bundles/by-qr/{Workshop.Bundle.QrCode}"));
        using var otherBundle = await Http.GetAsync($"/api/production/bundles/by-qr/{Workshop.OtherBundle.QrCode}");
        using var otherOrder = await Http.GetAsync($"/api/production/orders/{Workshop.OtherOrder.Id}/progress");
        using var otherWrite = await Http.PostAsJsonAsync("/api/production/output",
            Output(1, worker: Workshop.OtherWorker.Id) with { BundleId = Workshop.OtherBundle.Id });

        Assert.Equal(Workshop.Line.Id, bundle.GetProperty("lineId").GetInt32());
        await AssertStatus(otherBundle, HttpStatusCode.NotFound);
        await AssertStatus(otherOrder, HttpStatusCode.NotFound);
        await AssertStatus(otherWrite, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Every_change_writes_audit_log_with_old_and_new()
    {
        var entry = await Record(Output(3));
        var id = entry.GetProperty("id").GetInt32();
        await ExpectJson(Http.PutAsJsonAsync($"/api/production/output/{id}", new
        {
            output = Output(5),
            rowVersion = entry.GetProperty("rowVersion").GetString()
        }));

        As(Http, "security.manage");
        var audit = await ExpectJson(Http.GetAsync("/api/security/audit?entity=OutputEntry"));
        var records = audit.EnumerateArray()
            .Where(row => row.GetProperty("entityId").GetString() == id.ToString(CultureInfo.InvariantCulture));
        Assert.Collection(records, modified =>
        {
            Assert.Equal("Modified", modified.GetProperty("action").GetString());
            Assert.Equal(TestAuthentication.UserId, modified.GetProperty("userId").GetString());
            Assert.Equal(Now, modified.GetProperty("at").GetDateTimeOffset());
            Assert.Equal(3, SnapshotQuantity(modified, "oldJson"));
            Assert.Equal(5, SnapshotQuantity(modified, "newJson"));
        }, added =>
        {
            Assert.Equal("Added", added.GetProperty("action").GetString());
            Assert.Equal(JsonValueKind.Null, added.GetProperty("oldJson").ValueKind);
            Assert.Equal(3, SnapshotQuantity(added, "newJson"));
        });
    }

    [Fact]
    public async Task Catalog_delete_is_soft()
    {
        As(Http, "production.read", "catalog.manage");
        using var response = await Http.DeleteAsync($"/api/production/products/{Workshop.Product.Id}");
        await AssertStatus(response, HttpStatusCode.NoContent);

        Assert.False(await InDatabase(db => db.Products.AnyAsync(x => x.Id == Workshop.Product.Id)));
        var persisted = await InDatabase(db => db.Products.IgnoreQueryFilters().SingleAsync(x => x.Id == Workshop.Product.Id));
        Assert.True(persisted.IsDeleted);
        Assert.Equal(Workshop.Product.Code, persisted.Code);
    }

    private static int SnapshotQuantity(JsonElement row, string field)
    {
        using var snapshot = JsonDocument.Parse(row.GetProperty(field).GetString()!);
        return snapshot.RootElement.GetProperty("GoodQuantity").GetInt32();
    }
}
