using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderService.Migrations
{
    /// <inheritdoc />
    public partial class ConsolidateCartIntoOrdersAndRemoveRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO Orders (DoctorID, OrderDate, TotalAmount, OrderStatus, PaymentStatus, StockRestored)
                SELECT c.DoctorId, c.UpdatedAt, ISNULL(SUM(ci.Quantity * ci.UnitPrice), 0), 'Cart', 'Pending', 0
                FROM Carts c
                LEFT JOIN CartItems ci ON ci.CartId = c.CartId
                WHERE NOT EXISTS (
                    SELECT 1 FROM Orders o WHERE o.DoctorID = c.DoctorId AND o.OrderStatus = 'Cart'
                )
                GROUP BY c.CartId, c.DoctorId, c.UpdatedAt;

                INSERT INTO OrderItems (OrderId, DrugId, DrugName, Quantity, UnitPrice, UnitCost)
                SELECT o.OrderId, ci.DrugId, ci.DrugName, ci.Quantity, ci.UnitPrice, ci.UnitCost
                FROM CartItems ci
                INNER JOIN Carts c ON c.CartId = ci.CartId
                INNER JOIN Orders o ON o.DoctorID = c.DoctorId AND o.OrderStatus = 'Cart'
                WHERE NOT EXISTS (
                    SELECT 1 FROM OrderItems oi WHERE oi.OrderId = o.OrderId AND oi.DrugId = ci.DrugId
                );
                """);

            migrationBuilder.DropTable(
                name: "CartItems");

            migrationBuilder.DropTable(
                name: "Carts");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_OrderId",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Orders");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_DoctorID",
                table: "Orders",
                column: "DoctorID",
                unique: true,
                filter: "[OrderStatus] = 'Cart'");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_OrderId_DrugId",
                table: "OrderItems",
                columns: new[] { "OrderId", "DrugId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_DoctorID",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_OrderId_DrugId",
                table: "OrderItems");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Orders",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Carts",
                columns: table => new
                {
                    CartId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Carts", x => x.CartId);
                });

            migrationBuilder.CreateTable(
                name: "CartItems",
                columns: table => new
                {
                    CartItemId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CartId = table.Column<int>(type: "int", nullable: false),
                    DrugId = table.Column<int>(type: "int", nullable: false),
                    DrugName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CartItems", x => x.CartItemId);
                    table.ForeignKey(
                        name: "FK_CartItems_Carts_CartId",
                        column: x => x.CartId,
                        principalTable: "Carts",
                        principalColumn: "CartId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_OrderId",
                table: "OrderItems",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CartItems_CartId_DrugId",
                table: "CartItems",
                columns: new[] { "CartId", "DrugId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Carts_DoctorId",
                table: "Carts",
                column: "DoctorId",
                unique: true);
        }
    }
}
