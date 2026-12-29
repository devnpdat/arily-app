using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceAlertSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PriceAlertEnabled",
                table: "AppTenantNotificationSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ZnsTemplateIdPriceAlert",
                table: "AppTenantNotificationSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceAlertEnabled",
                table: "AppTenantNotificationSettings");

            migrationBuilder.DropColumn(
                name: "ZnsTemplateIdPriceAlert",
                table: "AppTenantNotificationSettings");
        }
    }
}
