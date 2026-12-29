using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Collection.PriceCommitments;

public class PriceCommitmentDto : FullAuditedEntityDto<Guid>
{
    public string No { get; set; } = null!;
    public Guid FarmerId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? GardenId { get; set; }
    public decimal PricePerKg { get; set; }
    public decimal? EstimatedKg { get; set; }
    public DateOnly HarvestFrom { get; set; }
    public DateOnly HarvestTo { get; set; }
    public string? Note { get; set; }

    /// <summary>Trạng thái đã lưu.</summary>
    public PriceCommitmentStatus Status { get; set; }

    /// <summary>Trạng thái hiệu lực: Expired khi quá ngày thu hoạch mà chưa xác nhận (tính khi đọc).</summary>
    public PriceCommitmentStatus EffectiveStatus { get; set; }

    /// <summary>Thời điểm thương lái gửi (UTC).</summary>
    public DateTime? TraderConfirmedAt { get; set; }

    public DateTime? ConfirmedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? RejectReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
}

public class CreatePriceCommitmentDto
{
    [Required]
    public Guid FarmerId { get; set; }

    [Required]
    public Guid ProductId { get; set; }

    public Guid? GardenId { get; set; }

    public decimal PricePerKg { get; set; }

    public decimal? EstimatedKg { get; set; }

    public DateOnly HarvestFrom { get; set; }

    public DateOnly HarvestTo { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }
}

public class UpdatePriceCommitmentDto
{
    public Guid? GardenId { get; set; }

    public decimal PricePerKg { get; set; }

    public decimal? EstimatedKg { get; set; }

    public DateOnly HarvestFrom { get; set; }

    public DateOnly HarvestTo { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }
}

public class CancelPriceCommitmentDto
{
    /// <summary>Bắt buộc khi giá hẹn đã được nông dân xác nhận.</summary>
    [StringLength(500)]
    public string? Reason { get; set; }
}

public class GetPriceCommitmentListInput : PagedAndSortedResultRequestDto
{
    public Guid? FarmerId { get; set; }
    public Guid? ProductId { get; set; }

    /// <summary>Lọc theo trạng thái hiệu lực (có Expired).</summary>
    public PriceCommitmentStatus? Status { get; set; }
}
