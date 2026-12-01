using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Migrations
{
    /// <inheritdoc />
    public partial class AddCameraIdToHomeElement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CameraId",
                table: "HomeElements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_HomeElements_CameraId",
                table: "HomeElements",
                column: "CameraId");

            migrationBuilder.AddForeignKey(
                name: "FK_HomeElements_Cameras_CameraId",
                table: "HomeElements",
                column: "CameraId",
                principalTable: "Cameras",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HomeElements_Cameras_CameraId",
                table: "HomeElements");

            migrationBuilder.DropIndex(
                name: "IX_HomeElements_CameraId",
                table: "HomeElements");

            migrationBuilder.DropColumn(
                name: "CameraId",
                table: "HomeElements");
        }
    }
}
