using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddFarmerPaymentAndPaymentMethodEnum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // string -> int: không dùng AlterColumn (Postgres không ép kiểu tự động, dữ liệu cũ có thể hỏng).
            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod_New",
                table: "AppPurchaseAdvances",
                type: "integer",
                nullable: false,
                defaultValue: 99);

            migrationBuilder.Sql(@"
UPDATE ""AppPurchaseAdvances"" SET ""PaymentMethod_New"" = CASE
    WHEN lower(btrim(""PaymentMethod"")) IN ('cash', 'tiền mặt') THEN 1
    WHEN lower(btrim(""PaymentMethod"")) IN ('bank', 'banktransfer', 'chuyển khoản') THEN 2
    ELSE 99
END;");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "AppPurchaseAdvances");

            migrationBuilder.RenameColumn(
                name: "PaymentMethod_New",
                table: "AppPurchaseAdvances",
                newName: "PaymentMethod");

            migrationBuilder.Sql(@"ALTER TABLE ""AppPurchaseAdvances"" ALTER COLUMN ""PaymentMethod"" DROP DEFAULT;");

            migrationBuilder.CreateTable(
                name: "AppFarmerPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    FarmerId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentMethod = table.Column<int>(type: "integer", nullable: false),
                    PaidAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    BankReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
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
                    table.PrimaryKey("PK_AppFarmerPayments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppFarmerPayments_TenantId_FarmerId",
                table: "AppFarmerPayments",
                columns: new[] { "TenantId", "FarmerId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppFarmerPayments");

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod_Old",
                table: "AppPurchaseAdvances",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.Sql(@"
UPDATE ""AppPurchaseAdvances"" SET ""PaymentMethod_Old"" = CASE ""PaymentMethod""
    WHEN 1 THEN 'Cash'
    WHEN 2 THEN 'BankTransfer'
    WHEN 3 THEN 'VietQr'
    WHEN 4 THEN 'EWallet'
    ELSE 'Other'
END;");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "AppPurchaseAdvances");

            migrationBuilder.RenameColumn(
                name: "PaymentMethod_Old",
                table: "AppPurchaseAdvances",
                newName: "PaymentMethod");

            migrationBuilder.Sql(@"ALTER TABLE ""AppPurchaseAdvances"" ALTER COLUMN ""PaymentMethod"" DROP DEFAULT;");
        }
    }
}
