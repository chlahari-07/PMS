namespace SaleReportService.DTOs;

public class TopSellingDrugDto
{
    public int Rank { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public int QuantitySold { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalProfit { get; set; }
    public bool HasMissingCostData { get; set; }
}

public class DrugSalesDetailDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public int QuantitySold { get; set; }
    public decimal SellingPrice { get; set; }
    public decimal PurchaseCostPerUnit { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalPurchaseCost { get; set; }
    public decimal TotalProfit { get; set; }
    public bool HasMissingCostData { get; set; }
}

public class SalesReportSummaryDto
{
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int TotalOrders { get; set; }
    public int TotalItemsSold { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalPurchaseCost { get; set; }
    public decimal TotalProfit { get; set; }
    public decimal ProfitMargin { get; set; }
    public List<DrugSalesDetailDto> DrugWiseSales { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public class PendingPaymentItemDto
{
    public int OrderId { get; set; }
    public int DoctorId { get; set; }
    public DateTime OrderDate { get; set; }
    public decimal OrderAmount { get; set; }
    public string PaymentStatus { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
}

public class PendingPaymentsReportDto
{
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int TotalPendingPayments { get; set; }
    public decimal TotalPendingAmount { get; set; }
    public List<PendingPaymentItemDto> PendingPayments { get; set; } = new();
    public int TotalFailedPayments { get; set; }
    public decimal TotalFailedAmount { get; set; }
    public List<PendingPaymentItemDto> FailedPayments { get; set; } = new();
}

public class InterServicePaymentDto
{
    public int PaymentId { get; set; }
    public int OrderId { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
}

public class InterServiceOrderItemDto
{
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? TotalCost { get; set; }
}

public class InterServiceOrderDetailsDto
{
    public int OrderId { get; set; }
    public int DoctorID { get; set; }
    public DateTime OrderDate { get; set; }
    public decimal TotalAmount { get; set; }
    public string OrderStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public List<InterServiceOrderItemDto> OrderItems { get; set; } = new();
}

public class InterServiceInventoryDto
{
    public int InventoryId { get; set; }
    public int DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public decimal PurchasePrice { get; set; }
    public int QuantitySupplied { get; set; }
    public DateTime SupplyDate { get; set; }
}
