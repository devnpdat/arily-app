using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance;
using Arily.PriceBoard;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Arily.Collection;

/// <summary>Tệp upload đã đọc vào bộ nhớ (đã giới hạn kích thước ở tầng đọc). Tên tệp gốc không được giữ lại.</summary>
public sealed record FarmingDiaryUpload(FarmingDiaryAttachmentKind Kind, byte[] Content);

/// <summary>P3-05: tạo dòng nhật ký canh tác (kiểm tra nông dân/vườn, giới hạn 30 dòng/ngày, kiểm tra tệp theo magic bytes).</summary>
public class FarmingDiaryManager : DomainService
{
    private readonly IRepository<FarmingDiaryEntry, Guid> _repository;
    private readonly IRepository<FarmingDiaryAttachment, Guid> _attachmentRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<FarmerGarden, Guid> _gardenRepository;
    private readonly FarmerDebtLedgerManager _ledgerManager;
    private readonly IFarmerMediaStore _mediaStore;

    public FarmingDiaryManager(
        IRepository<FarmingDiaryEntry, Guid> repository,
        IRepository<FarmingDiaryAttachment, Guid> attachmentRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<FarmerGarden, Guid> gardenRepository,
        FarmerDebtLedgerManager ledgerManager,
        IFarmerMediaStore mediaStore)
    {
        _repository = repository;
        _attachmentRepository = attachmentRepository;
        _farmerRepository = farmerRepository;
        _gardenRepository = gardenRepository;
        _ledgerManager = ledgerManager;
        _mediaStore = mediaStore;
    }

    public DateOnly TodayVn() => PriceBoardManager.ToVnDate(Clock.Now.ToUniversalTime());

    public async Task<FarmingDiaryEntry> CreateAsync(
        Guid farmerId,
        Guid? gardenId,
        FarmingDiaryEventType eventType,
        DateOnly performedOn,
        string? note,
        string? inputName,
        string? dosage,
        FarmingDiarySource source,
        string? reportedIpHash,
        IReadOnlyList<FarmingDiaryUpload> uploads)
    {
        // Khoá nông dân trước khi đếm để giới hạn 30 dòng/ngày không bị vượt khi gửi đồng thời.
        await _ledgerManager.AcquireFarmerLockAsync(farmerId);

        var farmers = await _farmerRepository.GetQueryableAsync();
        if (!await AsyncExecuter.AnyAsync(farmers.Where(x => x.Id == farmerId)))
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFarmerNotFound);

        if (gardenId.HasValue)
        {
            var gardens = (await _gardenRepository.GetQueryableAsync())
                .Where(x => x.Id == gardenId.Value && x.FarmerId == farmerId);
            if (!await AsyncExecuter.AnyAsync(gardens))
                throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryGardenMismatch);
        }

        var today = TodayVn();
        var entry = new FarmingDiaryEntry(
            GuidGenerator.Create(), CurrentTenant.Id, farmerId, gardenId, eventType, performedOn,
            note, inputName, dosage, source, reportedIpHash, today);

        var checkedUploads = Validate(uploads);

        var (dayStart, dayEnd) = VnDayRangeUtc(Clock.Now);
        var entries = await _repository.GetQueryableAsync();
        var todayCount = await AsyncExecuter.CountAsync(
            entries.Where(x => x.FarmerId == farmerId && x.CreationTime >= dayStart && x.CreationTime < dayEnd));
        if (todayCount >= FarmingDiaryEntry.MaxEntriesPerFarmerPerDay)
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryTooManyPerDay);

        var savedKeys = new List<string>();
        try
        {
            await _repository.InsertAsync(entry, autoSave: true);
            foreach (var (upload, contentType) in checkedUploads)
            {
                string key;
                using (var stream = new System.IO.MemoryStream(upload.Content, writable: false))
                    key = await _mediaStore.SaveAsync(stream);
                savedKeys.Add(key);

                var attachment = new FarmingDiaryAttachment(
                    GuidGenerator.Create(), CurrentTenant.Id, entry.Id, farmerId, upload.Kind, key,
                    contentType, upload.Content.LongLength,
                    Convert.ToHexString(SHA256.HashData(upload.Content)).ToLowerInvariant());
                await _attachmentRepository.InsertAsync(attachment, autoSave: true);
            }
        }
        catch
        {
            foreach (var key in savedKeys)
            {
                try { await _mediaStore.DeleteAsync(key); } catch { /* dọn tệp mồ côi là cố gắng tối đa */ }
            }
            throw;
        }

        return entry;
    }

    private static List<(FarmingDiaryUpload Upload, string ContentType)> Validate(IReadOnlyList<FarmingDiaryUpload> uploads)
    {
        var result = new List<(FarmingDiaryUpload, string)>();
        if (uploads.Count(x => x.Kind == FarmingDiaryAttachmentKind.Photo) > FarmingDiaryFileInspector.MaxPhotosPerEntry
            || uploads.Count(x => x.Kind == FarmingDiaryAttachmentKind.Voice) > FarmingDiaryFileInspector.MaxVoicePerEntry)
            throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryTooManyFiles);

        foreach (var u in uploads)
        {
            if (!Enum.IsDefined(u.Kind) || u.Content.Length == 0)
                throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFileInvalid);
            if (u.Content.LongLength > FarmingDiaryFileInspector.MaxBytes(u.Kind))
                throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFileTooLarge);
            var contentType = FarmingDiaryFileInspector.Detect(u.Kind, u.Content.AsSpan(0, Math.Min(u.Content.Length, FarmingDiaryFileInspector.HeaderLength)));
            if (contentType == null)
                throw new BusinessException(ArilyDomainErrorCodes.FarmingDiaryFileInvalid);
            result.Add((u, contentType));
        }
        return result;
    }

    /// <summary>[đầu, cuối) của ngày giờ VN chứa <paramref name="now"/>, tính bằng UTC.</summary>
    public static (DateTime Start, DateTime End) VnDayRangeUtc(DateTime now)
    {
        var utc = now.Kind == DateTimeKind.Local ? now.ToUniversalTime() : DateTime.SpecifyKind(now, DateTimeKind.Utc);
        var startUtc = DateTime.SpecifyKind(utc.AddHours(7).Date.AddHours(-7), DateTimeKind.Utc);
        return (startUtc, startUtc.AddDays(1));
    }
}
