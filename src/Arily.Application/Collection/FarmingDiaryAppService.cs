using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Arily.Collection.FarmingDiaries;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.FarmingDiary.Default)]
public class FarmingDiaryAppService : ArilyAppService, IFarmingDiaryAppService
{
    public const int MaxExportRows = 5000;
    public const int MaxRangeDays = 366;

    private readonly IRepository<FarmingDiaryEntry, Guid> _repository;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _attachmentRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;

    public FarmingDiaryAppService(
        IRepository<FarmingDiaryEntry, Guid> repository,
        IRepository<FarmingDiaryAttachment, Guid> attachmentRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        IRepository<Farmer, Guid> farmerRepository)
    {
        _repository = repository;
        _attachmentRepository = attachmentRepository;
        _gardenRepository = gardenRepository;
        _farmerRepository = farmerRepository;
    }

    public async Task<PagedResultDto<FarmingDiaryEntryDto>> GetListAsync(GetFarmingDiaryListInput input)
    {
        EnsureRange(input.From, input.To);
        var query = (await _repository.GetQueryableAsync())
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value)
            .WhereIf(input.GardenId.HasValue, x => x.GardenId == input.GardenId!.Value)
            .WhereIf(input.From.HasValue, x => x.PerformedOn >= input.From!.Value)
            .WhereIf(input.To.HasValue, x => x.PerformedOn <= input.To!.Value);

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.PerformedOn).ThenByDescending(x => x.CreationTime)
                .Skip(input.SkipCount).Take(Math.Min(input.MaxResultCount, 100)));

        return new PagedResultDto<FarmingDiaryEntryDto>(total, await ToDtosAsync(items));
    }

    [Authorize(ArilyPermissions.FarmingDiary.Export)]
    public async Task<IRemoteStreamContent> ExportGrowingAreaRecordCsvAsync(ExportGrowingAreaRecordInput input)
    {
        await EnsureCanExportAsync();
        EnsureRange(input.From, input.To);

        var gardens = (await _gardenRepository.GetQueryableAsync()).Where(x => x.Id == input.GardenId);
        var garden = await AsyncExecuter.FirstOrDefaultAsync(gardens)
            ?? throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryNotFound);
        var farmers = (await _farmerRepository.GetQueryableAsync()).Where(x => x.Id == garden.FarmerId);
        var farmer = await AsyncExecuter.FirstOrDefaultAsync(farmers);

        var query = (await _repository.GetQueryableAsync())
            .Where(x => x.GardenId == garden.Id)
            .WhereIf(input.From.HasValue, x => x.PerformedOn >= input.From!.Value)
            .WhereIf(input.To.HasValue, x => x.PerformedOn <= input.To!.Value);
        var entries = await AsyncExecuter.ToListAsync(
            query.OrderBy(x => x.PerformedOn).ThenBy(x => x.CreationTime).Take(MaxExportRows));
        var dtos = await ToDtosAsync(entries);

        // Không đưa số điện thoại và toạ độ vào tệp.
        var sb = new StringBuilder();
        sb.Append("Mã nông dân,Nông dân,Vườn,Mã vùng trồng,Diện tích (ha),Ngày làm,Việc đã làm,Thuốc/phân,Liều lượng,Ghi chú,Nguồn,Số ảnh,Số ghi âm\r\n");
        foreach (var e in dtos)
        {
            sb.Append(string.Join(',', new[]
            {
                CsvSafe.Cell(farmer?.Code),
                CsvSafe.Cell(farmer?.FullName),
                CsvSafe.Cell(garden.GardenName),
                CsvSafe.Cell(garden.GrowingAreaCode),
                CsvSafe.Cell((garden.BoundaryAreaHectare ?? garden.AreaHectare)?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                CsvSafe.Cell(e.PerformedOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
                CsvSafe.Cell(e.EventType.ToString()),
                CsvSafe.Cell(e.InputName),
                CsvSafe.Cell(e.Dosage),
                CsvSafe.Cell(e.Note),
                CsvSafe.Cell(e.Source.ToString()),
                e.Attachments.Count(a => a.Kind == FarmingDiaryAttachmentKind.Photo).ToString(),
                e.Attachments.Count(a => a.Kind == FarmingDiaryAttachmentKind.Voice).ToString()
            })).Append("\r\n");
        }

        Logger.LogInformation("ExportGrowingAreaRecord: gardenId={GardenId} rows={Rows}", garden.Id, dtos.Count);
        return CsvSafe.ToFile(sb, $"nhat-ky-canh-tac-{garden.Id:N}.csv");
    }

    private static void EnsureRange(DateOnly? from, DateOnly? to)
    {
        if (from.HasValue && to.HasValue && (to < from || to.Value.DayNumber - from.Value.DayNumber > MaxRangeDays))
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryRangeInvalid);
    }

    private async Task<List<FarmingDiaryEntryDto>> ToDtosAsync(List<FarmingDiaryEntry> items)
    {
        var ids = items.Select(x => x.Id).ToList();
        var attachments = ids.Count == 0
            ? new List<FarmingDiaryAttachment>()
            : await AsyncExecuter.ToListAsync((await _attachmentRepository.GetQueryableAsync()).Where(a => ids.Contains(a.EntryId)));
        var byEntry = attachments.GroupBy(a => a.EntryId).ToDictionary(g => g.Key, g => g.ToList());

        return items.Select(e => new FarmingDiaryEntryDto
        {
            Id = e.Id,
            FarmerId = e.FarmerId,
            GardenId = e.GardenId,
            EventType = e.EventType,
            PerformedOn = e.PerformedOn,
            Note = e.Note,
            InputName = e.InputName,
            Dosage = e.Dosage,
            Source = e.Source,
            CreationTime = e.CreationTime,
            Attachments = (byEntry.TryGetValue(e.Id, out var list) ? list : new List<FarmingDiaryAttachment>())
                .Select(a => new FarmingDiaryAttachmentDto { Id = a.Id, Kind = a.Kind, ContentType = a.ContentType, SizeBytes = a.SizeBytes })
                .ToList()
        }).ToList();
    }
}
