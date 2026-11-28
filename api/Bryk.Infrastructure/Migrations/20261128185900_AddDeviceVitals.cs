using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bryk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceVitals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AvgHr",
                table: "DailyWellness",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CaloriesBurned",
                table: "DailyWellness",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SleepScore",
                table: "DailyWellness",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Steps",
                table: "DailyWellness",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AvgHr",
                table: "DailyWellness");

            migrationBuilder.DropColumn(
                name: "CaloriesBurned",
                table: "DailyWellness");

            migrationBuilder.DropColumn(
                name: "SleepScore",
                table: "DailyWellness");

            migrationBuilder.DropColumn(
                name: "Steps",
                table: "DailyWellness");
        }
    }
}
