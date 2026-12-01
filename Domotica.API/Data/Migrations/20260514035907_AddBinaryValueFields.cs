using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBinaryValueFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HomeElements_Room_RoomId",
                table: "HomeElements");

            migrationBuilder.DropTable(
                name: "AlarmStates");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Room_TempId1",
                table: "Room");

            migrationBuilder.RenameTable(
                name: "Room",
                newName: "Rooms");

            migrationBuilder.RenameColumn(
                name: "TempId1",
                table: "Rooms",
                newName: "Name");

            migrationBuilder.AddColumn<string>(
                name: "ValueOff",
                table: "DeviceProperties",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValueOn",
                table: "DeviceProperties",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValueToggle",
                table: "DeviceProperties",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Id",
                table: "Rooms",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "Icon",
                table: "Rooms",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "MapId",
                table: "Rooms",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_Rooms",
                table: "Rooms",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "AlertaStates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Armed = table.Column<bool>(type: "INTEGER", nullable: false),
                    Triggered = table.Column<bool>(type: "INTEGER", nullable: false),
                    TriggerReason = table.Column<string>(type: "TEXT", nullable: true),
                    TriggeredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastUpdateUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertaStates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Alerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Message = table.Column<string>(type: "TEXT", nullable: false),
                    Severity = table.Column<int>(type: "INTEGER", nullable: false),
                    RuleName = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Dismissed = table.Column<bool>(type: "INTEGER", nullable: false),
                    DismissedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alerts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Scenes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Scenes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_MapId",
                table: "Rooms",
                column: "MapId");

            migrationBuilder.AddForeignKey(
                name: "FK_HomeElements_Rooms_RoomId",
                table: "HomeElements",
                column: "RoomId",
                principalTable: "Rooms",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Rooms_Maps_MapId",
                table: "Rooms",
                column: "MapId",
                principalTable: "Maps",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HomeElements_Rooms_RoomId",
                table: "HomeElements");

            migrationBuilder.DropForeignKey(
                name: "FK_Rooms_Maps_MapId",
                table: "Rooms");

            migrationBuilder.DropTable(
                name: "AlertaStates");

            migrationBuilder.DropTable(
                name: "Alerts");

            migrationBuilder.DropTable(
                name: "Scenes");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Rooms",
                table: "Rooms");

            migrationBuilder.DropIndex(
                name: "IX_Rooms_MapId",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "ValueOff",
                table: "DeviceProperties");

            migrationBuilder.DropColumn(
                name: "ValueOn",
                table: "DeviceProperties");

            migrationBuilder.DropColumn(
                name: "ValueToggle",
                table: "DeviceProperties");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "Icon",
                table: "Rooms");

            migrationBuilder.DropColumn(
                name: "MapId",
                table: "Rooms");

            migrationBuilder.RenameTable(
                name: "Rooms",
                newName: "Room");

            migrationBuilder.RenameColumn(
                name: "Name",
                table: "Room",
                newName: "TempId1");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Room_TempId1",
                table: "Room",
                column: "TempId1");

            migrationBuilder.CreateTable(
                name: "AlarmStates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Armed = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastUpdateUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TriggerReason = table.Column<string>(type: "TEXT", nullable: true),
                    Triggered = table.Column<bool>(type: "INTEGER", nullable: false),
                    TriggeredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlarmStates", x => x.Id);
                });

            migrationBuilder.AddForeignKey(
                name: "FK_HomeElements_Room_RoomId",
                table: "HomeElements",
                column: "RoomId",
                principalTable: "Room",
                principalColumn: "TempId1",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
