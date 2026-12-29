using System;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Arily.Inventory;

/// <summary>
/// Kết quả kiểm nghiệm (Cd, vàng O, dư lượng BVTV...) của một lô.
/// Duy nhất theo (tenant, lô, chất, số phiếu) trong số bản ghi chưa xoá.
/// </summary>
public class LotLabTest : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public const int MaxLabNameLength = 200;
    public const int MaxReportNoLength = 100;
    public const int MaxUnitLength = 20;
    public const int MaxNoteLength = 500;
    public const int ValueScale = 6;

    /// <summary>Giá trị tuyệt đối tối đa của numeric(18,6).</summary>
    private const decimal ValueLimit = 1_000_000_000_000m;

    public Guid? TenantId { get; set; }
    public Guid LotId { get; private set; }
    public LabAnalyte Analyte { get; private set; }
    public string LabName { get; private set; } = null!;
    public string ReportNo { get; private set; } = null!;
    public DateOnly SampledDate { get; private set; }
    public decimal? ResultValue { get; private set; }
    public string? Unit { get; private set; }
    public decimal? LimitValue { get; private set; }
    public LabTestResult Result { get; private set; }
    public string? Note { get; private set; }

    protected LotLabTest() { }

    public LotLabTest(
        Guid id, Guid? tenantId, Guid lotId, LabAnalyte analyte, string labName, string reportNo,
        DateOnly sampledDate, decimal? resultValue, string? unit, decimal? limitValue,
        LabTestResult? result, string? note, DateOnly today) : base(id)
    {
        TenantId = tenantId;
        LotId = lotId;
        Update(analyte, labName, reportNo, sampledDate, resultValue, unit, limitValue, result, note, today);
    }

    /// <summary>
    /// Đặt lại toàn bộ nội dung phiếu (không đổi lô). Kiểm tra xong mới gán nên lỗi không để bản ghi nửa vời.
    /// Khi có đủ ResultValue và LimitValue, Result luôn được tự tính (đạt khi ResultValue &lt;= LimitValue)
    /// và bỏ qua giá trị <paramref name="result"/> người dùng gửi nếu trái với tính toán.
    /// Thiếu một trong hai thì bắt buộc phải có <paramref name="result"/>.
    /// <paramref name="today"/> là ngày hôm nay theo giờ VN; ngày lấy mẫu không được sau ngày này.
    /// </summary>
    public void Update(
        LabAnalyte analyte, string labName, string reportNo, DateOnly sampledDate,
        decimal? resultValue, string? unit, decimal? limitValue, LabTestResult? result, string? note, DateOnly today)
    {
        if (!Enum.IsDefined(analyte))
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);

        var lab = labName?.Trim();
        if (string.IsNullOrEmpty(lab) || lab.Length > MaxLabNameLength)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);

        var no = reportNo?.Trim();
        if (string.IsNullOrEmpty(no) || no.Length > MaxReportNoLength)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);

        var u = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
        if (u != null && u.Length > MaxUnitLength)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);

        var n = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (n != null && n.Length > MaxNoteLength)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);

        if (sampledDate == default)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);
        if (sampledDate > today)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestSampledDateInFuture);

        EnsureValueValid(resultValue);
        EnsureValueValid(limitValue);

        LabTestResult finalResult;
        if (resultValue.HasValue && limitValue.HasValue)
        {
            finalResult = resultValue.Value <= limitValue.Value ? LabTestResult.Pass : LabTestResult.Fail;
        }
        else
        {
            if (!result.HasValue)
                throw new BusinessException(ArilyDomainErrorCodes.LotLabTestResultRequired);
            if (!Enum.IsDefined(result.Value))
                throw new BusinessException(ArilyDomainErrorCodes.LotLabTestFieldInvalid);
            finalResult = result.Value;
        }

        Analyte = analyte;
        LabName = lab;
        ReportNo = no;
        SampledDate = sampledDate;
        ResultValue = resultValue;
        Unit = u;
        LimitValue = limitValue;
        Result = finalResult;
        Note = n;
    }

    private static void EnsureValueValid(decimal? value)
    {
        if (!value.HasValue) return;
        var v = value.Value;
        if (v < 0 || v >= ValueLimit || Math.Round(v, ValueScale) != v)
            throw new BusinessException(ArilyDomainErrorCodes.LotLabTestValueInvalid);
    }
}
