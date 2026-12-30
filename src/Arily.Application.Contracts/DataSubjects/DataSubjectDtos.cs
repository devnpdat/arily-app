using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.DataSubjects;

public class AnonymizeFarmerInput
{
    /// <summary>Mã hoặc họ tên của nông dân, gõ lại để xác nhận (so khớp không phân biệt hoa thường).</summary>
    [Required]
    [StringLength(200)]
    public string ConfirmFarmerCode { get; set; } = null!;

    /// <summary>Lý do ẩn danh hoá (ghi vào nhật ký DataSubjectRequest).</summary>
    [Required]
    [StringLength(500)]
    public string Reason { get; set; } = null!;
}

/// <summary>Một nhóm dữ liệu trong tệp export. Truncated = true khi nhóm có nhiều hơn giới hạn dòng.</summary>
public class DataSubjectExportGroup
{
    public List<object> Items { get; set; } = new();
    public bool Truncated { get; set; }
    /// <summary>Tổng số dòng thật của nhóm (chỉ điền cho nhóm cần đếm, vd nhật ký truy cập link). Null nếu không đếm.</summary>
    public int? TotalCount { get; set; }
}

public class DataSubjectExportDto
{
    public DateTime ExportedAt { get; set; }
    public int MaxRowsPerGroup { get; set; }
    public object Farmer { get; set; } = null!;
    public DataSubjectExportGroup Gardens { get; set; } = new();
    public DataSubjectExportGroup Consents { get; set; } = new();
    public DataSubjectExportGroup PurchaseOrders { get; set; } = new();
    public DataSubjectExportGroup WeighingTickets { get; set; } = new();
    public DataSubjectExportGroup Advances { get; set; } = new();
    public DataSubjectExportGroup Payments { get; set; } = new();
    public DataSubjectExportGroup DebtLedger { get; set; } = new();
    public DataSubjectExportGroup BankAccounts { get; set; } = new();
    public DataSubjectExportGroup Disputes { get; set; } = new();
    public DataSubjectExportGroup PriceCommitments { get; set; } = new();
    public DataSubjectExportGroup HarvestForecasts { get; set; } = new();
    public DataSubjectExportGroup CreditStatementIssues { get; set; } = new();
    public DataSubjectExportGroup FarmingDiary { get; set; } = new();
    public DataSubjectExportGroup AccessLinks { get; set; } = new();
    public DataSubjectExportGroup LinkAccessLogs { get; set; } = new();
    public DataSubjectExportGroup Messages { get; set; } = new();
}

public interface IDataSubjectAppService : IApplicationService
{
    /// <summary>JSON toàn bộ dữ liệu của một nông dân (có SĐT đầy đủ). Ghi 1 dòng DataSubjectRequest, không lưu nội dung.</summary>
    Task<IRemoteStreamContent> ExportAsync(Guid farmerId);

    /// <summary>Ẩn danh hoá thật: ghi đè PII, rút consent, thu hồi link, xoá nhật ký canh tác. Giữ nguyên sổ nợ, phiếu, đơn, thanh toán.</summary>
    Task AnonymizeAsync(Guid farmerId, AnonymizeFarmerInput input);
}
