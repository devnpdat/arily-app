using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddGrowingAreaAndCertifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DestinationMarket",
                table: "AppLots",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GrowingAreaCode",
                table: "AppLots",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "HarvestDate",
                table: "AppLots",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PackingHouseCode",
                table: "AppLots",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GrowingAreaCode",
                table: "AppFarmerGardens",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AppGardenCertifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    FarmerGardenId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    CertificateNo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IssuedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    IssuedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExtraProperties = table.Column<string>(type: "text", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppGardenCertifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FarmerGardens_Tenant_GrowingAreaCode",
                table: "AppFarmerGardens",
                columns: new[] { "TenantId", "GrowingAreaCode" });

            migrationBuilder.CreateIndex(
                name: "IX_GardenCertifications_Tenant_Expiry",
                table: "AppGardenCertifications",
                columns: new[] { "TenantId", "ExpiryDate" });

            migrationBuilder.CreateIndex(
                name: "UX_GardenCertifications_Tenant_Garden_Type_No",
                table: "AppGardenCertifications",
                columns: new[] { "TenantId", "FarmerGardenId", "Type", "CertificateNo" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppGardenCertifications");

            migrationBuilder.DropIndex(
                name: "IX_FarmerGardens_Tenant_GrowingAreaCode",
                table: "AppFarmerGardens");

            migrationBuilder.DropColumn(
                name: "DestinationMarket",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "GrowingAreaCode",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "HarvestDate",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "PackingHouseCode",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "GrowingAreaCode",
                table: "AppFarmerGardens");
        }
    }
}
