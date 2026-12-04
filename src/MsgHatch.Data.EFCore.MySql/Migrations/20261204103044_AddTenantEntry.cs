using System;
using Microsoft.EntityFrameworkCore.Migrations;

using MsgHatch.Data.EFCore.Migrations;

#nullable disable

namespace MsgHatch.Data.EFCore.MySql.Migrations
{
    /// <inheritdoc />
    internal partial class AddTenantEntry : EntityFrameworkStoreMigration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MsgHatchTenantEntry",
                columns: table => new
                {
                    Tenant = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false, collation: TextCollation),
                    DisplayName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true, collation: TextCollation),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true, collation: TextCollation),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    LastModifiedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MsgHatchTenantEntry", x => x.Tenant);
                })
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MsgHatchTenantEntry");
        }
    }
}
