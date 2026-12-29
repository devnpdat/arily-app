using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddGardenDeforestationDeclaration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeforestationFreeDeclarationSource",
                table: "AppFarmerGardens",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeforestationFreeDeclaredAt",
                table: "AppFarmerGardens",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeforestationFreeEvidenceRef",
                table: "AppFarmerGardens",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeforestationFreeDeclarationSource",
                table: "AppFarmerGardens");

            migrationBuilder.DropColumn(
                name: "DeforestationFreeDeclaredAt",
                table: "AppFarmerGardens");

            migrationBuilder.DropColumn(
                name: "DeforestationFreeEvidenceRef",
                table: "AppFarmerGardens");
        }
    }
}
