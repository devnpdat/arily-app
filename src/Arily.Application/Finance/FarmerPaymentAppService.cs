using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Enums;
using Arily.Finance.FarmerPayments;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

[RemoteService(IsEnabled = false)]
public class FarmerPaymentAppService : ArilyAppService, IFarmerPaymentAppService
{
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly IConfiguration _configuration;

    public FarmerPaymentAppService(
        IRepository<FarmerPayment, Guid> paymentRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        IConfiguration configuration)
    {
        _configuration = configuration;
        _orderRepository = orderRepository;
        _paymentRepository = paymentRepository;
        _farmerRepository = farmerRepository;
        _debtLedgerManager = debtLedgerManager;
    }

    public async Task<FarmerPaymentDto> GetAsync(Guid id)
    {
        var payment = await _paymentRepository.GetAsync(id);
        return ObjectMapper.Map<FarmerPayment, FarmerPaymentDto>(payment);
    }

    public async Task<PagedResultDto<FarmerPaymentDto>> GetListAsync(GetFarmerPaymentListInput input)
    {
        var query = (await _paymentRepository.GetQueryableAsync())
            .WhereIf(input.FarmerId.HasValue, x => x.FarmerId == input.FarmerId!.Value);

        var totalCount = await AsyncExecuter.CountAsync(query);

        var items = await AsyncExecuter.ToListAsync(
            query
                .OrderByDescending(x => x.PaidAt)
                .ThenByDescending(x => x.Id)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        return new PagedResultDto<FarmerPaymentDto>(
            totalCount,
            ObjectMapper.Map<List<FarmerPayment>, List<FarmerPaymentDto>>(items));
    }

    public async Task<FarmerPaymentDto> CreateAsync(CreateFarmerPaymentDto input)
    {
        var farmer = await _farmerRepository.FindAsync(input.FarmerId);
        if (farmer == null)
            throw new UserFriendlyException("Không tìm thấy nông dân.");

        if (input.PurchaseOrderId.HasValue)
        {
            var orderFarmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_orderRepository, AsyncExecuter, input.PurchaseOrderId.Value);
            if (orderFarmerId == null)
                throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentOrderNotFound);
            if (orderFarmerId.Value != input.FarmerId)
                throw new BusinessException(ArilyDomainErrorCodes.FarmerPaymentOrderFarmerMismatch);
        }

        // Khoá nông dân (giữ tới sau commit) TRƯỚC khi đọc đơn và kiểm tra idempotency để request đến cùng lúc thấy bản ghi của nhau.
        await _debtLedgerManager.AcquireFarmerLockAsync(input.FarmerId);

        PurchaseOrder? linkedOrder = null;
        if (input.PurchaseOrderId.HasValue)
        {
            linkedOrder = await _orderRepository.GetAsync(input.PurchaseOrderId.Value);
        }

        if (!string.IsNullOrWhiteSpace(input.ClientRequestId))
        {
            var query = await _paymentRepository.GetQueryableAsync();
            var existing = await AsyncExecuter.FirstOrDefaultAsync(
                query.Where(x => x.ClientRequestId == input.ClientRequestId));
            if (existing != null)
                return ObjectMapper.Map<FarmerPayment, FarmerPaymentDto>(existing);
        }

        // Đơn Completed vẫn cho trả nốt nợ; đơn Cancelled thì chặn.
        if (linkedOrder != null && linkedOrder.Status == PurchaseOrderStatus.Cancelled)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments)
                .WithData("Status", linkedOrder.Status);

        var payment = new FarmerPayment(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.FarmerId,
            input.PurchaseOrderId,
            input.Amount,
            input.PaymentMethod,
            input.PaidAt,
            input.BankReference,
            input.Note);

        payment.ClientRequestId = string.IsNullOrWhiteSpace(input.ClientRequestId) ? null : input.ClientRequestId;

        // Cảnh báo tiền mặt vượt ngưỡng (không chặn). Tính trước khi insert nên tổng trong ngày chưa gồm khoản này.
        var cashOver = false;
        var threshold = CashPaymentWarning.ReadThreshold(_configuration);
        if (threshold > 0 && payment.PaymentMethod == PaymentMethod.Cash)
        {
            var (dayStart, dayEnd) = CashPaymentWarning.VietnamDayRangeUtc(payment.PaidAt);
            var sameDay = (await _paymentRepository.GetQueryableAsync())
                .Where(x => x.TenantId == CurrentTenant.Id && x.FarmerId == payment.FarmerId
                            && x.PaymentMethod == PaymentMethod.Cash
                            && x.PaidAt >= dayStart && x.PaidAt < dayEnd)
                .Select(x => (decimal?)x.Amount);
            var before = await AsyncExecuter.SumAsync(sameDay) ?? 0m;
            cashOver = CashPaymentWarning.IsOverThreshold(payment.PaymentMethod, payment.Amount, before, threshold);
        }

        await _paymentRepository.InsertAsync(payment);

        await _debtLedgerManager.PostAsync(
            payment.FarmerId,
            FarmerDebtLedgerType.Payment,
            payment.Amount,
            payment.PurchaseOrderId,
            $"PAY-{payment.Id:N}",
            payment.PaidAt,
            $"Thanh toán ({payment.PaymentMethod})");

        var dto = ObjectMapper.Map<FarmerPayment, FarmerPaymentDto>(payment);
        dto.CashOverNonCashThreshold = cashOver;
        return dto;
    }

    public async Task DeleteAsync(Guid id)
    {
        var paymentQuery = await _paymentRepository.GetQueryableAsync();
        var info = await AsyncExecuter.FirstOrDefaultAsync(
            paymentQuery.Where(x => x.Id == id).Select(x => new { x.FarmerId }));
        if (info == null)
            throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(FarmerPayment), id);

        // Khoá nông dân TRƯỚC khi đọc để kiểm tra khoá chứng từ không chạy chen với Complete/Cancel.
        await _debtLedgerManager.AcquireFarmerLockAsync(info.FarmerId);

        var payment = await _paymentRepository.GetAsync(id);

        if (payment.PurchaseOrderId.HasValue)
        {
            var order = await _orderRepository.FindAsync(payment.PurchaseOrderId.Value);
            if (order != null)
                PurchaseOrderGuard.EnsureNotLocked(order);
        }

        await _paymentRepository.DeleteAsync(payment);

        await _debtLedgerManager.ReverseAsync(
            payment.FarmerId,
            FarmerDebtLedgerType.Payment,
            $"PAY-{payment.Id:N}",
            "Xoá phiếu thanh toán");
    }
}
