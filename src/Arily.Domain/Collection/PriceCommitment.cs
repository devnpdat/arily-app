using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>
/// P3-04 bản nhẹ: giá hẹn. Thương lái hẹn mua sản phẩm của nông dân ở mức X đ/kg trong khoảng ngày thu hoạch,
/// nông dân xác nhận hoặc từ chối trên link /f/{token}. Không đặt cọc, không chữ ký điện tử.
/// Trạng thái Expired không lưu: tính khi đọc bằng <see cref="GetEffectiveStatus"/>.
/// </summary>
public class PriceCommitment : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int NoMaxLength = 30;
    public const int NoteMaxLength = 500;
    public const int RejectReasonMaxLength = 200;
    public const int CancelReasonMaxLength = 500;
    public const int IpHashMaxLength = 64;

    public Guid? TenantId { get; set; }

    /// <summary>Số giá hẹn, duy nhất theo tenant (GH-{năm}-{6 chữ số}).</summary>
    public string No { get; private set; } = null!;

    public Guid FarmerId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? GardenId { get; private set; }

    /// <summary>Giá hẹn (VND/kg), &gt; 0.</summary>
    public decimal PricePerKg { get; private set; }

    public decimal? EstimatedKg { get; private set; }

    /// <summary>Ngày thu hoạch (giờ VN).</summary>
    public DateOnly HarvestFrom { get; private set; }

    public DateOnly HarvestTo { get; private set; }

    public string? Note { get; private set; }

    /// <summary>Trạng thái đã lưu. Dùng <see cref="GetEffectiveStatus"/> để có Expired.</summary>
    public PriceCommitmentStatus Status { get; private set; }

    /// <summary>Thời điểm thương lái gửi cho nông dân (UTC).</summary>
    public DateTime? TraderConfirmedAt { get; private set; }

    public DateTime? ConfirmedAt { get; private set; }

    /// <summary>HMAC của IP lúc nông dân xác nhận. Không lưu IP thô.</summary>
    public string? ConfirmedIpHash { get; private set; }

    public DateTime? RejectedAt { get; private set; }
    public string? RejectReason { get; private set; }

    public DateTime? CancelledAt { get; private set; }
    public string? CancelReason { get; private set; }

    protected PriceCommitment() { }

    public PriceCommitment(
        Guid id,
        Guid? tenantId,
        string no,
        Guid farmerId,
        Guid productId,
        Guid? gardenId,
        decimal pricePerKg,
        decimal? estimatedKg,
        DateOnly harvestFrom,
        DateOnly harvestTo,
        string? note) : base(id)
    {
        if (string.IsNullOrWhiteSpace(no) || no.Length > NoMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);

        TenantId = tenantId;
        No = no;
        FarmerId = farmerId;
        ProductId = productId;
        Status = PriceCommitmentStatus.Draft;
        SetDetails(gardenId, pricePerKg, estimatedKg, harvestFrom, harvestTo, note);
    }

    /// <summary>Chỉ sửa được khi còn Draft. Không đổi nông dân/sản phẩm (huỷ và tạo lại).</summary>
    public void Update(Guid? gardenId, decimal pricePerKg, decimal? estimatedKg, DateOnly harvestFrom, DateOnly harvestTo, string? note)
    {
        if (Status != PriceCommitmentStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentNotDraft);
        SetDetails(gardenId, pricePerKg, estimatedKg, harvestFrom, harvestTo, note);
    }

    private void SetDetails(Guid? gardenId, decimal pricePerKg, decimal? estimatedKg, DateOnly harvestFrom, DateOnly harvestTo, string? note)
    {
        if (pricePerKg <= 0 || (estimatedKg.HasValue && estimatedKg.Value < 0))
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentPriceInvalid);
        if (harvestFrom > harvestTo)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentDatesInvalid);

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note != null && note.Length > NoteMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);

        GardenId = gardenId;
        PricePerKg = VndMoney.Round(pricePerKg);
        if (PricePerKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentPriceInvalid);
        EstimatedKg = estimatedKg;
        HarvestFrom = harvestFrom;
        HarvestTo = harvestTo;
        Note = note;
    }

    /// <summary>Quá HarvestTo mà chưa Confirmed (và chưa Rejected/Cancelled) thì coi là Expired.</summary>
    public PriceCommitmentStatus GetEffectiveStatus(DateOnly todayVn)
        => (Status == PriceCommitmentStatus.Draft || Status == PriceCommitmentStatus.Sent) && HarvestTo < todayVn
            ? PriceCommitmentStatus.Expired
            : Status;

    /// <summary>Draft → Sent. Không gửi được khi đã quá hạn thu hoạch.</summary>
    public void Send(DateTime nowUtc, DateOnly todayVn)
    {
        if (Status != PriceCommitmentStatus.Draft)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
        if (HarvestTo < todayVn)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentExpired);

        Status = PriceCommitmentStatus.Sent;
        TraderConfirmedAt = nowUtc;
    }

    /// <summary>
    /// Sent → Confirmed, chỉ nông dân gọi. Đã Confirmed thì trả false (không đổi gì, không lỗi) để gọi lại an toàn.
    /// </summary>
    public bool Confirm(DateTime nowUtc, DateOnly todayVn, string? ipHash)
    {
        if (Status == PriceCommitmentStatus.Confirmed)
            return false;
        if (Status != PriceCommitmentStatus.Sent)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
        if (HarvestTo < todayVn)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentExpired);

        Status = PriceCommitmentStatus.Confirmed;
        ConfirmedAt = nowUtc;
        ConfirmedIpHash = ipHash is { Length: > IpHashMaxLength } ? ipHash[..IpHashMaxLength] : ipHash;
        return true;
    }

    /// <summary>Sent → Rejected, chỉ nông dân gọi. Đã Rejected thì trả false.</summary>
    public bool Reject(DateTime nowUtc, DateOnly todayVn, string? reason)
    {
        if (Status == PriceCommitmentStatus.Rejected)
            return false;
        if (Status != PriceCommitmentStatus.Sent)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
        if (HarvestTo < todayVn)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentExpired);

        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason != null && reason.Length > RejectReasonMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);

        Status = PriceCommitmentStatus.Rejected;
        RejectedAt = nowUtc;
        RejectReason = reason;
        return true;
    }

    /// <summary>Huỷ khi Draft/Sent; huỷ khi Confirmed bắt buộc có lý do. Rejected/Cancelled không huỷ được.</summary>
    public void Cancel(string? reason, DateTime nowUtc)
    {
        if (Status != PriceCommitmentStatus.Draft
            && Status != PriceCommitmentStatus.Sent
            && Status != PriceCommitmentStatus.Confirmed)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);

        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason != null && reason.Length > CancelReasonMaxLength)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);
        if (Status == PriceCommitmentStatus.Confirmed && reason == null)
            throw new BusinessException(ArilyDomainErrorCodes.PriceCommitmentCancelReasonRequired);

        Status = PriceCommitmentStatus.Cancelled;
        CancelledAt = nowUtc;
        CancelReason = reason;
    }

    /// <summary>P2-08: xoá ghi chú, lý do từ chối/huỷ (văn bản tự do) và hash IP khi ẩn danh hoá. Giữ giá, ngày, trạng thái.</summary>
    public void Scrub()
    {
        Note = null;
        RejectReason = null;
        CancelReason = null;
        ConfirmedIpHash = null;
    }

    /// <summary>
    /// Đơn mua có nằm dưới giá hẹn không: chỉ khi Confirmed, ngày đơn (giờ VN) trong [HarvestFrom, HarvestTo] và giá đơn &lt; giá hẹn.
    /// </summary>
    public bool IsBelowCommittedPrice(DateOnly orderDateVn, decimal unitPrice)
        => Status == PriceCommitmentStatus.Confirmed
           && orderDateVn >= HarvestFrom
           && orderDateVn <= HarvestTo
           && unitPrice < PricePerKg;
}
