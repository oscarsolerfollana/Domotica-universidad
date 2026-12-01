using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Migrations
{
    /// <inheritdoc />
    public partial class AddStateColumnsToHomeElementBinding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HomeElementMacros",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    HomeElementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DevicePhysicalId = table.Column<string>(type: "TEXT", nullable: false),
                    PropertyName = table.Column<string>(type: "TEXT", nullable: false),
                    Value = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeElementMacros", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HomeElementMacros_HomeElements_HomeElementId",
                        column: x => x.HomeElementId,
                        principalTable: "HomeElements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeElementMacros_HomeElementId",
                table: "HomeElementMacros",
                column: "HomeElementId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HomeElementMacros");
        }
    }
}
