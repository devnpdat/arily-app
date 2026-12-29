using System;
using System.ComponentModel.DataAnnotations;
using Arily.Enums;
using Volo.Abp.Application.Dtos;

namespace Arily.Inventory.Lots;

public class LotLabTestDto : FullAuditedEntityDto<Guid>
{
    public Guid LotId { get; set; }
    public LabAnalyte Analyte { get; set; }
    public string LabName { get; set; } = null!;
    public string ReportNo { get; set; } = null!;
    public DateOnly SampledDate { get; set; }
    public decimal? ResultValue { get; set; }
    public string? Unit { get; set; }
    public decimal? LimitValue { get; set; }
    public LabTestResult Result { get; set; }
    public string? Note { get; set; }
}

/// <summary>Kiểm tra chi tiết (rỗng, độ dài, âm, ngày) nằm ở domain để trả mã lỗi nghiệp vụ.</summary>
public class CreateUpdateLotLabTestDto
{
    public LabAnalyte Analyte { get; set; }

    [StringLength(1000)]
    public string LabName { get; set; } = null!;

    [StringLength(1000)]
    public string ReportNo { get; set; } = null!;

    public DateOnly SampledDate { get; set; }
    public decimal? ResultValue { get; set; }

    [StringLength(1000)]
    public string? Unit { get; set; }

    public decimal? LimitValue { get; set; }

    /// <summary>
    /// Bắt buộc khi thiếu ResultValue hoặc LimitValue. Nếu có đủ cả hai, hệ thống tự tính
    /// (đạt khi ResultValue &lt;= LimitValue) và bỏ qua giá trị này.
    /// </summary>
    public LabTestResult? Result { get; set; }

    [StringLength(2000)]
    public string? Note { get; set; }
}

/// <summary>Kết quả kiểm nghiệm mới nhất của một chất trên lô (theo ngày lấy mẫu).</summary>
public class LotLabTestSummaryDto
{
    public LabAnalyte Analyte { get; set; }
    public LabTestResult Result { get; set; }
    public DateOnly SampledDate { get; set; }
}
