using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRoomIdToHomeElement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RoomId",
                table: "HomeElements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_HomeElements_RoomId",
                table: "HomeElements",
                column: "RoomId");

            migrationBuilder.AddForeignKey(
                name: "FK_HomeElements_Rooms_RoomId",
                table: "HomeElements",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HomeElements_Rooms_RoomId",
                table: "HomeElements");

            migrationBuilder.DropIndex(
                name: "IX_HomeElements_RoomId",
                table: "HomeElements");

            migrationBuilder.DropColumn(
                name: "RoomId",
                table: "HomeElements");
        }
    }
}
