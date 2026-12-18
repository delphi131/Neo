using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Neo.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Notifiche : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "NotifyLeadMin",
                table: "Settings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "VapidPrivateKey",
                table: "Settings",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VapidPublicKey",
                table: "Settings",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NotifiedAtUtc",
                table: "PlanItems",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PushDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Endpoint = table.Column<string>(type: "nvarchar(800)", maxLength: 800, nullable: false),
                    P256dh = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Auth = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Origin = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    UserAgent = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSentUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushDevices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlanItems_NotifiedAtUtc",
                table: "PlanItems",
                column: "NotifiedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PushDevices_Endpoint",
                table: "PushDevices",
                column: "Endpoint",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PushDevices");

            migrationBuilder.DropIndex(
                name: "IX_PlanItems_NotifiedAtUtc",
                table: "PlanItems");

            migrationBuilder.DropColumn(
                name: "NotifyLeadMin",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "VapidPrivateKey",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "VapidPublicKey",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "NotifiedAtUtc",
                table: "PlanItems");
        }
    }
}
