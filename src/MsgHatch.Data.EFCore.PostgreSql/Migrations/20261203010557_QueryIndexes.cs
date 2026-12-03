using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.PostgreSql.Migrations
{
    /// <inheritdoc />
    internal partial class QueryIndexes : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Pending",
                schema: Schema,
                table: "Outbox",
                columns: new[] { "Status", "Channel", "MessageType", "Flags", "NextTryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Purge",
                schema: Schema,
                table: "Outbox",
                columns: new[] { "Status", "LastTryAtUtc", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_Purge",
                schema: Schema,
                table: "Inbox",
                columns: new[] { "Status", "LastTryAtUtc", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Outbox_Pending",
                schema: Schema,
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Outbox_Purge",
                schema: Schema,
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Inbox_Purge",
                schema: Schema,
                table: "Inbox");
        }
    }
}
