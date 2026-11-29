using AuthService.DTOs;
 
namespace AuthService.DTOs;
 
public class DoctorProfileDto
{
    public UserDto User { get; set; } = new();
 
    public List<DoctorOrderDto> Orders { get; set; } = new();
}
 
public class DoctorOrderDto
{
    public int OrderId { get; set; }
 
    public int DoctorID { get; set; }
 
    public DateTime OrderDate { get; set; }
 
    public decimal TotalAmount { get; set; }
 
    public string OrderStatus { get; set; } = string.Empty;

    public string PaymentStatus { get; set; } = string.Empty;
 
    public List<DoctorOrderItemDto> OrderItems { get; set; } = new();
}
 
public class DoctorOrderItemDto
{
    public int OrderItemId { get; set; }
 
    public int OrderId { get; set; }
 
    public int DrugId { get; set; }
 
    public string DrugName { get; set; } = string.Empty;
 
    public int Quantity { get; set; }
 
    public decimal UnitPrice { get; set; }
 
    public decimal SubTotal { get; set; }
}