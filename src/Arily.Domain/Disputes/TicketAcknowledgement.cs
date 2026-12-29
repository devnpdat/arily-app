using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Disputes;

/// <summary>Nông dân xác nhận đã xem phiếu cân. Unique (TenantId, WeighingTicketId, FarmerId). Chưa có endpoint (đợi P1-02).</summary>
public class TicketAcknowledgement : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public Guid WeighingTicketId { get; private set; }
    public Guid FarmerId { get; private set; }
    public DateTime AcknowledgedAt { get; private set; }
    public Guid? LinkId { get; private set; }

    protected TicketAcknowledgement() { }

    /// <summary>Tạo bản xác nhận. Việc chống trùng (đã xác nhận rồi thì không tạo lại) do nơi gọi kiểm tra trước khi insert.</summary>
    public static TicketAcknowledgement Acknowledge(
        Guid id,
        Guid? tenantId,
        Guid weighingTicketId,
        Guid farmerId,
        DateTime acknowledgedAt,
        Guid? linkId)
    {
        return new TicketAcknowledgement
        {
            Id = id,
            TenantId = tenantId,
            WeighingTicketId = weighingTicketId,
            FarmerId = farmerId,
            AcknowledgedAt = acknowledgedAt,
            LinkId = linkId
        };
    }
}
