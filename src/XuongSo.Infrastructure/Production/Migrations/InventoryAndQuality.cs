using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224102000_InventoryAndQuality")]
public sealed class InventoryAndQuality : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE dbo.Materials (
                Id int IDENTITY PRIMARY KEY,
                Code nvarchar(60) NOT NULL,
                Name nvarchar(160) NOT NULL,
                Unit nvarchar(30) NOT NULL,
                OnHand decimal(18,4) NOT NULL,
                IsDeleted bit NOT NULL,
                CONSTRAINT CK_Materials_OnHand CHECK (OnHand >= 0)
            );
            CREATE UNIQUE INDEX IX_Materials_Code ON dbo.Materials(Code);

            CREATE TABLE dbo.BomLines (
                ProductId int NOT NULL REFERENCES dbo.Products(Id),
                MaterialId int NOT NULL REFERENCES dbo.Materials(Id),
                QuantityPerUnit decimal(18,4) NOT NULL,
                WastePercent decimal(9,4) NOT NULL,
                CONSTRAINT PK_BomLines PRIMARY KEY (ProductId, MaterialId),
                CONSTRAINT CK_BomLines_Quantities CHECK (QuantityPerUnit > 0 AND WastePercent >= 0)
            );
            CREATE INDEX IX_BomLines_MaterialId ON dbo.BomLines(MaterialId);

            CREATE TABLE dbo.StockIssues (
                Id int IDENTITY PRIMARY KEY,
                WorkOrderId int NOT NULL REFERENCES dbo.WorkOrders(Id),
                MaterialId int NOT NULL REFERENCES dbo.Materials(Id),
                Quantity decimal(18,4) NOT NULL,
                Status int NOT NULL,
                CreatedBy nvarchar(200) NOT NULL,
                CreatedAt datetimeoffset NOT NULL,
                ApprovedBy nvarchar(200) NULL,
                ApprovedAt datetimeoffset NULL,
                CONSTRAINT CK_StockIssues_Quantity CHECK (Quantity > 0),
                CONSTRAINT CK_StockIssues_Status CHECK (
                    (Status = 2 AND ApprovedBy IS NOT NULL AND ApprovedAt IS NOT NULL)
                    OR (Status IN (0, 1, 3) AND ApprovedBy IS NULL AND ApprovedAt IS NULL)
                )
            );
            CREATE INDEX IX_StockIssues_WorkOrderId_MaterialId_Status
                ON dbo.StockIssues(WorkOrderId, MaterialId, Status);
            CREATE INDEX IX_StockIssues_MaterialId ON dbo.StockIssues(MaterialId);

            CREATE TABLE dbo.DefectEntries (
                Id int IDENTITY PRIMARY KEY,
                OutputEntryId int NOT NULL REFERENCES dbo.OutputEntries(Id),
                DefectCode nvarchar(60) COLLATE Latin1_General_100_BIN2 NOT NULL,
                Quantity int NOT NULL,
                CONSTRAINT CK_DefectEntries_Quantity CHECK (Quantity >= 0)
            );
            CREATE UNIQUE INDEX IX_DefectEntries_OutputEntryId_DefectCode
                ON dbo.DefectEntries(OutputEntryId, DefectCode);
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.DefectEntries) OR EXISTS (SELECT 1 FROM dbo.StockIssues)
                THROW 50002, 'Recorded quality and inventory records must be retained.', 1;

            DROP TABLE dbo.DefectEntries;
            DROP TABLE dbo.StockIssues;
            DROP TABLE dbo.BomLines;
            DROP TABLE dbo.Materials;
            """);
}
