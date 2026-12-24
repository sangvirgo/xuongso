using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace XuongSo.Infrastructure.Production.Migrations;

[DbContext(typeof(ProductionDbContext))]
[Migration("20261224105000_ReportingObjects")]
public sealed class ReportingObjects : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.HourlyOutput (
                LineId int NOT NULL,
                Hour datetime2(0) NOT NULL,
                GoodQuantity bigint NOT NULL,
                EarnedMinutes decimal(25,4) NOT NULL,
                Headcount int NOT NULL,
                CONSTRAINT PK_HourlyOutput PRIMARY KEY (LineId, Hour),
                CONSTRAINT FK_HourlyOutput_Lines_LineId FOREIGN KEY (LineId) REFERENCES dbo.Lines(Id)
            );
            CREATE INDEX IX_HourlyOutput_Hour_LineId ON dbo.HourlyOutput(Hour, LineId);
            """);

        migrationBuilder.Sql("""
            EXEC(N'
                CREATE VIEW dbo.vw_HourlyOutput AS
                SELECT orders.LineId,
                       bucket.Hour,
                       SUM(CONVERT(bigint, entry.GoodQuantity)) AS GoodQuantity,
                       CONVERT(decimal(25,4), SUM(operation.SamMinutes * entry.GoodQuantity)) AS EarnedMinutes,
                       COUNT(DISTINCT entry.WorkerId) AS Headcount
                FROM dbo.OutputEntries AS entry
                INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
                INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
                INNER JOIN dbo.Operations AS operation ON operation.Id = entry.OperationId
                CROSS APPLY (VALUES (DATEADD(hour,
                    DATEPART(hour, entry.RecordedAt AT TIME ZONE ''SE Asia Standard Time''),
                    CONVERT(datetime2(0), entry.WorkDate)))) AS bucket(Hour)
                WHERE entry.IsVoided = 0
                GROUP BY orders.LineId, bucket.Hour;
            ');
            """);

        migrationBuilder.Sql("""
            EXEC(N'
                CREATE PROCEDURE dbo.sp_PayrollForPeriod
                    @PeriodId int,
                    @WorkerId int = NULL
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SELECT worker.Id AS WorkerId, worker.Code AS WorkerCode, worker.Name AS WorkerName,
                           COUNT_BIG(*) AS EntryCount,
                           SUM(CONVERT(bigint, entry.GoodQuantity)) AS GoodQuantity,
                           CONVERT(decimal(25,4), SUM(entry.ApprovedPieceRate * entry.GoodQuantity)) AS Total
                    FROM dbo.PayPeriods AS payPeriod
                    INNER JOIN dbo.OutputEntries AS entry ON entry.WorkDate BETWEEN payPeriod.FromDate AND payPeriod.ToDate
                    INNER JOIN dbo.Workers AS worker ON worker.Id = entry.WorkerId
                    WHERE payPeriod.Id = @PeriodId
                      AND (@WorkerId IS NULL OR worker.Id = @WorkerId)
                      AND entry.IsVoided = 0
                      AND entry.Status = 1
                      AND entry.ApprovedPieceRate IS NOT NULL
                    GROUP BY worker.Id, worker.Code, worker.Name
                    ORDER BY worker.Code, worker.Id;
                END;
            ');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP PROCEDURE dbo.sp_PayrollForPeriod;
            DROP VIEW dbo.vw_HourlyOutput;
            DROP TABLE dbo.HourlyOutput;
            """);
}
