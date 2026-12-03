using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.SqlServer.Migrations
{
    /// <inheritdoc />
    internal partial class FlagsAsNumber : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Outbox_Flags",
                schema: Schema,
                table: "Outbox");

            migrationBuilder.DropIndex(
                name: "IX_Inbox_Flags",
                schema: Schema,
                table: "Inbox");

            migrationBuilder.Sql($"UPDATE [{Schema}].[Outbox] SET [Flags] = CASE WHEN [Flags] = 'Test' THEN '1' ELSE '0' END;");
            migrationBuilder.Sql($"UPDATE [{Schema}].[Inbox] SET [Flags] = CASE WHEN [Flags] = 'Test' THEN '1' ELSE '0' END;");

            migrationBuilder.AlterColumn<long>(
                name: "Flags",
                schema: Schema,
                table: "Outbox",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(32)",
                oldUnicode: false,
                oldMaxLength: 32,
                oldCollation: TextCollation);

            migrationBuilder.AlterColumn<long>(
                name: "Flags",
                schema: Schema,
                table: "Inbox",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(32)",
                oldUnicode: false,
                oldMaxLength: 32,
                oldCollation: TextCollation);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Flags",
                schema: Schema,
                table: "Outbox",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                collation: TextCollation,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AlterColumn<string>(
                name: "Flags",
                schema: Schema,
                table: "Inbox",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                collation: TextCollation,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.Sql($"UPDATE [{Schema}].[Outbox] SET [Flags] = CASE WHEN [Flags] = '1' THEN 'Test' ELSE 'None' END;");
            migrationBuilder.Sql($"UPDATE [{Schema}].[Inbox] SET [Flags] = CASE WHEN [Flags] = '1' THEN 'Test' ELSE 'None' END;");

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Flags",
                schema: Schema,
                table: "Outbox",
                column: "Flags");

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_Flags",
                schema: Schema,
                table: "Inbox",
                column: "Flags");
        }
    }
}
