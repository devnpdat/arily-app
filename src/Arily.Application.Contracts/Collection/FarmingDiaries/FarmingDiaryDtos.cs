using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Arily.Collection.FarmingDiaries;

public class FarmingDiaryAttachmentDto
{
    public Guid Id { get; set; }
    public FarmingDiaryAttachmentKind Kind { get; set; }
    public string ContentType { get; set; } = null!;
    public long SizeBytes { get; set; }
}

public class FarmingDiaryEntryDto
{
    public Guid Id { get; set; }
    public Guid FarmerId { get; set; }
    public Guid? GardenId { get; set; }
    public FarmingDiaryEventType EventType { get; set; }
    public DateOnly PerformedOn { get; set; }
    public string? Note { get; set; }
    public string? InputName { get; set; }
    public string? Dosage { get; set; }
    public FarmingDiarySource Source { get; set; }
    public DateTime CreationTime { get; set; }
    public List<FarmingDiaryAttachmentDto> Attachments { get; set; } = new();
}

public class GetFarmingDiaryListInput : PagedAndSortedResultRequestDto
{
    public Guid? FarmerId { get; set; }
    public Guid? GardenId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public class ExportGrowingAreaRecordInput
{
    public Guid GardenId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public interface IFarmingDiaryAppService : IApplicationService
{
    Task<PagedResultDto<FarmingDiaryEntryDto>> GetListAsync(GetFarmingDiaryListInput input);

    /// <summary>CSV sổ nhật ký theo vườn (BOM UTF-8). Không có số điện thoại.</summary>
    Task<IRemoteStreamContent> ExportGrowingAreaRecordCsvAsync(ExportGrowingAreaRecordInput input);
}
