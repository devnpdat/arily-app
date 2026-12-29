using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Disputes;

public class DisputeEventDto : EntityDto<Guid>
{
    public Guid DisputeId { get; set; }
    public DisputeEventType EventType { get; set; }
    public DisputeActorType ActorType { get; set; }
    public Guid? ActorUserId { get; set; }
    public DisputeStatus? FromStatus { get; set; }
    public DisputeStatus? ToStatus { get; set; }
    public string? Note { get; set; }
    public DateTime CreationTime { get; set; }
}

public class DisputeDto : EntityDto<Guid>
{
    public string DisputeNo { get; set; } = null!;
    public Guid FarmerId { get; set; }
    public DisputeSubjectType SubjectType { get; set; }
    public Guid SubjectId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public DisputeReasonQuick QuickReason { get; set; }
    public string? FarmerNote { get; set; }
    public DisputeStatus Status { get; set; }
    public DisputeOutcome Outcome { get; set; }
    public string? ResolutionNote { get; set; }
    public Guid? AdjustmentLedgerId { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? FirstResponseAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public Guid? AssignedUserId { get; set; }
    public bool IsOverdue { get; set; }
    public short ReopenCount { get; set; }
    public Guid ClientRequestId { get; set; }
    public string ConcurrencyStamp { get; set; } = null!;

    /// <summary>Chỉ có khi lấy chi tiết (GetAsync).</summary>
    public List<DisputeEventDto> Events { get; set; } = new();
}

public class GetDisputeListInput : PagedAndSortedResultRequestDto
{
    public DisputeStatus? Status { get; set; }
    public bool? IsOverdue { get; set; }
    public Guid? FarmerId { get; set; }
    public Guid? AssignedUserId { get; set; }
}

public class CreateDisputeOnBehalfDto
{
    [Required]
    public Guid FarmerId { get; set; }

    public DisputeSubjectType SubjectType { get; set; }

    [Required]
    public Guid SubjectId { get; set; }

    public DisputeReasonQuick QuickReason { get; set; }

    [StringLength(500)]
    public string? FarmerNote { get; set; }

    /// <summary>Khoá idempotency do client sinh.</summary>
    [Required]
    public Guid ClientRequestId { get; set; }
}

public class ResolveDisputeDto
{
    public DisputeOutcome Outcome { get; set; }

    [Required]
    [StringLength(1000)]
    public string ResolutionNote { get; set; } = null!;

    /// <summary>Số tiền điều chỉnh tăng nợ phải trả nông dân (VND). Bỏ trống/0 hoặc Rejected: không ghi sổ.</summary>
    public decimal? AdjustmentAmount { get; set; }

    /// <summary>Khoá idempotency: gọi lại cùng khoá khi đã Resolved thì trả kết quả cũ.</summary>
    public Guid? ClientRequestId { get; set; }
}
