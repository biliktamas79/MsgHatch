using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Migrations
{
    /// <inheritdoc />
    internal partial class QueryIndexes : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscription_Type",
                schema: Schema,
                table: "Subscription");

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Company",
                schema: Schema,
                table: "Subscription",
                columns: new[] { "TenantId", "MessageType", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Type",
                schema: Schema,
                table: "Subscription",
                columns: new[] { "TenantId", "MessageType", "Level" });

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_User",
                schema: Schema,
                table: "Subscription",
                columns: new[] { "TenantId", "MessageType", "UserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscription_Company",
                schema: Schema,
                table: "Subscription");

            migrationBuilder.DropIndex(
                name: "IX_Subscription_Type",
                schema: Schema,
                table: "Subscription");

            migrationBuilder.DropIndex(
                name: "IX_Subscription_User",
                schema: Schema,
                table: "Subscription");

            migrationBuilder.CreateIndex(
                name: "IX_Subscription_Type",
                schema: Schema,
                table: "Subscription",
                columns: new[] { "TenantId", "MessageType" });
        }
    }
}
