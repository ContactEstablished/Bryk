using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bryk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddZoneThresholdsAndPctBounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "LowerPct",
                table: "AthleteSportZones",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UpperPct",
                table: "AthleteSportZones",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            // Existing overrides were absolute (watts / bpm / seconds per unit). Re-express them as
            // fractions of the sport's threshold (pace as speed: threshold / pace), drop any row whose
            // threshold is missing, then retire the absolute columns.
            // Azure SQL compiles a generated migration batch before its ADD COLUMN statements run.
            // Defer binding these column names until the preceding statements have executed.
            migrationBuilder.Sql(@"EXEC(N'
UPDATE z SET
    LowerPct = CASE WHEN z.Metric = 3
                    THEN CASE WHEN z.UpperBound IS NULL OR z.UpperBound = 0 THEN 0 ELSE ROUND(t.Thr / z.UpperBound, 6) END
                    ELSE ROUND(z.LowerBound / t.Thr, 6) END,
    UpperPct = CASE WHEN z.Metric = 3
                    THEN CASE WHEN z.LowerBound = 0 THEN NULL ELSE ROUND(t.Thr / z.LowerBound, 6) END
                    ELSE CASE WHEN z.UpperBound IS NULL THEN NULL ELSE ROUND(z.UpperBound / t.Thr, 6) END END
FROM AthleteSportZones z
CROSS APPLY (SELECT TOP 1 CAST(CASE WHEN z.Metric = 2 THEN p.Lt2 ELSE p.ThresholdValue END AS decimal(18,6)) AS Thr
             FROM AthleteSportProfiles p WHERE p.AthleteId = z.AthleteId AND p.Sport = z.Sport) t
WHERE t.Thr > 0;

DELETE z FROM AthleteSportZones z
WHERE NOT EXISTS (SELECT 1 FROM AthleteSportProfiles p
                  WHERE p.AthleteId = z.AthleteId AND p.Sport = z.Sport
                    AND (CASE WHEN z.Metric = 2 THEN p.Lt2 ELSE p.ThresholdValue END) > 0);')");

            migrationBuilder.DropColumn(
                name: "LowerBound",
                table: "AthleteSportZones");

            migrationBuilder.DropColumn(
                name: "UpperBound",
                table: "AthleteSportZones");

            migrationBuilder.AddColumn<decimal>(
                name: "CriticalPower",
                table: "AthleteSportProfiles",
                type: "decimal(7,2)",
                precision: 7,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CriticalPowerSource",
                table: "AthleteSportProfiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CriticalPowerUpdatedOn",
                table: "AthleteSportProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lt2Source",
                table: "AthleteSportProfiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Lt2UpdatedOn",
                table: "AthleteSportProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ThresholdSource",
                table: "AthleteSportProfiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ThresholdUpdatedOn",
                table: "AthleteSportProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UnitSystem",
                table: "Athletes",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LowerPct",
                table: "AthleteSportZones");

            migrationBuilder.DropColumn(
                name: "UpperPct",
                table: "AthleteSportZones");

            migrationBuilder.DropColumn(
                name: "CriticalPower",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "CriticalPowerSource",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "CriticalPowerUpdatedOn",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "Lt2Source",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "Lt2UpdatedOn",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "ThresholdSource",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "ThresholdUpdatedOn",
                table: "AthleteSportProfiles");

            migrationBuilder.DropColumn(
                name: "UnitSystem",
                table: "Athletes");

            migrationBuilder.AddColumn<decimal>(
                name: "LowerBound",
                table: "AthleteSportZones",
                type: "decimal(7,2)",
                precision: 7,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UpperBound",
                table: "AthleteSportZones",
                type: "decimal(7,2)",
                precision: 7,
                scale: 2,
                nullable: true);
        }
    }
}
