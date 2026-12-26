using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nameless.InfoPhoenix.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261226133244_StoreDocumentFiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "FilePathKey",
            table: "Documents",
            newName: "FileNameKey");

        migrationBuilder.RenameColumn(
            name: "FilePath",
            table: "Documents",
            newName: "FileName");

        migrationBuilder.RenameIndex(
            name: "IX_Documents_CollectionId_FilePathKey",
            table: "Documents",
            newName: "IX_Documents_CollectionId_FileNameKey");

        // Keeps what comes after the last backslash: rtrim removes from the end every character that is not a backslash.
        migrationBuilder.Sql("""
            UPDATE "Documents" SET
                "FileName" = substr("FileName", length(rtrim("FileName", replace("FileName", '\', ''))) + 1),
                "FileNameKey" = substr("FileNameKey", length(rtrim("FileNameKey", replace("FileNameKey", '\', ''))) + 1);
            """);

        migrationBuilder.CreateTable(
            name: "RawDocuments",
            columns: table => new
            {
                DocumentId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                Content = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RawDocuments", x => x.DocumentId);
                table.ForeignKey(
                    name: "FK_RawDocuments_Documents_DocumentId",
                    column: x => x.DocumentId,
                    principalTable: "Documents",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RawDocuments");

        migrationBuilder.RenameColumn(
            name: "FileNameKey",
            table: "Documents",
            newName: "FilePathKey");

        migrationBuilder.RenameColumn(
            name: "FileName",
            table: "Documents",
            newName: "FilePath");

        migrationBuilder.RenameIndex(
            name: "IX_Documents_CollectionId_FileNameKey",
            table: "Documents",
            newName: "IX_Documents_CollectionId_FilePathKey");
    }
}
