using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddLotLabTests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppLotLabTests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    LotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Analyte = table.Column<int>(type: "integer", nullable: false),
                    LabName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReportNo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SampledDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ResultValue = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    LimitValue = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_AppLotLabTests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LotLabTests_Tenant_Lot",
                table: "AppLotLabTests",
                columns: new[] { "TenantId", "LotId" });

            migrationBuilder.CreateIndex(
                name: "UX_LotLabTests_Tenant_Lot_Analyte_ReportNo",
                table: "AppLotLabTests",
                columns: new[] { "TenantId", "LotId", "Analyte", "ReportNo" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppLotLabTests");
        }
    }
}
