using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.PurchaseAdvances;
using Arily.Enums;
using Arily.Finance;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class PurchaseAdvanceAppService : ArilyAppService, IPurchaseAdvanceAppService
{
    private readonly IRepository<PurchaseAdvance, Guid> _purchaseAdvanceRepository;
    private readonly IRepository<PurchaseOrder, Guid> _purchaseOrderRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly IConfiguration _configuration;

    public PurchaseAdvanceAppService(
        IRepository<PurchaseAdvance, Guid> purchaseAdvanceRepository,
        IRepository<PurchaseOrder, Guid> purchaseOrderRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        IConfiguration configuration)
    {
        _configuration = configuration;
        _debtLedgerManager = debtLedgerManager;
        _purchaseAdvanceRepository = purchaseAdvanceRepository;
        _purchaseOrderRepository = purchaseOrderRepository;
    }

    public async Task<PurchaseAdvanceDto> GetAsync(Guid id)
    {
        var advance = await _purchaseAdvanceRepository.GetAsync(id);
        return await MapWithCashFlagAsync(advance);
    }

    public async Task<ListResultDto<PurchaseAdvanceDto>> GetListAsync(Guid purchaseOrderId)
    {
        var query = await _purchaseAdvanceRepository.GetQueryableAsync();

        var advances = query
            .Where(x => x.PurchaseOrderId == purchaseOrderId)
            .OrderByDescending(x => x.AdvancedAt)
            .ToList();

        return new ListResultDto<PurchaseAdvanceDto>(
            ObjectMapper.Map<List<PurchaseAdvance>, List<PurchaseAdvanceDto>>(advances)
        );
    }

    public async Task<PurchaseAdvanceDto> CreateAsync(CreatePurchaseAdvanceDto input)
    {
        var orderFarmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_purchaseOrderRepository, AsyncExecuter, input.PurchaseOrderId);
        if (orderFarmerId == null)
            throw new UserFriendlyException("Không tìm thấy đơn mua hàng.");

        // Kiểm tra TRƯỚC khi lấy khoá: sổ nợ ghi theo FarmerId của phiếu nên phải khớp nông dân của đơn.
        if (orderFarmerId.Value != input.FarmerId)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseAdvanceOrderFarmerMismatch);

        // Khoá nông dân của đơn (cùng khoá với Confirm/Complete/Cancel) TRƯỚC khi đọc đơn và kiểm tra idempotency.
        await _debtLedgerManager.AcquireFarmerLockAsync(orderFarmerId.Value);

        var order = await _purchaseOrderRepository.GetAsync(input.PurchaseOrderId);

        if (!string.IsNullOrWhiteSpace(input.ClientRequestId))
        {
            var query = await _purchaseAdvanceRepository.GetQueryableAsync();
            var existing = await AsyncExecuter.FirstOrDefaultAsync(
                query.Where(x => x.ClientRequestId == input.ClientRequestId));
            if (existing != null)
                return await MapWithCashFlagAsync(existing);
        }

        PurchaseOrderGuard.EnsureOpenForDocuments(order);

        var advance = new PurchaseAdvance(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.PurchaseOrderId,
            input.FarmerId,
            input.Amount,
            input.PaymentMethod,
            input.AdvancedAt
        );

        advance.Note = input.Note;
        advance.ClientRequestId = string.IsNullOrWhiteSpace(input.ClientRequestId) ? null : input.ClientRequestId;

        // Cảnh báo tiền mặt vượt ngưỡng (không chặn). Tính trước khi insert nên tổng trong ngày chưa gồm khoản này.
        var cashOver = await IsCashOverAsync(advance, persisted: false);

        await _purchaseAdvanceRepository.InsertAsync(advance);

        await _debtLedgerManager.PostAsync(
            advance.FarmerId,
            FarmerDebtLedgerType.Advance,
            advance.Amount,
            advance.PurchaseOrderId,
            $"ADV-{advance.Id:N}",
            advance.AdvancedAt,
            $"Tạm ứng ({advance.PaymentMethod})");

        var dto = ObjectMapper.Map<PurchaseAdvance, PurchaseAdvanceDto>(advance);
        dto.CashOverNonCashThreshold = cashOver;
        return dto;
    }

    public async Task DeleteAsync(Guid id)
    {
        var advanceQuery = await _purchaseAdvanceRepository.GetQueryableAsync();
        var orderId = await AsyncExecuter.FirstOrDefaultAsync(
            advanceQuery.Where(x => x.Id == id).Select(x => (Guid?)x.PurchaseOrderId));
        if (orderId == null)
            throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(PurchaseAdvance), id);

        // Khoá nông dân TRƯỚC khi đọc để kiểm tra khoá chứng từ không chạy chen với Complete/Cancel.
        var orderFarmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_purchaseOrderRepository, AsyncExecuter, orderId.Value);
        if (orderFarmerId != null)
            await _debtLedgerManager.AcquireFarmerLockAsync(orderFarmerId.Value);

        var advance = await _purchaseAdvanceRepository.GetAsync(id);
        await _debtLedgerManager.AcquireFarmerLockAsync(advance.FarmerId);

        var order = await _purchaseOrderRepository.FindAsync(advance.PurchaseOrderId);
        if (order != null)
            PurchaseOrderGuard.EnsureNotLocked(order);

        await _purchaseAdvanceRepository.DeleteAsync(advance);

        await _debtLedgerManager.ReverseAsync(
            advance.FarmerId,
            FarmerDebtLedgerType.Advance,
            $"ADV-{advance.Id:N}",
            "Xoá phiếu tạm ứng");
    }

    private async Task<PurchaseAdvanceDto> MapWithCashFlagAsync(PurchaseAdvance advance)
    {
        var dto = ObjectMapper.Map<PurchaseAdvance, PurchaseAdvanceDto>(advance);
        dto.CashOverNonCashThreshold = await IsCashOverAsync(advance, persisted: true);
        return dto;
    }

    /// <summary>
    /// Cờ tiền mặt vượt ngưỡng (NĐ 320). Khoản đã lưu (đọc lại / gửi lặp) chỉ cộng các khoản Cash cùng nông dân,
    /// cùng ngày VN được tạo TRƯỚC nó, để kết quả giống lần tạo đầu tiên.
    /// </summary>
    private async Task<bool> IsCashOverAsync(PurchaseAdvance advance, bool persisted)
    {
        var threshold = CashPaymentWarning.ReadThreshold(_configuration);
        if (threshold <= 0 || advance.PaymentMethod != PaymentMethod.Cash)
            return false;

        var (dayStart, dayEnd) = CashPaymentWarning.VietnamDayRangeUtc(advance.AdvancedAt);
        var query = (await _purchaseAdvanceRepository.GetQueryableAsync())
            .Where(x => x.TenantId == advance.TenantId && x.FarmerId == advance.FarmerId
                        && x.PaymentMethod == PaymentMethod.Cash
                        && x.AdvancedAt >= dayStart && x.AdvancedAt < dayEnd);
        if (persisted)
        {
            var id = advance.Id;
            var createdAt = advance.CreationTime;
            query = query.Where(x => x.Id != id && x.CreationTime < createdAt);
        }

        var before = await AsyncExecuter.SumAsync(query.Select(x => (decimal?)x.Amount)) ?? 0m;
        return CashPaymentWarning.IsOverThreshold(advance.PaymentMethod, advance.Amount, before, threshold);
    }
}
