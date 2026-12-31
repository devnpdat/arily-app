using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Volo.Abp.Validation;

namespace Arily.Sync;

/// <summary>Giới hạn của API đồng bộ offline (P2-01).</summary>
public static class SyncLimits
{
    public const int MaxPushItems = 200;
    public const int MaxPullTake = 500;
    public const int DefaultPullTake = 200;
    public const int MaxClientRequestIdLength = 64;
}

/// <summary>Loại item được phép đẩy lên. Gửi dạng chuỗi để item lạ chỉ bị từ chối riêng, không làm hỏng cả batch.</summary>
public static class SyncItemTypes
{
    public const string WeighingTicket = "WeighingTicket";
    public const string PurchaseAdvance = "PurchaseAdvance";
    public const string FarmerPayment = "FarmerPayment";
    public const string Farmer = "Farmer";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncPushStatus
{
    Created = 1,
    Duplicate = 2,
    Rejected = 3
}

public class SyncPushInput
{
    /// <summary>Tối đa <see cref="SyncLimits.MaxPushItems"/> item mỗi lần.</summary>
    public List<SyncPushItemDto> Items { get; set; } = new();
}

public class SyncPushItemDto
{
    /// <summary>
    /// Bắt buộc, tối đa 64 ký tự. Được dùng làm ClientRequestId của phiếu (ghi đè giá trị trong payload).
    /// Không gắn attribute validation để một item sai chỉ bị Rejected riêng, không làm hỏng cả batch.
    /// </summary>
    public string? ClientRequestId { get; set; }

    /// <summary>
    /// <see cref="SyncItemTypes.WeighingTicket"/>, <see cref="SyncItemTypes.PurchaseAdvance"/>,
    /// <see cref="SyncItemTypes.FarmerPayment"/> hoặc <see cref="SyncItemTypes.Farmer"/>.
    /// Item Farmer được xử lý trước các loại khác trong cùng batch; kết quả vẫn trả theo thứ tự gửi.
    /// </summary>
    public string? Type { get; set; }

    /// <summary>
    /// DTO tạo sẵn có: CreateWeighingTicketDto, CreatePurchaseAdvanceDto, CreateFarmerPaymentDto
    /// hoặc CreateUpdateFarmerDto (Farmer).
    /// </summary>
    [DisableValidation]
    public JsonElement Payload { get; set; }

    /// <summary>Thời điểm app tạo bản ghi trên máy (UTC). Chỉ để đối chiếu, server không dùng để tính toán.</summary>
    public DateTime? ClientCreatedAt { get; set; }
}

public class SyncPushResultDto
{
    /// <summary>Cùng thứ tự với <see cref="SyncPushInput.Items"/>.</summary>
    public List<SyncPushItemResultDto> Results { get; set; } = new();
}

public class SyncPushItemResultDto
{
    public string? ClientRequestId { get; set; }
    public string? Type { get; set; }
    public SyncPushStatus Status { get; set; }

    /// <summary>Id bản ghi trên server (Created hoặc Duplicate).</summary>
    public Guid? ServerId { get; set; }

    /// <summary>
    /// Chỉ có nghĩa với tạm ứng hoặc khoản trả nông dân vừa được tạo (Created): khoản tiền mặt từ ngưỡng không dùng tiền mặt
    /// (theo lần hoặc cộng dồn cùng nông dân cùng ngày VN). Bản push lặp (Duplicate) luôn là false.
    /// </summary>
    public bool CashOverNonCashThreshold { get; set; }

    /// <summary>Mã lỗi BusinessException (Rejected).</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Thông báo đã localize (Rejected).</summary>
    public string? ErrorMessage { get; set; }
}

public class SyncPullInput
{
    /// <summary>Mốc UTC của lần kéo trước (<see cref="SyncPullResultDto.NextSince"/>). Bỏ trống = kéo toàn bộ.</summary>
    public DateTime? Since { get; set; }

    /// <summary>1 đến <see cref="SyncLimits.MaxPullTake"/>. Bỏ trống = <see cref="SyncLimits.DefaultPullTake"/>.</summary>
    public int? Take { get; set; }
}

public class SyncPullResultDto
{
    /// <summary>Giờ server (UTC) lấy TRƯỚC khi đọc dữ liệu.</summary>
    public DateTime ServerTime { get; set; }

    /// <summary>
    /// Giá trị app dùng làm <c>since</c> cho lần kéo sau: bằng <see cref="ServerTime"/> khi hết dữ liệu,
    /// hoặc mốc cuối của trang này khi <see cref="HasMore"/> = true.
    /// </summary>
    public DateTime NextSince { get; set; }

    public bool HasMore { get; set; }

    /// <summary>Ngưỡng cảnh báo tiền mặt (VND) để app cảnh báo cả khi offline. ≤ 0 = tắt.</summary>
    public decimal NonCashThresholdVnd { get; set; }

    public List<SyncFarmerDto> Farmers { get; set; } = new();
    public List<SyncProductDto> Products { get; set; } = new();
    public List<SyncUnitOfMeasureDto> Units { get; set; } = new();
    public List<SyncPriceDto> Prices { get; set; } = new();
    public List<SyncScaleDto> Scales { get; set; } = new();

    /// <summary>
    /// Đơn mua. Lần kéo đầu (since trống) chỉ gồm đơn Draft/Confirmed trong 30 ngày gần nhất;
    /// khi có since thì trả mọi trạng thái để app biết đơn đã Completed/Cancelled.
    /// </summary>
    public List<SyncPurchaseOrderDto> PurchaseOrders { get; set; } = new();

    /// <summary>Bản ghi đã xoá mềm sau <c>since</c>: app xoá khỏi máy.</summary>
    public List<SyncDeletedDto> Deleted { get; set; } = new();

    /// <summary>Loại dữ liệu bị bỏ qua vì tài khoản không có quyền xem (vd "Farmer").</summary>
    public List<string> RestrictedTypes { get; set; } = new();
}

public class SyncFarmerDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = null!;

    /// <summary>SĐT đã che theo PiiMasker (P1-09). Không bao giờ trả SĐT đầy đủ.</summary>
    public string MaskedPhone { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}

public class SyncProductDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public Guid UnitOfMeasureId { get; set; }
    public bool IsActive { get; set; }
}

public class SyncUnitOfMeasureDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public bool IsActive { get; set; }
}

/// <summary>Giá niêm yết của ngày hôm nay (giờ Việt Nam). Cùng khoá (Product, SessionNo, Grade) thì lấy Version lớn nhất.</summary>
public class SyncPriceDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public int SessionNo { get; set; }
    public string Grade { get; set; } = string.Empty;
    public decimal UnitPricePerKg { get; set; }
    public int Version { get; set; }
    public DateTime PublishedAt { get; set; }
}

public class SyncScaleDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public decimal MaxCapacityKg { get; set; }
    public decimal? DivisionKg { get; set; }
    public DateOnly? VerificationExpiresAt { get; set; }
    public bool IsActive { get; set; }
}

public class SyncPurchaseOrderDto
{
    public Guid Id { get; set; }
    public string OrderNo { get; set; } = null!;
    public Guid FarmerId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? GardenId { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>Draft | Confirmed | Completed | Cancelled.</summary>
    public string Status { get; set; } = null!;

    public DateTime PurchaseDate { get; set; }
}

public class SyncDeletedDto
{
    /// <summary>Farmer | Product | UnitOfMeasure | Scale | PurchaseOrder.</summary>
    public string Type { get; set; } = null!;

    public Guid Id { get; set; }
}
