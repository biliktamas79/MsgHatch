using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.Tests.Unit.SqliteMigrations
{
    /// <inheritdoc />
    public partial class QueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Pending",
                schema: "msghatch",
                table: "Outbox",
                columns: new[] { "Status", "Channel", "MessageType", "Flags", "NextTryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Purge",
                schema: "msghatch",
                table: "Outbox",
                columns: new[] { "Status", "LastTryAtUtc", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_Purge",
                schema: "msghatch",
                table: "Inbox",
                columns: new[] { "Status", "LastTryAtUtc", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Outbox_Pending",
                schema: "msghatch",
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Outbox_Purge",
                schema: "msghatch",
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Inbox_Purge",
                schema: "msghatch",
                table: "Inbox");
        }
    }
}
