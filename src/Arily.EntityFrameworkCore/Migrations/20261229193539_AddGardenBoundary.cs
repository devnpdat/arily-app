using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddGardenBoundary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BoundaryAreaHectare",
                table: "AppFarmerGardens",
                type: "numeric(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BoundaryGeoJson",
                table: "AppFarmerGardens",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BoundaryAreaHectare",
                table: "AppFarmerGardens");

            migrationBuilder.DropColumn(
                name: "BoundaryGeoJson",
                table: "AppFarmerGardens");
        }
    }
}
