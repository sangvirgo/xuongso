using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224110000_HourlyStaffing")]
public sealed class HourlyStaffing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE dbo.LineStaffing (
            LineId int NOT NULL,
            Hour datetime2(0) NOT NULL,
            Headcount int NOT NULL,
            WorkingMinutes int NOT NULL,
            CONSTRAINT PK_LineStaffing PRIMARY KEY (LineId, Hour),
            CONSTRAINT FK_LineStaffing_Lines_LineId FOREIGN KEY (LineId) REFERENCES dbo.Lines(Id),
            CONSTRAINT CK_LineStaffing_Headcount CHECK (Headcount >= 0),
            CONSTRAINT CK_LineStaffing_WorkingMinutes CHECK (WorkingMinutes BETWEEN 0 AND 60),
            CONSTRAINT CK_LineStaffing_Hour CHECK (DATEPART(minute, Hour) = 0 AND DATEPART(second, Hour) = 0)
        );

        ALTER TABLE dbo.HourlyOutput ADD WorkingMinutes int NULL;
        UPDATE dbo.HourlyOutput SET Headcount = 0;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE dbo.HourlyOutput DROP COLUMN WorkingMinutes;
        DROP TABLE dbo.LineStaffing;
        """);
}
