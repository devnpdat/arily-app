using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddScales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ScaleCode",
                table: "AppWeighingTickets",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ScaleId",
                table: "AppWeighingTickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ScaleVerificationExpiresAt",
                table: "AppWeighingTickets",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AppScales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    MaxCapacityKg = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    DivisionKg = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    VerificationCertificateNo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    VerifiedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    VerificationExpiresAt = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_AppScales", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_Scales_Tenant_Code",
                table: "AppScales",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppScales");

            migrationBuilder.DropColumn(
                name: "ScaleCode",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "ScaleId",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "ScaleVerificationExpiresAt",
                table: "AppWeighingTickets");
        }
    }
}
