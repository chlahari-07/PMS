export interface DrugDto {
  drugId: number;
  drugName: string;
  description?: string | null;
  price: number;
  latestPurchasePrice?: number | null;
  manufacturingDate: string;
  expiryDate: string;
  quantity: number;
  minimumStockQuantity: number;
  isAvailable: boolean;
  isLowStock: boolean;
  isExpired: boolean;
}

export interface CreateDrugDto {
  drugName: string;
  description?: string;
  price: number;
  manufacturingDate: string;
  expiryDate: string;
  quantity: number;
  minimumStockQuantity: number;
  isAvailable: boolean;
}

export type UpdateDrugDto = CreateDrugDto;

export interface SupplierDto {
  supplierId: number;
  supplierName: string;
  email: string;
  phoneNumber: string;
  address: string;
}

export interface CreateSupplierDto {
  supplierName: string;
  email: string;
  phoneNumber: string;
  address: string;
}

export type UpdateSupplierDto = CreateSupplierDto;

export interface InventoryDto {
  inventoryId: number;
  supplierId: number;
  supplierName: string;
  drugId: number;
  drugName: string;
  purchasePrice: number;
  quantitySupplied: number;
  supplyDate: string;
}

export interface CreateInventoryStockDto {
  supplierId: number;
  drugId: number;
  purchasePrice: number;
  quantitySupplied: number;
  supplyDate?: string;
}
