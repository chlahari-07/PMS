using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InventoryService.Migrations
{
    /// <inheritdoc />
    public partial class RemoveStockBatchesAndOrderBatchAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderBatchAllocations");

            migrationBuilder.DropTable(
                name: "StockBatches");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StockBatches",
                columns: table => new
                {
                    StockBatchId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DrugId = table.Column<int>(type: "int", nullable: false),
                    InventoryId = table.Column<int>(type: "int", nullable: true),
                    InitialQuantity = table.Column<int>(type: "int", nullable: false),
                    IsOpeningStock = table.Column<bool>(type: "bit", nullable: false),
                    PurchasePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    RemainingQuantity = table.Column<int>(type: "int", nullable: false),
                    SupplyDate = table.Column<DateTime>(type: "datetime2", nullable: false)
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
                    StockBatchId = table.Column<int>(type: "int", nullable: false),
                    AllocatedQuantity = table.Column<int>(type: "int", nullable: false),
                    CreatedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DrugId = table.Column<int>(type: "int", nullable: false),
                    InventoryId = table.Column<int>(type: "int", nullable: true),
                    IsRestored = table.Column<bool>(type: "bit", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    PurchasePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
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
        }
    }
}
