using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224104100_OutputVoiding")]
public sealed class OutputVoiding : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            ALTER TABLE dbo.OutputEntries ADD
                IsVoided bit NOT NULL CONSTRAINT DF_OutputEntries_IsVoided DEFAULT (0),
                VoidReason nvarchar(500) NULL;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.OutputEntries WHERE IsVoided = 1)
                THROW 50001, 'Voided production entries must be retained.', 1;
            ALTER TABLE dbo.OutputEntries DROP CONSTRAINT DF_OutputEntries_IsVoided;
            ALTER TABLE dbo.OutputEntries DROP COLUMN IsVoided, VoidReason;
            """);
}
