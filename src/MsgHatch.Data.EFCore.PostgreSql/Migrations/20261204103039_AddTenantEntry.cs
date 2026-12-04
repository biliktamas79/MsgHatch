using System;
using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.PostgreSql.Migrations
{
    /// <inheritdoc />
    internal partial class AddTenantEntry : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantEntry",
                schema: Schema,
                columns: table => new
                {
                    Tenant = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, collation: TextCollation),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: TextCollation),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true, collation: TextCollation),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    LastModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantEntry", x => x.Tenant);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantEntry",
                schema: Schema);
        }
    }
}
