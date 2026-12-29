using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddClientRequestIdAndLedgerLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClientRequestId",
                table: "AppWeighingTickets",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientRequestId",
                table: "AppPurchaseAdvances",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientRequestId",
                table: "AppFarmerPayments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_WeighingTickets_ClientRequestId",
                table: "AppWeighingTickets",
                columns: new[] { "TenantId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_PurchaseAdvances_ClientRequestId",
                table: "AppPurchaseAdvances",
                columns: new[] { "TenantId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_FarmerPayments_ClientRequestId",
                table: "AppFarmerPayments",
                columns: new[] { "TenantId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL AND \"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_WeighingTickets_ClientRequestId",
                table: "AppWeighingTickets");

            migrationBuilder.DropIndex(
                name: "UX_PurchaseAdvances_ClientRequestId",
                table: "AppPurchaseAdvances");

            migrationBuilder.DropIndex(
                name: "UX_FarmerPayments_ClientRequestId",
                table: "AppFarmerPayments");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "AppWeighingTickets");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "AppPurchaseAdvances");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "AppFarmerPayments");
        }
    }
}
