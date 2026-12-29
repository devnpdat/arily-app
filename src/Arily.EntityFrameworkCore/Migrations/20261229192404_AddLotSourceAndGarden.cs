using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddLotSourceAndGarden : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GardenId",
                table: "AppLots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourcePurchaseOrderId",
                table: "AppLots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppLots_TenantId_GardenId",
                table: "AppLots",
                columns: new[] { "TenantId", "GardenId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppLots_TenantId_SourcePurchaseOrderId",
                table: "AppLots",
                columns: new[] { "TenantId", "SourcePurchaseOrderId" },
                unique: true,
                filter: "\"SourcePurchaseOrderId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AppLots_TenantId_GardenId",
                table: "AppLots");

            migrationBuilder.DropIndex(
                name: "IX_AppLots_TenantId_SourcePurchaseOrderId",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "GardenId",
                table: "AppLots");

            migrationBuilder.DropColumn(
                name: "SourcePurchaseOrderId",
                table: "AppLots");
        }
    }
}
