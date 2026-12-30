using System;
using System.ComponentModel.DataAnnotations;

namespace Arily.Collection.PurchaseOrders;

public class CreatePurchaseOrderDto
{
    [Required]
    public Guid SessionId { get; set; }

    [Required]
    public Guid FarmerId { get; set; }

    public Guid? GardenId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    /// <summary>Để trống thì server tự sinh (PM + yyMMdd-NNNN).</summary>
    [StringLength(50)]
    public string? OrderNo { get; set; }

    [Required]
    public DateTime PurchaseDate { get; set; }

    [Range(0, 1000000)]
    public decimal ExpectedQuantityKg { get; set; }

    [Range(0, 10000000)]
    public decimal UnitPrice { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }
}
