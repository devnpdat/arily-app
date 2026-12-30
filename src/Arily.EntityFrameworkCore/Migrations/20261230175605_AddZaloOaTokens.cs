using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Arily.Migrations
{
    /// <inheritdoc />
    public partial class AddZaloOaTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ZnsAccessTokenExpiresAt",
                table: "AppTenantNotificationSettings",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ZnsRefreshTokenEncrypted",
                table: "AppTenantNotificationSettings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ZnsRefreshTokenExpiresAt",
                table: "AppTenantNotificationSettings",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ZnsTokenStatus",
                table: "AppTenantNotificationSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ZnsAccessTokenExpiresAt",
                table: "AppTenantNotificationSettings");

            migrationBuilder.DropColumn(
                name: "ZnsRefreshTokenEncrypted",
                table: "AppTenantNotificationSettings");

            migrationBuilder.DropColumn(
                name: "ZnsRefreshTokenExpiresAt",
                table: "AppTenantNotificationSettings");

            migrationBuilder.DropColumn(
                name: "ZnsTokenStatus",
                table: "AppTenantNotificationSettings");
        }
    }
}
