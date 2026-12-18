using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Neo.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PastiEAttivitaLibere : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MenuVersion",
                table: "Settings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsExtra",
                table: "PlanItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ActiveKcal",
                table: "ItemReports",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceKm",
                table: "ItemReports",
                type: "decimal(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalFood",
                table: "FoodPortions",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OriginalGrams",
                table: "FoodPortions",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MenuVersion",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "IsExtra",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "ActiveKcal",
                table: "ItemReports");

            migrationBuilder.DropColumn(
                name: "DistanceKm",
                table: "ItemReports");

            migrationBuilder.DropColumn(
                name: "OriginalFood",
                table: "FoodPortions");

            migrationBuilder.DropColumn(
                name: "OriginalGrams",
                table: "FoodPortions");
        }
    }
}
