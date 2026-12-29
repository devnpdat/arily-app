using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Collection;

/// <summary>Phiếu cân</summary>
public class WeighingTicket : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public string TicketNo { get; set; } = null!;

    /// <summary>Cân bì (kg)</summary>
    public decimal GrossWeightKg { get; private set; }

    /// <summary>Trọng lượng bao bì (kg)</summary>
    public decimal TareWeightKg { get; private set; }

    /// <summary>Trọng lượng thực (kg)</summary>
    public decimal NetWeightKg { get; private set; }

    /// <summary>Tạp chất đo được (%), null = không đo.</summary>
    public decimal? ImpurityPercent { get; private set; }

    /// <summary>Độ ẩm đo được (%), null = không đo.</summary>
    public decimal? MoisturePercent { get; private set; }

    /// <summary>Khối lượng trừ tạp chất (kg).</summary>
    public decimal ImpurityKg { get; private set; }

    /// <summary>Khối lượng trừ độ ẩm (kg).</summary>
    public decimal MoistureKg { get; private set; }

    /// <summary>Khối lượng tính tiền = Net − ImpurityKg − MoistureKg (kg).</summary>
    public decimal PayableWeightKg { get; private set; }

    /// <summary>Snapshot độ ẩm chuẩn (%) đã dùng khi tính; null nếu sản phẩm không bật quy tắc.</summary>
    public decimal? StandardMoisturePercent { get; private set; }

    /// <summary>Snapshot ngưỡng miễn trừ độ ẩm (%) đã dùng khi tính; null nếu sản phẩm không bật quy tắc.</summary>
    public decimal? MoistureExemptThresholdPercent { get; private set; }

    public DateTime WeighedAt { get; set; }
    public DateTime? PrintedAt { get; set; }
    public string? Note { get; set; }

    /// <summary>Khoá idempotency do client (mobile) sinh; gửi lại cùng giá trị thì không tạo bản ghi mới.</summary>
    public string? ClientRequestId { get; set; }

    /// <summary>Cân đã dùng; null với phiếu cũ hoặc phiếu không chọn cân.</summary>
    public Guid? ScaleId { get; private set; }

    /// <summary>Snapshot mã cân lúc tạo phiếu (đổi cân sau này không đổi phiếu cũ).</summary>
    public string? ScaleCode { get; private set; }

    /// <summary>Snapshot ngày hết hạn kiểm định của cân lúc tạo phiếu.</summary>
    public DateOnly? ScaleVerificationExpiresAt { get; private set; }

    /// <summary>Ghi cân dùng cho phiếu và chụp snapshot. Kiểm tra cân hoạt động và tải trọng trước.</summary>
    public void AssignScale(Arily.Scales.Scale scale)
    {
        scale.EnsureCanWeigh(GrossWeightKg);
        ScaleId = scale.Id;
        ScaleCode = scale.Code;
        ScaleVerificationExpiresAt = scale.VerificationExpiresAt;
    }

    /// <summary>Đơn vị người dùng đã nhập khối lượng (snapshot để hiển thị). Số liệu luôn lưu kg; phiếu cũ = Kg.</summary>
    public WeightUnit InputUnit { get; private set; } = WeightUnit.Kg;

    protected WeighingTicket() { }

    /// <param name="grossWeightKg">Đã quy đổi sang kg.</param>
    /// <param name="tareWeightKg">Đã quy đổi sang kg.</param>
    /// <param name="inputUnit">Đơn vị người dùng đã nhập (chỉ để hiển thị lại).</param>
    public WeighingTicket(Guid id, Guid? tenantId, Guid purchaseOrderId, string ticketNo, decimal grossWeightKg, decimal tareWeightKg, DateTime weighedAt, WeightUnit inputUnit = WeightUnit.Kg) : base(id)
    {
        if (!Enum.IsDefined(inputUnit))
            throw new ArgumentOutOfRangeException(nameof(inputUnit), inputUnit, "Đơn vị khối lượng không hợp lệ.");
        InputUnit = inputUnit;
        TenantId = tenantId;
        PurchaseOrderId = purchaseOrderId;
        TicketNo = ticketNo;
        SetWeights(grossWeightKg, tareWeightKg);
        WeighedAt = weighedAt;
    }

    /// <summary>Đặt cân bì và bao bì, tính lại NetWeightKg. Gross &gt; 0, Tare ≥ 0, Tare &lt; Gross (Net luôn dương).</summary>
    public void SetWeights(decimal grossWeightKg, decimal tareWeightKg)
    {
        if (grossWeightKg <= 0)
            throw new BusinessException(ArilyDomainErrorCodes.WeighingGrossMustBePositive);
        if (tareWeightKg < 0)
            throw new BusinessException(ArilyDomainErrorCodes.WeighingTareMustNotBeNegative);
        if (tareWeightKg >= grossWeightKg)
            throw new BusinessException(ArilyDomainErrorCodes.WeighingTareMustBeLessThanGross);

        var netWeightKg = grossWeightKg - tareWeightKg;

        // Đã có chỉ số: tính lại khoản trừ theo Net mới, dùng snapshot quy tắc đã lưu (không kiểm cảnh báo).
        // Tính trước khi gán để lỗi (vd Payable ≤ 0) không làm phiếu ở trạng thái nửa vời.
        QualityResult? recomputed = null;
        if (ImpurityPercent != null || MoisturePercent != null || StandardMoisturePercent != null)
        {
            var ruleFromSnapshot = new QualityRuleParameters(
                StandardMoisturePercent != null,
                MoistureMode.Formula,
                StandardMoisturePercent ?? 0,
                MoistureExemptThresholdPercent ?? 0,
                null,
                null);
            recomputed = QualityDeductionCalculator.Calculate(netWeightKg, ImpurityPercent, MoisturePercent, ruleFromSnapshot);
        }

        GrossWeightKg = grossWeightKg;
        TareWeightKg = tareWeightKg;
        NetWeightKg = netWeightKg;

        // Chưa có chỉ số: Payable = Net, khoản trừ 0.
        ImpurityKg = recomputed?.ImpurityKg ?? 0m;
        MoistureKg = recomputed?.MoistureKg ?? 0m;
        PayableWeightKg = recomputed?.PayableWeightKg ?? netWeightKg;
    }

    /// <summary>
    /// Đặt chỉ số tạp chất/độ ẩm và tính khoản trừ bằng <see cref="QualityDeductionCalculator"/>.
    /// rule = null hoặc quy tắc không bật: Payable = Net, khoản trừ 0.
    /// Vượt ngưỡng cảnh báo mà confirmOverThreshold = false thì BusinessException.
    /// </summary>
    public QualityResult ApplyQuality(
        decimal? impurityPercent,
        decimal? moisturePercent,
        QualityRuleParameters? rule,
        bool confirmOverThreshold)
    {
        var result = QualityDeductionCalculator.Calculate(NetWeightKg, impurityPercent, moisturePercent, rule);

        if (result.ExceedsWarning && !confirmOverThreshold)
            throw new BusinessException(ArilyDomainErrorCodes.QualityOverThresholdNeedsConfirm);

        ImpurityPercent = impurityPercent;
        MoisturePercent = moisturePercent;
        ImpurityKg = result.ImpurityKg;
        MoistureKg = result.MoistureKg;
        PayableWeightKg = result.PayableWeightKg;
        StandardMoisturePercent = result.StandardMoisturePercent;
        MoistureExemptThresholdPercent = result.MoistureExemptThresholdPercent;
        return result;
    }
}
