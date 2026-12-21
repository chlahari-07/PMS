export interface DrugSalesDetailDto {
  drugId: number;
  drugName: string;
  quantitySold: number;
  sellingPrice: number;
  purchaseCostPerUnit: number;
  totalRevenue: number;
  totalPurchaseCost: number;
  totalProfit: number;
  hasMissingCostData: boolean;
}

export interface SalesReportSummaryDto {
  fromDate?: string | null;
  toDate?: string | null;
  totalOrders: number;
  totalItemsSold: number;
  totalRevenue: number;
  totalPurchaseCost: number;
  totalProfit: number;
  profitMargin: number;
  drugWiseSales: DrugSalesDetailDto[];
  warnings: string[];
}

export interface TopSellingDrugDto {
  rank: number;
  drugId: number;
  drugName: string;
  quantitySold: number;
  totalRevenue: number;
  totalProfit: number;
  hasMissingCostData: boolean;
}
