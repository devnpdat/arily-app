using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.ProductQualityRules;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Enums;
using Arily.Finance;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class QualityDeductionTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IProductQualityRuleAppService _ruleAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;
    private readonly ICurrentTenant _currentTenant;

    public QualityDeductionTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _ruleAppService = GetRequiredService<IProductQualityRuleAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Create_Ticket_Should_Store_Payable_And_Post_Ledger_On_Payable()
    {
        var productId = Guid.NewGuid();
        await _ruleAppService.CreateAsync(new CreateProductQualityRuleDto
        {
            ProductId = productId,
            UsesQualityDeduction = true,
            StandardMoisturePercent = 14m
        });
        var (farmerId, order) = await CreateOrderAsync(productId, "PO-QD-1", 7000);

        var ticket = await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-QD-1",
            GrossWeightKg = 1000,
            TareWeightKg = 0,
            ImpurityPercent = 2m,
            MoisturePercent = 18m,
            WeighedAt = DateTime.UtcNow
        });

        ticket.NetWeightKg.ShouldBe(1000m);
        ticket.ImpurityKg.ShouldBe(20.000m);
        ticket.MoistureKg.ShouldBe(45.581m);
        ticket.PayableWeightKg.ShouldBe(934.419m);
        ticket.StandardMoisturePercent.ShouldBe(14m);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(1);
        rows[0].Amount.ShouldBe(6_540_933m);
    }

    [Fact]
    public async Task Product_Without_Rule_Should_Pay_Net()
    {
        var (farmerId, order) = await CreateOrderAsync(Guid.NewGuid(), "PO-QD-2", 12_500);

        var ticket = await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-QD-2",
            GrossWeightKg = 100,
            TareWeightKg = 2,
            ImpurityPercent = 5m,
            MoisturePercent = 30m,
            WeighedAt = DateTime.UtcNow
        });

        ticket.PayableWeightKg.ShouldBe(98m);
        ticket.ImpurityKg.ShouldBe(0m);
        ticket.MoistureKg.ShouldBe(0m);
        (await GetRowsAsync(farmerId))[0].Amount.ShouldBe(1_225_000m);
    }

    [Fact]
    public async Task Over_Warning_Threshold_Should_Need_Confirm()
    {
        var productId = Guid.NewGuid();
        await _ruleAppService.CreateAsync(new CreateProductQualityRuleDto
        {
            ProductId = productId,
            UsesQualityDeduction = true,
            StandardMoisturePercent = 14m,
            WarnImpurityPercent = 5m
        });
        var (farmerId, order) = await CreateOrderAsync(productId, "PO-QD-3", 7000);

        var input = new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-QD-3",
            GrossWeightKg = 1000,
            TareWeightKg = 0,
            ImpurityPercent = 8m,
            WeighedAt = DateTime.UtcNow
        };

        var ex = await Should.ThrowAsync<BusinessException>(() => _ticketAppService.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityOverThresholdNeedsConfirm);
        (await GetRowsAsync(farmerId)).Count.ShouldBe(0);

        input.ConfirmOverThreshold = true;
        var ticket = await _ticketAppService.CreateAsync(input);
        ticket.ImpurityKg.ShouldBe(80m);
        ticket.PayableWeightKg.ShouldBe(920m);
    }

    [Fact]
    public async Task Table_Mode_Should_Be_Rejected()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() => _ruleAppService.CreateAsync(new CreateProductQualityRuleDto
        {
            ProductId = Guid.NewGuid(),
            UsesQualityDeduction = true,
            MoistureMode = MoistureMode.Table,
            StandardMoisturePercent = 14m
        }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityMoistureModeNotSupported);
    }

    [Fact]
    public async Task Rule_Is_Isolated_Between_Tenants()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var productId = Guid.NewGuid();
        Guid ruleA;

        using (_currentTenant.Change(tenantA))
        {
            ruleA = (await _ruleAppService.CreateAsync(new CreateProductQualityRuleDto
            {
                ProductId = productId,
                UsesQualityDeduction = true,
                StandardMoisturePercent = 14m
            })).Id;
            (await _ruleAppService.GetListAsync(new GetProductQualityRuleListInput { ProductId = productId })).TotalCount.ShouldBe(1);
        }

        using (_currentTenant.Change(tenantB))
        {
            (await _ruleAppService.GetListAsync(new GetProductQualityRuleListInput { ProductId = productId })).TotalCount.ShouldBe(0);
            await Should.ThrowAsync<Exception>(() => _ruleAppService.GetAsync(ruleA));

            // Cùng ProductId ở tenant khác vẫn tạo được (unique theo TenantId + ProductId).
            var ruleB = await _ruleAppService.CreateAsync(new CreateProductQualityRuleDto
            {
                ProductId = productId,
                UsesQualityDeduction = false,
                StandardMoisturePercent = 12m
            });
            ruleB.Id.ShouldNotBe(ruleA);
        }
    }

    [Fact]
    public async Task Duplicate_Rule_For_Same_Product_Should_Be_Rejected()
    {
        var productId = Guid.NewGuid();
        var dto = new CreateProductQualityRuleDto { ProductId = productId, UsesQualityDeduction = true, StandardMoisturePercent = 14m };
        await _ruleAppService.CreateAsync(dto);

        var ex = await Should.ThrowAsync<BusinessException>(() => _ruleAppService.CreateAsync(dto));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.QualityRuleAlreadyExists);
    }

    private async Task<(Guid FarmerId, PurchaseOrderDto Order)> CreateOrderAsync(Guid productId, string orderNo, decimal unitPrice)
    {
        var farmerId = Guid.NewGuid();
        var session = new CollectionSession(Guid.NewGuid(), _currentTenant.Id, "S-" + orderNo, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmerId,
            ProductId = productId,
            OrderNo = orderNo,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = unitPrice
        });
        return (farmerId, order);
    }

    private Task<System.Collections.Generic.List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
            (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime).ToList());
}
