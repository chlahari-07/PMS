using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InventoryService.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCategoryAndAddManufacturingDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "Drugs");

            migrationBuilder.AddColumn<DateTime>(
                name: "ManufacturingDate",
                table: "Drugs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE Drugs
                SET ManufacturingDate = CASE
                    WHEN DATEADD(YEAR, -1, ExpiryDate) <= GETUTCDATE() THEN DATEADD(YEAR, -1, ExpiryDate)
                    ELSE DATEADD(MONTH, -6, GETUTCDATE())
                END
                WHERE ManufacturingDate IS NULL;
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "ManufacturingDate",
                table: "Drugs",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManufacturingDate",
                table: "Drugs");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Drugs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }
    }
}
