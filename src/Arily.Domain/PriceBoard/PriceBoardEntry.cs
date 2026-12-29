using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.PriceBoard;

/// <summary>
/// Một lần đăng giá niêm yết của thương lái (P1-05). Chỉ thêm, không sửa, không xoá.
/// Sửa giá = bản mới (Version + 1, SupersedesId trỏ bản cũ). Bản hiệu lực của khoá
/// (Product, EffectiveDate, SessionNo, Grade) là bản có Version lớn nhất.
/// </summary>
public class PriceBoardEntry : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int GradeMaxLength = 50;
    public const int NoteMaxLength = 300;
    public const int DefaultSessionNo = 1;
    public const decimal MaxPricePerKg = 10_000_000m;

    public Guid? TenantId { get; private set; }
    public Guid ProductId { get; private set; }

    /// <summary>Ngày theo giờ Việt Nam (UTC+7).</summary>
    public DateOnly EffectiveDate { get; private set; }

    public int SessionNo { get; private set; }

    /// <summary>Không bao giờ null: không có hạng thì lưu "" để unique index chạy đúng trên Postgres.</summary>
    public string Grade { get; private set; } = string.Empty;

    public decimal UnitPricePerKg { get; private set; }
    public string? Note { get; private set; }
    public int Version { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public DateTime PublishedAt { get; private set; }
    public Guid? ClientRequestId { get; private set; }

    protected PriceBoardEntry()
    {
    }

    private PriceBoardEntry(Guid id) : base(id)
    {
    }

    public static PriceBoardEntry Create(
        Guid id,
        Guid? tenantId,
        Guid productId,
        DateOnly effectiveDate,
        int sessionNo,
        string grade,
        decimal unitPricePerKg,
        string? note,
        int version,
        Guid? supersedesId,
        DateTime publishedAt,
        Guid clientRequestId)
    {
        return new PriceBoardEntry(id)
        {
            TenantId = tenantId,
            ProductId = productId,
            EffectiveDate = effectiveDate,
            SessionNo = sessionNo,
            Grade = grade,
            UnitPricePerKg = unitPricePerKg,
            Note = note,
            Version = version,
            SupersedesId = supersedesId,
            PublishedAt = publishedAt,
            ClientRequestId = clientRequestId
        };
    }

    public static string NormalizeGrade(string? grade) => grade?.Trim() ?? string.Empty;
}
