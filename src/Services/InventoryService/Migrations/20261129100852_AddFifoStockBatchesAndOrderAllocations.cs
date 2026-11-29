using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InventoryService.Migrations
{
    /// <inheritdoc />
    public partial class AddFifoStockBatchesAndOrderAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StockBatches",
                columns: table => new
                {
                    StockBatchId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DrugId = table.Column<int>(type: "int", nullable: false),
                    InventoryId = table.Column<int>(type: "int", nullable: true),
                    PurchasePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    InitialQuantity = table.Column<int>(type: "int", nullable: false),
                    RemainingQuantity = table.Column<int>(type: "int", nullable: false),
                    SupplyDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsOpeningStock = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockBatches", x => x.StockBatchId);
                    table.ForeignKey(
                        name: "FK_StockBatches_Drugs_DrugId",
                        column: x => x.DrugId,
                        principalTable: "Drugs",
                        principalColumn: "DrugId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockBatches_Inventories_InventoryId",
                        column: x => x.InventoryId,
                        principalTable: "Inventories",
                        principalColumn: "InventoryId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderBatchAllocations",
                columns: table => new
                {
                    OrderBatchAllocationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    DrugId = table.Column<int>(type: "int", nullable: false),
                    StockBatchId = table.Column<int>(type: "int", nullable: false),
                    InventoryId = table.Column<int>(type: "int", nullable: true),
                    AllocatedQuantity = table.Column<int>(type: "int", nullable: false),
                    PurchasePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    IsRestored = table.Column<bool>(type: "bit", nullable: false),
                    CreatedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RestoredDate = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderBatchAllocations", x => x.OrderBatchAllocationId);
                    table.ForeignKey(
                        name: "FK_OrderBatchAllocations_StockBatches_StockBatchId",
                        column: x => x.StockBatchId,
                        principalTable: "StockBatches",
                        principalColumn: "StockBatchId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderBatchAllocations_OrderId",
                table: "OrderBatchAllocations",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderBatchAllocations_OrderId_DrugId_StockBatchId",
                table: "OrderBatchAllocations",
                columns: new[] { "OrderId", "DrugId", "StockBatchId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderBatchAllocations_StockBatchId",
                table: "OrderBatchAllocations",
                column: "StockBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_DrugId_SupplyDate_StockBatchId",
                table: "StockBatches",
                columns: new[] { "DrugId", "SupplyDate", "StockBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_InventoryId",
                table: "StockBatches",
                column: "InventoryId");

            // Reconcile existing stock explicitly as opening stock with unknown purchase cost
            migrationBuilder.Sql(
                """
                INSERT INTO StockBatches (DrugId, InventoryId, PurchasePrice, InitialQuantity, RemainingQuantity, SupplyDate, IsOpeningStock)
                SELECT d.DrugId, NULL, NULL, d.Quantity, d.Quantity, d.CreatedDate, CAST(1 AS bit)
                FROM Drugs d
                WHERE d.Quantity > 0
                  AND NOT EXISTS (SELECT 1 FROM StockBatches sb WHERE sb.DrugId = d.DrugId);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderBatchAllocations");

            migrationBuilder.DropTable(
                name: "StockBatches");
        }
    }
}
