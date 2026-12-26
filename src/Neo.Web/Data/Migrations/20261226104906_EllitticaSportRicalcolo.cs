using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Neo.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class EllitticaSportRicalcolo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LastRecalcJson",
                table: "Settings",
                type: "nvarchar(max)",
                maxLength: 8000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastRecalcUtc",
                table: "Settings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tag",
                table: "PlanItems",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastRecalcJson",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "LastRecalcUtc",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "Tag",
                table: "PlanItems");
        }
    }
}
