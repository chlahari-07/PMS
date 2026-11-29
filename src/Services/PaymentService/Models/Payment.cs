using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Common;

namespace PaymentService.Models;

[Table("Payments")]
public class Payment
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PaymentId { get; set; }

    [Required]
    public int OrderId { get; set; } // Logical FK from Order table in OrderService (1:1 Order to Payment)

    [Required]
    [Column(TypeName = "decimal(10,2)")]
    public decimal Amount { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(20)]
    public string PaymentMethod { get; set; } = "UPI";

    [Required]
    [MaxLength(20)]
    public string PaymentStatus { get; set; } = PaymentStatuses.Pending;
}
