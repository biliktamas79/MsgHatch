using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Subscriptions.Data.EFCore.MySql.Migrations
{
    /// <inheritdoc />
    internal partial class QueryIndexes : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscription_Type",
                table: "MsgHatchSubscription");

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Company",
                table: "MsgHatchSubscription",
                columns: new[] { "TenantId", "MessageType", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Type",
                table: "MsgHatchSubscription",
                columns: new[] { "TenantId", "MessageType", "Level" });

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_User",
                table: "MsgHatchSubscription",
                columns: new[] { "TenantId", "MessageType", "UserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscription_Company",
                table: "MsgHatchSubscription");

            migrationBuilder.DropIndex(
                name: "IX_Subscription_Type",
                table: "MsgHatchSubscription");

            migrationBuilder.DropIndex(
                name: "IX_Subscription_User",
                table: "MsgHatchSubscription");

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Type",
                table: "MsgHatchSubscription",
                columns: new[] { "TenantId", "MessageType" });
        }
    }
}
