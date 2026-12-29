using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesOrderDetailsAndCustomerTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod",
                table: "AppSalesOrders",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "VatAmount",
                table: "AppSalesOrders",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "AppCustomers",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxCode",
                table: "AppCustomers",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AppSalesOrderDetails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    SalesOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    LotId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuantityKg = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    VatRate = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    LineAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DiscountAllocated = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    VatAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppSalesOrderDetails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppSalesOrderDetails_AppSalesOrders_SalesOrderId",
                        column: x => x.SalesOrderId,
                        principalTable: "AppSalesOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppCustomers_TenantId_TaxCode",
                table: "AppCustomers",
                columns: new[] { "TenantId", "TaxCode" });

            migrationBuilder.CreateIndex(
                name: "IX_AppSalesOrderDetails_SalesOrderId",
                table: "AppSalesOrderDetails",
                column: "SalesOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_AppSalesOrderDetails_TenantId_SalesOrderId",
                table: "AppSalesOrderDetails",
                columns: new[] { "TenantId", "SalesOrderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppSalesOrderDetails");

            migrationBuilder.DropIndex(
                name: "IX_AppCustomers_TenantId_TaxCode",
                table: "AppCustomers");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "AppSalesOrders");

            migrationBuilder.DropColumn(
                name: "VatAmount",
                table: "AppSalesOrders");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "AppCustomers");

            migrationBuilder.DropColumn(
                name: "TaxCode",
                table: "AppCustomers");
        }
    }
}
