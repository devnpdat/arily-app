using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddDebtBalanceIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_FarmerDebtLedgers_Farmer_Latest",
                table: "AppFarmerDebtLedgers",
                columns: new[] { "TenantId", "FarmerId", "CreationTime", "Id" },
                descending: new[] { false, false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FarmerDebtLedgers_Farmer_Latest",
                table: "AppFarmerDebtLedgers");
        }
    }
}
