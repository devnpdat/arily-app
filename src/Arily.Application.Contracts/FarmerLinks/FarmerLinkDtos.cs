using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;

namespace Arily.FarmerLinks;

public class IssueFarmerAccessLinkInput
{
    [Required]
    public Guid ClientRequestId { get; set; }

    /// <summary>Số ngày hiệu lực, 1..30. Bỏ trống = 7 ngày.</summary>
    [Range(1, 30)]
    public int? ValidDays { get; set; }

    /// <summary>true = xếp link vào hàng đợi thông báo gửi cho nông dân (cần consent). Mặc định false.</summary>
    public bool SendToFarmer { get; set; }
}

public class IssueFarmerAccessLinkResult
{
    public Guid Id { get; set; }
    public string TokenPrefix { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Url đầy đủ, chỉ có ở lần cấp đầu tiên. Gọi lại idempotent thì null.</summary>
    public string? Url { get; set; }

    /// <summary>Chỉ có khi input.SendToFarmer = true: kết quả xếp thông báo (không ném lỗi khi thiếu consent).</summary>
    public DebtLinkEnqueueStatus? SendStatus { get; set; }
}

public class RevokeFarmerAccessLinkInput
{
    [StringLength(256)]
    public string? Reason { get; set; }
}

public class FarmerAccessLinkDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public string TokenPrefix { get; set; } = null!;
    public FarmerLinkScope Scope { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public Guid? IssuedByUserId { get; set; }
    public int AccessCount { get; set; }
    public DateTime? LastAccessAt { get; set; }
    public DateTime CreationTime { get; set; }
    public bool IsActive { get; set; }
}

public class PortalLedgerRow
{
    public DateTime Date { get; set; }
    public FarmerDebtLedgerType Kind { get; set; }
    public string KindLabel { get; set; } = null!;
    public string? Ref { get; set; }

    /// <summary>Có khi dòng sổ là của phiếu cân (ReferenceNo "WT-{id:N}"): dùng để link sang trang chi tiết phiếu.</summary>
    public Guid? TicketId { get; set; }
    public decimal AmountVnd { get; set; }
    public decimal BalanceAfterVnd { get; set; }
}

/// <summary>Ai nợ ai. Quy ước sổ: số dư dương = thương lái còn nợ nông dân.</summary>
public enum FarmerBalanceDirection
{
    Settled = 0,
    TraderOwesFarmer = 1,
    FarmerOwesTrader = 2
}

public class PortalPriceCommitmentRow
{
    public Guid Id { get; set; }
    public string ProductName { get; set; } = null!;
    public decimal PricePerKg { get; set; }
    public DateOnly HarvestFrom { get; set; }
    public DateOnly HarvestTo { get; set; }

    /// <summary>true = nông dân đã xác nhận; false = còn chờ (Sent).</summary>
    public bool Confirmed { get; set; }
    public DateTime? ConfirmedAt { get; set; }
}

/// <summary>P3-06: dự báo thu hoạch đang theo dõi của nông dân.</summary>
public class PortalHarvestForecastRow
{
    public Guid Id { get; set; }
    public string ProductName { get; set; } = null!;
    public DateOnly ExpectedFrom { get; set; }
    public DateOnly ExpectedTo { get; set; }
    public decimal? EstimatedKg { get; set; }
}

/// <summary>P3-06: sản phẩm chọn trong form báo thu hoạch.</summary>
public class PortalProductOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
}

public class CreateFarmerHarvestForecastInput
{
    public Guid ProductId { get; set; }
    public Guid? GardenId { get; set; }
    public DateOnly ExpectedFrom { get; set; }
    public DateOnly ExpectedTo { get; set; }
    public decimal? EstimatedKg { get; set; }
    public string? Note { get; set; }
}

public class FarmerPortalViewModel
{
    public string DisplayName { get; set; } = null!;
    public string MaskedPhone { get; set; } = null!;

    /// <summary>Số dư có dấu theo quy ước sổ (dương = thương lái nợ nông dân).</summary>
    public decimal BalanceVnd { get; set; }

    /// <summary>Do app service tính từ BalanceVnd; renderer chỉ hiển thị.</summary>
    public FarmerBalanceDirection BalanceDirection { get; set; }

    public static FarmerBalanceDirection DirectionOf(decimal balanceVnd) => balanceVnd switch
    {
        > 0 => FarmerBalanceDirection.TraderOwesFarmer,
        < 0 => FarmerBalanceDirection.FarmerOwesTrader,
        _ => FarmerBalanceDirection.Settled
    };

    public DateTime AsOf { get; set; }

    /// <summary>P3-04: giá hẹn đang chờ xác nhận (Sent) hoặc đã xác nhận (Confirmed), chưa quá hạn thu hoạch.</summary>
    public List<PortalPriceCommitmentRow> PriceCommitments { get; set; } = new();

    /// <summary>P3-06: dự báo thu hoạch đang theo dõi (Active) và danh sách sản phẩm cho form.</summary>
    public List<PortalHarvestForecastRow> HarvestForecasts { get; set; } = new();
    public List<PortalProductOption> ProductOptions { get; set; } = new();

    /// <summary>P3-06b: hiện ô lọc sản phẩm theo tên (tenant có nhiều sản phẩm hơn giới hạn, hoặc đang lọc).</summary>
    public bool ProductFilterVisible { get; set; }

    /// <summary>P3-06b: từ khoá lọc (query string q) đang áp dụng; null nếu không lọc.</summary>
    public string? ProductQuery { get; set; }
    public List<PortalLedgerRow> Rows { get; set; } = new();
    public string? NextCursor { get; set; }
}

public class FarmerPortalResult
{
    public FarmerLinkAccessResult Status { get; set; }

    /// <summary>Chỉ có khi Status = Ok.</summary>
    public FarmerPortalViewModel? Model { get; set; }
}

/// <summary>Kết quả nghiệp vụ của các thao tác POST trên trang nông dân (khi link hợp lệ).</summary>
public enum FarmerPortalOutcome
{
    Ok = 0,
    NotFound = 1,
    TooManyDisputes = 2,
    ReopenNotAllowed = 3,
    InvalidInput = 4,
    TooManyForecasts = 5,

    /// <summary>P3-05: quá 30 dòng nhật ký trong ngày.</summary>
    TooManyDiaryEntries = 6,

    /// <summary>P3-05: quá 3 ảnh hoặc quá 1 ghi âm.</summary>
    DiaryTooManyFiles = 7,

    /// <summary>P3-05: ảnh &gt; 5 MB hoặc ghi âm &gt; 3 MB.</summary>
    DiaryFileTooLarge = 8,

    /// <summary>P3-05: tệp không đúng loại (kiểm theo nội dung, không theo đuôi tệp).</summary>
    DiaryFileInvalid = 9
}

/// <summary>P3-05: tệp nông dân gửi lên, đã đọc vào bộ nhớ. Không mang tên tệp gốc.</summary>
public class FarmerDiaryUploadInput
{
    public FarmingDiaryAttachmentKind Kind { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
}

public class CreateFarmerDiaryEntryInput
{
    public FarmingDiaryEventType EventType { get; set; }
    public Guid? GardenId { get; set; }
    public DateOnly PerformedOn { get; set; }
    public string? Note { get; set; }
    public string? InputName { get; set; }
    public string? Dosage { get; set; }
    public List<FarmerDiaryUploadInput> Uploads { get; set; } = new();
}

public class PortalDiaryAttachment
{
    public Guid Id { get; set; }
    public FarmingDiaryAttachmentKind Kind { get; set; }
}

public class PortalDiaryEntryRow
{
    public Guid Id { get; set; }
    public DateOnly PerformedOn { get; set; }
    public FarmingDiaryEventType EventType { get; set; }
    public string? GardenName { get; set; }
    public string? Note { get; set; }
    public string? InputName { get; set; }
    public string? Dosage { get; set; }
    public List<PortalDiaryAttachment> Attachments { get; set; } = new();
}

public class PortalGardenOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
}

public class FarmerDiaryResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public List<PortalDiaryEntryRow> Entries { get; set; } = new();
    public List<PortalGardenOption> GardenOptions { get; set; } = new();
    public string? NextCursor { get; set; }
}

/// <summary>Tệp đính kèm của chính nông dân. Người nhận phải Dispose <see cref="Content"/>.</summary>
public class FarmerDiaryFileResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public System.IO.Stream? Content { get; set; }
    public string? ContentType { get; set; }
}

/// <summary>
/// Status ≠ Ok: link bị từ chối, hoặc đối tượng không thuộc nông dân (Status = NotFound, cùng trang với token sai).
/// </summary>
public class FarmerPortalActionResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public FarmerPortalOutcome Outcome { get; set; }

    /// <summary>Mã KN-… của khiếu nại vừa tạo / đã có / vừa phản hồi.</summary>
    public string? DisputeNo { get; set; }

    /// <summary>true khi không tạo mới vì đã có khiếu nại cùng đối tượng đang xử lý hoặc gửi lặp cùng ClientRequestId.</summary>
    public bool AlreadyExisted { get; set; }
}

public class CreateFarmerDisputeInput
{
    public Guid TicketId { get; set; }
    public DisputeReasonQuick QuickReason { get; set; }

    /// <summary>Ghi chú tự do, tối đa 500 ký tự (service tự làm sạch và cắt).</summary>
    public string? Note { get; set; }

    public Guid ClientRequestId { get; set; }
}

public class PortalDeductionLine
{
    public string Label { get; set; } = null!;
    public string Explanation { get; set; } = null!;
}

public class FarmerTicketModel
{
    public Guid TicketId { get; set; }
    public string TicketNo { get; set; } = null!;
    public DateTime Date { get; set; }
    public string ProductName { get; set; } = null!;
    public decimal GrossWeightKg { get; set; }
    public decimal TareWeightKg { get; set; }
    public decimal NetWeightKg { get; set; }
    public decimal PayableWeightKg { get; set; }

    /// <summary>Đơn vị thương lái đã nhập trên phiếu cân; null = hiển thị theo kg.</summary>
    public WeightUnit? InputUnit { get; set; }

    public decimal UnitPriceVnd { get; set; }
    public decimal TotalAmountVnd { get; set; }
    public List<PortalDeductionLine> Deductions { get; set; } = new();
    public bool Acknowledged { get; set; }

    /// <summary>Đã có khiếu nại đang xử lý cho phiếu này (nếu có thì không hiện form tạo mới).</summary>
    public string? ActiveDisputeNo { get; set; }

    /// <summary>Sinh khi render, đặt trong input hidden của form khiếu nại.</summary>
    public Guid NewClientRequestId { get; set; }
}

public class FarmerTicketResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public FarmerTicketModel? Ticket { get; set; }
}

/// <summary>Sự kiện công khai của khiếu nại: không có ghi chú nội bộ, không có tên/ID nhân viên.</summary>
public class PortalDisputeEvent
{
    public DateTime At { get; set; }
    public string Label { get; set; } = null!;
}

public class FarmerDisputeModel
{
    public string DisputeNo { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public DisputeStatus Status { get; set; }
    public string StatusLabel { get; set; } = null!;
    public DateTime OpenedAt { get; set; }
    public DateTime DueAt { get; set; }
    public bool IsResolved { get; set; }
    public string? OutcomeLabel { get; set; }
    public string? Explanation { get; set; }
    public DisputeFarmerFeedback? Feedback { get; set; }

    /// <summary>Đã Resolved và nông dân chưa phản hồi → hiện 2 nút "Đã rõ" / "Chưa đồng ý".</summary>
    public bool CanGiveFeedback { get; set; }

    public List<PortalDisputeEvent> Events { get; set; } = new();
}

public class FarmerDisputeResult
{
    public FarmerLinkAccessResult Status { get; set; }
    public FarmerDisputeModel? Dispute { get; set; }
}
