using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224101500_PayrollPeriods")]
public sealed class PayrollPeriods : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.PayPeriods (
                Id int IDENTITY PRIMARY KEY,
                FromDate date NOT NULL,
                ToDate date NOT NULL,
                LockedAt datetimeoffset NULL,
                LockedBy nvarchar(200) NULL,
                CONSTRAINT CK_PayPeriods_DateRange CHECK (FromDate <= ToDate)
            );
            CREATE UNIQUE INDEX IX_PayPeriods_FromDate ON dbo.PayPeriods(FromDate);

            ALTER TABLE dbo.OutputEntries ADD
                AdjustsEntryId int NULL CONSTRAINT FK_OutputEntries_OutputEntries_AdjustsEntryId REFERENCES dbo.OutputEntries(Id),
                Reason nvarchar(500) NULL,
                ApprovedPieceRate decimal(18,4) NULL;
            """);
        migrationBuilder.Sql("""
            CREATE INDEX IX_OutputEntries_AdjustsEntryId ON dbo.OutputEntries(AdjustsEntryId);

            DECLARE @priorConstraint sysname = (
                SELECT name FROM sys.check_constraints
                WHERE parent_object_id = OBJECT_ID(N'dbo.OutputEntries')
                  AND parent_column_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.OutputEntries'), N'GoodQuantity', 'ColumnId')
            );
            IF @priorConstraint IS NOT NULL
            BEGIN
                DECLARE @dropConstraint nvarchar(max) = N'ALTER TABLE dbo.OutputEntries DROP CONSTRAINT ' + QUOTENAME(@priorConstraint);
                EXEC sys.sp_executesql @dropConstraint;
            END;

            ALTER TABLE dbo.OutputEntries ADD CONSTRAINT CK_OutputEntries_Adjustment CHECK (
                (AdjustsEntryId IS NULL AND GoodQuantity >= 0 AND Reason IS NULL)
                OR (AdjustsEntryId IS NOT NULL AND GoodQuantity <> 0 AND DefectQuantity = 0 AND Reason IS NOT NULL)
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.OutputEntries WHERE AdjustsEntryId IS NOT NULL)
                THROW 50001, 'Payroll adjustments must be retained.', 1;

            ALTER TABLE dbo.OutputEntries DROP CONSTRAINT CK_OutputEntries_Adjustment;
            ALTER TABLE dbo.OutputEntries DROP CONSTRAINT FK_OutputEntries_OutputEntries_AdjustsEntryId;
            DROP INDEX IX_OutputEntries_AdjustsEntryId ON dbo.OutputEntries;
            ALTER TABLE dbo.OutputEntries DROP COLUMN AdjustsEntryId, Reason, ApprovedPieceRate;
            ALTER TABLE dbo.OutputEntries ADD CONSTRAINT CK_OutputEntries_GoodQuantity CHECK (GoodQuantity >= 0);
            DROP TABLE dbo.PayPeriods;
            """);
}
