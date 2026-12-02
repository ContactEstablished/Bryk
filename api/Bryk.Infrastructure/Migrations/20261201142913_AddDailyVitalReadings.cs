using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bryk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyVitalReadings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FeelingScore",
                table: "DailyWellness",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SkinTempCelsius",
                table: "DailyWellness",
                type: "decimal(4,2)",
                precision: 4,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeelingScore",
                table: "DailyWellness");

            migrationBuilder.DropColumn(
                name: "SkinTempCelsius",
                table: "DailyWellness");
        }
    }
}
