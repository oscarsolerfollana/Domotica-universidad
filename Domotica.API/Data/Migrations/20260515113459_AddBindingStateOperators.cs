using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Domotica.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBindingStateOperators : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StateOperatorOff",
                table: "HomeElementBindings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "StateOperatorOn",
                table: "HomeElementBindings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StateOperatorOff",
                table: "HomeElementBindings");

            migrationBuilder.DropColumn(
                name: "StateOperatorOn",
                table: "HomeElementBindings");
        }
    }
}
