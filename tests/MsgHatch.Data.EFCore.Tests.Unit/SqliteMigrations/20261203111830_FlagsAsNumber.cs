using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.Tests.Unit.SqliteMigrations
{
    /// <inheritdoc />
    public partial class FlagsAsNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Outbox_Flags",
                schema: "msghatch",
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Inbox_Flags",
                schema: "msghatch",
                table: "Inbox");

            migrationBuilder.AlterColumn<long>(
                name: "Flags",
                schema: "msghatch",
                table: "Outbox",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldUnicode: false,
                oldMaxLength: 32);

            migrationBuilder.AlterColumn<long>(
                name: "Flags",
                schema: "msghatch",
                table: "Inbox",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldUnicode: false,
                oldMaxLength: 32);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Flags",
                schema: "msghatch",
                table: "Outbox",
                type: "TEXT",
                unicode: false,
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER");

            migrationBuilder.AlterColumn<string>(
                name: "Flags",
                schema: "msghatch",
                table: "Inbox",
                type: "TEXT",
                unicode: false,
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(long),
                oldType: "INTEGER");

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Flags",
                schema: "msghatch",
                table: "Outbox",
                column: "Flags");

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_Flags",
                schema: "msghatch",
                table: "Inbox",
                column: "Flags");
        }
    }
}
