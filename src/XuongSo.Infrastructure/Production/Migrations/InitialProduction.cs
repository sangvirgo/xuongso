using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224090000_InitialProduction")]
public sealed class InitialProduction : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE dbo.Lines (
                Id int IDENTITY PRIMARY KEY,
                Name nvarchar(160) NOT NULL
            );

            CREATE TABLE dbo.Products (
                Id int IDENTITY PRIMARY KEY,
                Code nvarchar(60) NOT NULL,
                Name nvarchar(160) NOT NULL,
                IsDeleted bit NOT NULL
            );
            CREATE UNIQUE INDEX IX_Products_Code ON dbo.Products(Code);

            CREATE TABLE dbo.Operations (
                Id int IDENTITY PRIMARY KEY,
                ProductId int NOT NULL CONSTRAINT FK_Operations_Products_ProductId REFERENCES dbo.Products(Id),
                Sequence int NOT NULL,
                Name nvarchar(160) NOT NULL,
                SamMinutes decimal(12,4) NOT NULL,
                PieceRate decimal(18,4) NOT NULL
            );
            CREATE UNIQUE INDEX IX_Operations_ProductId_Sequence ON dbo.Operations(ProductId, Sequence);

            CREATE TABLE dbo.Workers (
                Id int IDENTITY PRIMARY KEY,
                Code nvarchar(60) NOT NULL,
                Name nvarchar(160) NOT NULL,
                LineId int NOT NULL CONSTRAINT FK_Workers_Lines_LineId REFERENCES dbo.Lines(Id),
                IsActive bit NOT NULL
            );
            CREATE UNIQUE INDEX IX_Workers_Code ON dbo.Workers(Code);
            CREATE INDEX IX_Workers_LineId ON dbo.Workers(LineId);

            CREATE TABLE dbo.WorkOrders (
                Id int IDENTITY PRIMARY KEY,
                Code nvarchar(60) NOT NULL,
                ProductId int NOT NULL CONSTRAINT FK_WorkOrders_Products_ProductId REFERENCES dbo.Products(Id),
                Quantity int NOT NULL CHECK (Quantity > 0),
                DueDate date NOT NULL,
                LineId int NOT NULL CONSTRAINT FK_WorkOrders_Lines_LineId REFERENCES dbo.Lines(Id),
                Status int NOT NULL
            );
            CREATE UNIQUE INDEX IX_WorkOrders_Code ON dbo.WorkOrders(Code);
            CREATE INDEX IX_WorkOrders_LineId ON dbo.WorkOrders(LineId);
            CREATE INDEX IX_WorkOrders_ProductId ON dbo.WorkOrders(ProductId);

            CREATE TABLE dbo.Bundles (
                Id int IDENTITY PRIMARY KEY,
                WorkOrderId int NOT NULL CONSTRAINT FK_Bundles_WorkOrders_WorkOrderId REFERENCES dbo.WorkOrders(Id),
                Number int NOT NULL,
                Quantity int NOT NULL CHECK (Quantity > 0),
                QrCode nvarchar(100) NOT NULL
            );
            CREATE UNIQUE INDEX IX_Bundles_QrCode ON dbo.Bundles(QrCode);
            CREATE UNIQUE INDEX IX_Bundles_WorkOrderId_Number ON dbo.Bundles(WorkOrderId, Number);

            CREATE TABLE dbo.OutputEntries (
                Id int IDENTITY PRIMARY KEY,
                BundleId int NOT NULL CONSTRAINT FK_OutputEntries_Bundles_BundleId REFERENCES dbo.Bundles(Id),
                OperationId int NOT NULL CONSTRAINT FK_OutputEntries_Operations_OperationId REFERENCES dbo.Operations(Id),
                WorkerId int NOT NULL CONSTRAINT FK_OutputEntries_Workers_WorkerId REFERENCES dbo.Workers(Id),
                GoodQuantity int NOT NULL CHECK (GoodQuantity >= 0),
                DefectQuantity int NOT NULL CHECK (DefectQuantity >= 0),
                WorkDate date NOT NULL,
                RecordedAt datetimeoffset NOT NULL,
                Status int NOT NULL,
                RecordedBy nvarchar(200) NOT NULL,
                RowVersion rowversion NOT NULL
            );
            CREATE INDEX IX_OutputEntries_WorkDate_BundleId ON dbo.OutputEntries(WorkDate, BundleId);
            CREATE INDEX IX_OutputEntries_WorkerId_WorkDate ON dbo.OutputEntries(WorkerId, WorkDate);
            CREATE INDEX IX_OutputEntries_BundleId_OperationId ON dbo.OutputEntries(BundleId, OperationId);
            CREATE INDEX IX_OutputEntries_OperationId ON dbo.OutputEntries(OperationId);
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP TABLE dbo.OutputEntries;
            DROP TABLE dbo.Bundles;
            DROP TABLE dbo.WorkOrders;
            DROP TABLE dbo.Workers;
            DROP TABLE dbo.Operations;
            DROP TABLE dbo.Products;
            DROP TABLE dbo.Lines;
            """);
}
