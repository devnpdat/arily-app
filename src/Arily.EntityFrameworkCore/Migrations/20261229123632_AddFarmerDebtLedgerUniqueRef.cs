using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddFarmerDebtLedgerUniqueRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_FarmerDebtLedgers_Ref",
                table: "AppFarmerDebtLedgers",
                columns: new[] { "TenantId", "FarmerId", "LedgerType", "ReferenceNo" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_FarmerDebtLedgers_Ref",
                table: "AppFarmerDebtLedgers");
        }
    }
}
