using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddLedgerSourceWeighingTicket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceWeighingTicketId",
                table: "AppFarmerDebtLedgers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FarmerDebtLedgers_SourceWeighingTicketId",
                table: "AppFarmerDebtLedgers",
                columns: new[] { "TenantId", "SourceWeighingTicketId" });

            // Backfill dữ liệu cũ theo quy ước ReferenceNo: Purchase = "WT-{ticketId:N}", Reversal = "REV-WT-{ticketId:N}".
            migrationBuilder.Sql(@"
UPDATE ""AppFarmerDebtLedgers""
SET ""SourceWeighingTicketId"" = CAST(substring(""ReferenceNo"" from 4) AS uuid)
WHERE ""SourceWeighingTicketId"" IS NULL AND ""LedgerType"" = 1
  AND ""ReferenceNo"" ~ '^WT-[0-9a-f]{32}$';
UPDATE ""AppFarmerDebtLedgers""
SET ""SourceWeighingTicketId"" = CAST(substring(""ReferenceNo"" from 8) AS uuid)
WHERE ""SourceWeighingTicketId"" IS NULL AND ""LedgerType"" = 6
  AND ""ReferenceNo"" ~ '^REV-WT-[0-9a-f]{32}$';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FarmerDebtLedgers_SourceWeighingTicketId",
                table: "AppFarmerDebtLedgers");

            migrationBuilder.DropColumn(
                name: "SourceWeighingTicketId",
                table: "AppFarmerDebtLedgers");
        }
    }
}
