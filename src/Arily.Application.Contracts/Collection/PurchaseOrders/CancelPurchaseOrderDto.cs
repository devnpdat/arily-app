using System.ComponentModel.DataAnnotations;

namespace Arily.Collection.PurchaseOrders;

public class CancelPurchaseOrderDto
{
    [Required]
    [StringLength(500)]
    public string Reason { get; set; } = null!;
}
