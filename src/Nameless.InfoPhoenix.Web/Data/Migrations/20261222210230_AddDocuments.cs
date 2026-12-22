using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nameless.InfoPhoenix.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261222210230_AddDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Documents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                FilePath = table.Column<string>(type: "TEXT", nullable: false),
                FilePathKey = table.Column<string>(type: "TEXT", nullable: false),
                FileModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                LastIndexedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Documents", x => x.Id);
                table.ForeignKey(
                    name: "FK_Documents_Collections_CollectionId",
                    column: x => x.CollectionId,
                    principalTable: "Collections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Documents_CollectionId_FilePathKey",
            table: "Documents",
            columns: new[] { "CollectionId", "FilePathKey" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Documents");
    }
}
