using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddEInvoiceNextRetryAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextRetryAt",
                table: "AppEInvoices",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppEInvoices_TenantId_Status_NextRetryAt",
                table: "AppEInvoices",
                columns: new[] { "TenantId", "Status", "NextRetryAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AppEInvoices_TenantId_Status_NextRetryAt",
                table: "AppEInvoices");

            migrationBuilder.DropColumn(
                name: "NextRetryAt",
                table: "AppEInvoices");
        }
    }
}
