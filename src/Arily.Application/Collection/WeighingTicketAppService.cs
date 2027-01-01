using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection.Receipts;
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
    /// <summary>Cân bì tối đa một phiếu (kg), sau quy đổi.</summary>
    private const decimal MaxGrossWeightKg = 100_000m;

    private readonly IRepository<WeighingTicket, Guid> _weighingTicketRepository;
    private readonly IRepository<PurchaseOrder, Guid> _purchaseOrderRepository;

    private readonly IRepository<ProductQualityRule, Guid> _ruleRepository;
    private readonly FarmerDebtLedgerManager _debtLedgerManager;
    private readonly Arily.Notifications.NotificationOutboxEnqueuer _notificationEnqueuer;
    private readonly IRepository<Arily.Scales.Scale, Guid> _scaleRepository;
    private readonly IRepository<Arily.Crm.Farmer, Guid> _farmerRepository;
    private readonly IRepository<Arily.Catalog.Product, Guid> _productRepository;
    private readonly Volo.Abp.MultiTenancy.ITenantStore _tenantStore;
    private readonly Arily.Plans.PlanLimitChecker _planLimitChecker;

    public WeighingTicketAppService(
        IRepository<WeighingTicket, Guid> weighingTicketRepository,
        IRepository<PurchaseOrder, Guid> purchaseOrderRepository,
        IRepository<ProductQualityRule, Guid> ruleRepository,
        FarmerDebtLedgerManager debtLedgerManager,
        Arily.Notifications.NotificationOutboxEnqueuer notificationEnqueuer,
        IRepository<Arily.Scales.Scale, Guid> scaleRepository,
        IRepository<Arily.Crm.Farmer, Guid> farmerRepository,
        IRepository<Arily.Catalog.Product, Guid> productRepository,
        Volo.Abp.MultiTenancy.ITenantStore tenantStore,
        Arily.Plans.PlanLimitChecker planLimitChecker)
    {
        _planLimitChecker = planLimitChecker;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _tenantStore = tenantStore;
        _scaleRepository = scaleRepository;
        _notificationEnqueuer = notificationEnqueuer;
        _ruleRepository = ruleRepository;
        _debtLedgerManager = debtLedgerManager;
        _weighingTicketRepository = weighingTicketRepository;
        _purchaseOrderRepository = purchaseOrderRepository;
    }

    public async Task<WeighingTicketDto> GetAsync(Guid id)
    {
        var ticket = await _weighingTicketRepository.GetAsync(id);
        return ToDto(ticket);
    }

    /// <summary>
    /// Map phiếu sang DTO và tính cờ cảnh báo kiểm định: so ngày hết hạn đã chụp trên phiếu
    /// với ngày cân theo giờ Việt Nam (WeighedAt là UTC).
    /// </summary>
    private WeighingTicketDto ToDto(WeighingTicket ticket)
    {
        var dto = ObjectMapper.Map<WeighingTicket, WeighingTicketDto>(ticket);
        var weighedDateVn = Arily.Scales.Scale.ToVietnamDate(DateTime.SpecifyKind(ticket.WeighedAt, DateTimeKind.Utc));
        dto.ScaleVerificationExpired =
            Arily.Scales.Scale.GetVerificationStatus(ticket.ScaleVerificationExpiresAt, weighedDateVn)
            == ScaleVerificationStatus.Expired;
        dto.NetWeightDisplay = WeightUnitConverter.Format(ticket.NetWeightKg, ticket.InputUnit);
        dto.PayableWeightDisplay = WeightUnitConverter.Format(ticket.PayableWeightKg, ticket.InputUnit);
        return dto;
    }

    public async Task<WeighingTicketReceiptDto> GetReceiptAsync(Guid id, int paperMm, ReceiptCharset charset)
    {
        if (paperMm != 58 && paperMm != 80)
            throw new UserFriendlyException("Khổ giấy chỉ hỗ trợ 58 hoặc 80 mm.");
        if (!Enum.IsDefined(charset))
            throw new UserFriendlyException("Bộ chữ không hợp lệ.");

        var ticket = await _weighingTicketRepository.GetAsync(id);
        var order = await _purchaseOrderRepository.FindAsync(ticket.PurchaseOrderId);

        string? farmerName = null, farmerPhone = null, productName = null, traderName = null;
        if (order != null)
        {
            var farmer = await _farmerRepository.FindAsync(order.FarmerId);
            farmerName = farmer?.FullName;
            farmerPhone = farmer?.PhoneNumber;
            var product = await _productRepository.FindAsync(order.ProductId);
            productName = product?.Name;
        }

        if (CurrentTenant.Id.HasValue)
            traderName = (await _tenantStore.FindAsync(CurrentTenant.Id.Value))?.Name;

        var data = new WeighingTicketReceiptData
        {
            TraderName = traderName,
            TicketNo = ticket.TicketNo,
            WeighedAtUtc = ticket.WeighedAt,
            FarmerName = farmerName,
            FarmerPhone = farmerPhone,
            ProductName = productName,
            InputUnit = ticket.InputUnit,
            GrossWeightKg = ticket.GrossWeightKg,
            TareWeightKg = ticket.TareWeightKg,
            NetWeightKg = ticket.NetWeightKg,
            ImpurityPercent = ticket.ImpurityPercent,
            ImpurityKg = ticket.ImpurityKg,
            MoisturePercent = ticket.MoisturePercent,
            MoistureKg = ticket.MoistureKg,
            PayableWeightKg = ticket.PayableWeightKg,
            UnitPriceVnd = order?.UnitPrice,
            ScaleCode = ticket.ScaleCode,
            ScaleVerificationExpiresAt = ticket.ScaleVerificationExpiresAt
        };

        var lines = WeighingTicketReceiptBuilder.Build(data, paperMm);
        var bytes = EscPosEncoder.Encode(lines, charset);
        return new WeighingTicketReceiptDto
        {
            Lines = lines.Select(x => x.Text).ToArray(),
            EscPosBase64 = Convert.ToBase64String(bytes)
        };
    }

    public async Task<ListResultDto<WeighingTicketDto>> GetListAsync(Guid purchaseOrderId)
    {
        var query = await _weighingTicketRepository.GetQueryableAsync();

        var tickets = await AsyncExecuter.ToListAsync(query
            .Where(x => x.PurchaseOrderId == purchaseOrderId)
            .OrderByDescending(x => x.WeighedAt));

        return new ListResultDto<WeighingTicketDto>(tickets.Select(ToDto).ToList());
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
                return ToDto(existing);
        }

        PurchaseOrderGuard.EnsureOpenForDocuments(order);

        // Giới hạn gói cước (W-15): sau bước idempotency để request gửi lại của phiếu đã có không bị chặn; host được miễn.
        await _planLimitChecker.EnsureCanCreateTicketAsync();

        // Quy đổi sang kg TRƯỚC khi tạo entity; từ đây trở xuống mọi thứ dùng kg.
        // Gross ≤ 0, Tare < 0, Tare ≥ Gross do WeighingTicket.SetWeights kiểm tra (mã lỗi sẵn có).
        if (!Enum.IsDefined(input.InputUnit))
            throw new UserFriendlyException("Đơn vị khối lượng không hợp lệ.");
        var grossKg = WeightUnitConverter.ToKg(input.GrossWeightKg, input.InputUnit);
        var tareKg = WeightUnitConverter.ToKg(input.TareWeightKg, input.InputUnit);
        if (grossKg > MaxGrossWeightKg)
            throw new BusinessException(ArilyDomainErrorCodes.WeighingGrossTooLarge);

        var ticket = new WeighingTicket(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.PurchaseOrderId,
            input.TicketNo,
            grossKg,
            tareKg,
            input.WeighedAt,
            input.InputUnit
        );

        ticket.Note = input.Note;
        ticket.ClientRequestId = string.IsNullOrWhiteSpace(input.ClientRequestId) ? null : input.ClientRequestId;

        // Cân (tuỳ chọn): phải tồn tại cùng tenant (filter tenant tự áp), đang hoạt động, Gross ≤ mức cân tối đa.
        // Hết hạn kiểm định chỉ cảnh báo qua cờ trên DTO, không chặn.
        if (input.ScaleId.HasValue)
        {
            var scaleQuery = await _scaleRepository.GetQueryableAsync();
            var scale = await AsyncExecuter.FirstOrDefaultAsync(scaleQuery.Where(x => x.Id == input.ScaleId.Value));
            if (scale == null)
                throw new BusinessException(ArilyDomainErrorCodes.ScaleNotFound);
            ticket.AssignScale(scale);
        }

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
                $"Phiếu cân {ticket.TicketNo}",
                ticket.Id);
        }

        return ToDto(ticket);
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
