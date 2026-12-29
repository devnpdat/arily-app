using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.WeighingTickets;
using Arily.Enums;
using Arily.Finance;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Arily.Collection;

[RemoteService(IsEnabled = false)]
public class WeighingTicketAppService : ArilyAppService, IWeighingTicketAppService
{
    private readonly IRepository<WeighingTicket, Guid> _weighingTicketRepository;
    private readonly IRepository<PurchaseOrder, Guid> _purchaseOrderRepository;

    private readonly IRepository<ProductQualityRule, Guid> _ruleRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly Arily.Notifications.NotificationOutboxEnqueuer _notificationEnqueuer;

    public WeighingTicketAppService(
        IRepository<WeighingTicket, Guid> weighingTicketRepository,
        IRepository<PurchaseOrder, Guid> purchaseOrderRepository,
        IRepository<ProductQualityRule, Guid> ruleRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        Arily.Notifications.NotificationOutboxEnqueuer notificationEnqueuer)
    {
        _notificationEnqueuer = notificationEnqueuer;
        _ruleRepository = ruleRepository;
        _debtLedgerManager = debtLedgerManager;
        _weighingTicketRepository = weighingTicketRepository;
        _purchaseOrderRepository = purchaseOrderRepository;
    }

    public async Task<WeighingTicketDto> GetAsync(Guid id)
    {
        var ticket = await _weighingTicketRepository.GetAsync(id);
        return ObjectMapper.Map<WeighingTicket, WeighingTicketDto>(ticket);
    }

    public async Task<ListResultDto<WeighingTicketDto>> GetListAsync(Guid purchaseOrderId)
    {
        var query = await _weighingTicketRepository.GetQueryableAsync();

        var tickets = query
            .Where(x => x.PurchaseOrderId == purchaseOrderId)
            .OrderByDescending(x => x.WeighedAt)
            .ToList();

        return new ListResultDto<WeighingTicketDto>(
            ObjectMapper.Map<List<WeighingTicket>, List<WeighingTicketDto>>(tickets)
        );
    }

    public async Task<WeighingTicketDto> CreateAsync(CreateWeighingTicketDto input)
    {
        var farmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_purchaseOrderRepository, AsyncExecuter, input.PurchaseOrderId);
        if (farmerId == null)
            throw new UserFriendlyException("Không tìm thấy đơn mua hàng.");

        // Khoá nông dân (giữ tới sau commit) TRƯỚC khi đọc đơn và kiểm tra idempotency:
        // request đến cùng lúc thấy bản ghi của nhau, và Status đọc ra không cũ hơn lúc có khoá.
        await _debtLedgerManager.AcquireFarmerLockAsync(farmerId.Value);

        var order = await _purchaseOrderRepository.GetAsync(input.PurchaseOrderId);

        if (!string.IsNullOrWhiteSpace(input.ClientRequestId))
        {
            var query = await _weighingTicketRepository.GetQueryableAsync();
            var existing = await AsyncExecuter.FirstOrDefaultAsync(
                query.Where(x => x.ClientRequestId == input.ClientRequestId));
            if (existing != null)
                return ObjectMapper.Map<WeighingTicket, WeighingTicketDto>(existing);
        }

        PurchaseOrderGuard.EnsureOpenForDocuments(order);

        var ticket = new WeighingTicket(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.PurchaseOrderId,
            input.TicketNo,
            input.GrossWeightKg,
            input.TareWeightKg,
            input.WeighedAt
        );

        ticket.Note = input.Note;
        ticket.ClientRequestId = string.IsNullOrWhiteSpace(input.ClientRequestId) ? null : input.ClientRequestId;

        // Trừ tạp chất/độ ẩm theo quy tắc của sản phẩm trong đơn. Không có quy tắc hoặc không bật: Payable = Net.
        var ruleQuery = await _ruleRepository.GetQueryableAsync();
        var rule = await AsyncExecuter.FirstOrDefaultAsync(ruleQuery.Where(x => x.ProductId == order.ProductId));
        ticket.ApplyQuality(input.ImpurityPercent, input.MoisturePercent, rule?.ToParameters(), input.ConfirmOverThreshold);

        await _weighingTicketRepository.InsertAsync(ticket);
        // Xếp thông báo vào outbox trong cùng UoW; không gọi mạng.
        await _notificationEnqueuer.EnqueueWeighingTicketAsync(ticket);

        // Ghi sổ công nợ: giá trị = PayableWeightKg (sau trừ tạp chất/ẩm) × đơn giá đơn mua, làm tròn VND một lần. Chưa có đơn giá thì bỏ qua.
        var value = VndMoney.Round(ticket.PayableWeightKg * order.UnitPrice);
        if (value > 0)
        {
            await _debtLedgerManager.PostAsync(
                order.FarmerId,
                FarmerDebtLedgerType.Purchase,
                value,
                order.Id,
                $"WT-{ticket.Id:N}",
                ticket.WeighedAt,
                $"Phiếu cân {ticket.TicketNo}");
        }

        return ObjectMapper.Map<WeighingTicket, WeighingTicketDto>(ticket);
    }

    public async Task DeleteAsync(Guid id)
    {
        var ticketQuery = await _weighingTicketRepository.GetQueryableAsync();
        var orderId = await AsyncExecuter.FirstOrDefaultAsync(
            ticketQuery.Where(x => x.Id == id).Select(x => (Guid?)x.PurchaseOrderId));
        if (orderId == null)
            throw new Volo.Abp.Domain.Entities.EntityNotFoundException(typeof(WeighingTicket), id);

        // Khoá nông dân TRƯỚC khi đọc phiếu/đơn để kiểm tra khoá chứng từ không chạy chen với Complete/Cancel.
        var farmerId = await PurchaseOrderGuard.FindFarmerIdAsync(_purchaseOrderRepository, AsyncExecuter, orderId.Value);
        if (farmerId != null)
            await _debtLedgerManager.AcquireFarmerLockAsync(farmerId.Value);

        var ticket = await _weighingTicketRepository.GetAsync(id);
        var order = await _purchaseOrderRepository.FindAsync(ticket.PurchaseOrderId);
        if (order != null)
            PurchaseOrderGuard.EnsureNotLocked(order);

        await _weighingTicketRepository.DeleteAsync(ticket);

        if (order != null)
        {
            await _debtLedgerManager.ReverseAsync(
                order.FarmerId,
                FarmerDebtLedgerType.Purchase,
                $"WT-{ticket.Id:N}",
                $"Xoá phiếu cân {ticket.TicketNo}");
        }
    }
}
