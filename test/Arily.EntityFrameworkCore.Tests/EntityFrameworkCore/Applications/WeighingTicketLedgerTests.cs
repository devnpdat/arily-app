using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Enums;
using Arily.FarmerLinks;
using Arily.Finance;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class WeighingTicketLedgerTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<FarmerDebtLedger, Guid> _ledgerRepository;

    public WeighingTicketLedgerTests()
    {
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _ledgerRepository = GetRequiredService<IRepository<FarmerDebtLedger, Guid>>();
    }

    [Fact]
    public async Task Create_Then_Delete_Ticket_Should_Post_Purchase_And_Reversal()
    {
        var farmerId = Guid.NewGuid();
        var session = new CollectionSession(Guid.NewGuid(), null, "S-LEDGER", "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-LEDGER-1",
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

        var ticket = await _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = order.Id,
            TicketNo = "WT-LEDGER-1",
            GrossWeightKg = 100,
            TareWeightKg = 2,
            WeighedAt = DateTime.UtcNow
        });

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(1);
        rows[0].LedgerType.ShouldBe(FarmerDebtLedgerType.Purchase);
        rows[0].Amount.ShouldBe(1_225_000);
        rows[0].RunningBalance.ShouldBe(1_225_000);
        rows[0].SourceWeighingTicketId.ShouldBe(ticket.Id);
        rows[0].ReferenceNo.ShouldBe($"WT-{ticket.Id:N}");
        FarmerPortalAppService.TicketIdOf(rows[0]).ShouldBe(ticket.Id);

        await _ticketAppService.DeleteAsync(ticket.Id);

        rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        var reversal = rows.Single(x => x.LedgerType == FarmerDebtLedgerType.Reversal);
        reversal.ReferenceNo.ShouldBe($"REV-WT-{ticket.Id:N}");
        reversal.RunningBalance.ShouldBe(0);
        reversal.SourceWeighingTicketId.ShouldBe(ticket.Id);
    }

    [Fact]
    public void Portal_Prefers_SourceWeighingTicketId_And_Falls_Back_To_ReferenceNo_For_Legacy_Rows()
    {
        var ticketId = Guid.NewGuid();
        var otherId = Guid.NewGuid();

        // Dòng mới: có SourceWeighingTicketId, ưu tiên dùng dù ReferenceNo trỏ phiếu khác.
        var fresh = NewRow(FarmerDebtLedgerType.Purchase, $"WT-{otherId:N}", ticketId);
        FarmerPortalAppService.TicketIdOf(fresh).ShouldBe(ticketId);

        // Dòng cũ: không có SourceWeighingTicketId, đoán từ ReferenceNo.
        var legacy = NewRow(FarmerDebtLedgerType.Purchase, $"WT-{ticketId:N}", null);
        FarmerPortalAppService.TicketIdOf(legacy).ShouldBe(ticketId);

        // Không phải dòng Purchase hoặc ReferenceNo không đúng quy ước: không có phiếu.
        FarmerPortalAppService.TicketIdOf(NewRow(FarmerDebtLedgerType.Reversal, $"REV-WT-{ticketId:N}", ticketId)).ShouldBeNull();
        FarmerPortalAppService.TicketIdOf(NewRow(FarmerDebtLedgerType.Purchase, "PO-1", null)).ShouldBeNull();
    }

    private static FarmerDebtLedger NewRow(FarmerDebtLedgerType type, string referenceNo, Guid? sourceTicketId) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), type, 1000m, 1000m, DateTime.UtcNow)
        {
            ReferenceNo = referenceNo,
            SourceWeighingTicketId = sourceTicketId
        };

    [Fact]
    public async Task Two_Tickets_With_Same_TicketNo_Should_Post_Two_Purchase_Rows()
    {
        var farmerId = Guid.NewGuid();
        var order = await CreateOrderAsync(farmerId, "PO-LEDGER-2");

        await CreateTicketAsync(order.Id, "WT-DUP", 100, 2);
        await CreateTicketAsync(order.Id, "WT-DUP", 50, 0);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(x => x.LedgerType == FarmerDebtLedgerType.Purchase);
        rows.Sum(x => x.Amount).ShouldBe(1_225_000 + 625_000);
        rows.Last().RunningBalance.ShouldBe(1_850_000);
    }

    [Fact]
    public async Task Delete_Then_Recreate_Same_TicketNo_Should_Post_New_Purchase_Row()
    {
        var farmerId = Guid.NewGuid();
        var order = await CreateOrderAsync(farmerId, "PO-LEDGER-3");

        var first = await CreateTicketAsync(order.Id, "WT-AGAIN", 100, 2);
        await _ticketAppService.DeleteAsync(first.Id);
        await CreateTicketAsync(order.Id, "WT-AGAIN", 80, 0);

        var rows = await GetRowsAsync(farmerId);
        rows.Count.ShouldBe(3);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Purchase).ShouldBe(2);
        rows.Count(x => x.LedgerType == FarmerDebtLedgerType.Reversal).ShouldBe(1);
        rows.Last().Amount.ShouldBe(1_000_000);
        rows.Last().RunningBalance.ShouldBe(1_000_000);
    }

    private async Task<PurchaseOrderDto> CreateOrderAsync(Guid farmerId, string orderNo)
    {
        var session = new CollectionSession(Guid.NewGuid(), null, "S-" + orderNo, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        return await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = orderNo,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });
    }

    private Task<WeighingTicketDto> CreateTicketAsync(Guid orderId, string ticketNo, decimal gross, decimal tare) =>
        _ticketAppService.CreateAsync(new CreateWeighingTicketDto
        {
            PurchaseOrderId = orderId,
            TicketNo = ticketNo,
            GrossWeightKg = gross,
            TareWeightKg = tare,
            WeighedAt = DateTime.UtcNow
        });

    private Task<System.Collections.Generic.List<FarmerDebtLedger>> GetRowsAsync(Guid farmerId) =>
        WithUnitOfWorkAsync(async () =>
            (await _ledgerRepository.GetQueryableAsync())
                .Where(x => x.FarmerId == farmerId)
                .OrderBy(x => x.CreationTime).ToList());
}
