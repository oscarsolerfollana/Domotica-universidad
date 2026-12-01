using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Migrations
{
    /// <inheritdoc />
    public partial class RemoveKindFromZigbeePhysicalDevice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MapDevices_Maps_MapId",
                table: "MapDevices");

            migrationBuilder.DropPrimaryKey(
                name: "PK_MapDevices",
                table: "MapDevices");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ZigbeeDevices");

            migrationBuilder.DropColumn(
                name: "GroupName",
                table: "DevicePropertySettings");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "MapDevices");

            migrationBuilder.RenameTable(
                name: "MapDevices",
                newName: "MapDevice");

            migrationBuilder.RenameColumn(
                name: "DisplayOrder",
                table: "DevicePropertySettings",
                newName: "IsVisible");

            migrationBuilder.RenameIndex(
                name: "IX_MapDevices_MapId",
                table: "MapDevice",
                newName: "IX_MapDevice_MapId");

            migrationBuilder.AddColumn<bool>(
                name: "IsPrincipal",
                table: "DevicePropertySettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddPrimaryKey(
                name: "PK_MapDevice",
                table: "MapDevice",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "HomeElements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    ElementType = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeElements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HomeElementBindings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    HomeElementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DevicePhysicalId = table.Column<string>(type: "TEXT", nullable: false),
                    PropertyName = table.Column<string>(type: "TEXT", nullable: false),
                    Label = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeElementBindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HomeElementBindings_HomeElements_HomeElementId",
                        column: x => x.HomeElementId,
                        principalTable: "HomeElements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MapElements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MapId = table.Column<Guid>(type: "TEXT", nullable: false),
                    HomeElementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    X = table.Column<float>(type: "REAL", nullable: false),
                    Y = table.Column<float>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapElements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MapElements_HomeElements_HomeElementId",
                        column: x => x.HomeElementId,
                        principalTable: "HomeElements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MapElements_Maps_MapId",
                        column: x => x.MapId,
                        principalTable: "Maps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeElementBindings_HomeElementId",
                table: "HomeElementBindings",
                column: "HomeElementId");

            migrationBuilder.CreateIndex(
                name: "IX_MapElements_HomeElementId",
                table: "MapElements",
                column: "HomeElementId");

            migrationBuilder.CreateIndex(
                name: "IX_MapElements_MapId",
                table: "MapElements",
                column: "MapId");

            migrationBuilder.AddForeignKey(
                name: "FK_MapDevice_Maps_MapId",
                table: "MapDevice",
                column: "MapId",
                principalTable: "Maps",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MapDevice_Maps_MapId",
                table: "MapDevice");

            migrationBuilder.DropTable(
                name: "HomeElementBindings");

            migrationBuilder.DropTable(
                name: "MapElements");

            migrationBuilder.DropTable(
                name: "HomeElements");

            migrationBuilder.DropPrimaryKey(
                name: "PK_MapDevice",
                table: "MapDevice");

            migrationBuilder.DropColumn(
                name: "IsPrincipal",
                table: "DevicePropertySettings");

            migrationBuilder.RenameTable(
                name: "MapDevice",
                newName: "MapDevices");

            migrationBuilder.RenameColumn(
                name: "IsVisible",
                table: "DevicePropertySettings",
                newName: "DisplayOrder");

            migrationBuilder.RenameIndex(
                name: "IX_MapDevice_MapId",
                table: "MapDevices",
                newName: "IX_MapDevices_MapId");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ZigbeeDevices",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "GroupName",
                table: "DevicePropertySettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "MapDevices",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddPrimaryKey(
                name: "PK_MapDevices",
                table: "MapDevices",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_MapDevices_Maps_MapId",
                table: "MapDevices",
                column: "MapId",
                principalTable: "Maps",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
