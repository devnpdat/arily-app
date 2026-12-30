using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class EncryptFarmerLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Longitude",
                table: "AppFarmers",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(double),
                oldType: "double precision",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Latitude",
                table: "AppFarmers",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(double),
                oldType: "double precision",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Longitude",
                table: "AppFarmerGardens",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(double),
                oldType: "double precision",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Latitude",
                table: "AppFarmerGardens",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(double),
                oldType: "double precision",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rollback only works on plaintext rows: decrypt (or null out) encrypted
            // coordinates first, otherwise the cast fails and the migration aborts.
            foreach (var table in new[] { "AppFarmers", "AppFarmerGardens" })
            {
                foreach (var column in new[] { "Latitude", "Longitude" })
                {
                    migrationBuilder.Sql(
                        $"ALTER TABLE \"{table}\" ALTER COLUMN \"{column}\" TYPE double precision USING NULLIF(\"{column}\", '')::double precision;");
                }
            }
        }
    }
}
