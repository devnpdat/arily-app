using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddQualityDeduction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ImpurityKg",
                table: "AppWeighingTickets",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ImpurityPercent",
                table: "AppWeighingTickets",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MoistureExemptThresholdPercent",
                table: "AppWeighingTickets",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MoistureKg",
                table: "AppWeighingTickets",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MoisturePercent",
                table: "AppWeighingTickets",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PayableWeightKg",
                table: "AppWeighingTickets",
                type: "numeric(18,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "StandardMoisturePercent",
                table: "AppWeighingTickets",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AppProductQualityRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsesQualityDeduction = table.Column<bool>(type: "boolean", nullable: false),
                    MoistureMode = table.Column<int>(type: "integer", nullable: false),
                    StandardMoisturePercent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    MoistureExemptThresholdPercent = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    WarnImpurityPercent = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    WarnMoisturePercent = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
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
                    table.PrimaryKey("PK_AppProductQualityRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_ProductQualityRules_Tenant_Product",
                table: "AppProductQualityRules",
                columns: new[] { "TenantId", "ProductId" },
                unique: true,
                filter: "\"IsDeleted\" = false");

            // Phiếu cũ chưa trừ tạp chất/ẩm: khối lượng tính tiền = khối lượng thực.
            migrationBuilder.Sql("UPDATE \"AppWeighingTickets\" SET \"PayableWeightKg\" = \"NetWeightKg\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppProductQualityRules");

            migrationBuilder.DropColumn(
                name: "ImpurityKg",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "ImpurityPercent",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "MoistureExemptThresholdPercent",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "MoistureKg",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "MoisturePercent",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "PayableWeightKg",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "StandardMoisturePercent",
                table: "AppWeighingTickets");
        }
    }
}
