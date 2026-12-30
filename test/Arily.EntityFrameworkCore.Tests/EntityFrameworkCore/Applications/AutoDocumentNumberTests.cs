using System;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Crm;
using Arily.Crm.Farmers;
using Arily.Finance;
using Arily.Finance.LossAdjustmentOrders;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>Server tự sinh mã khi client để trống; giữ nguyên khi client gửi mã.</summary>
public class AutoDocumentNumberTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IFarmerAppService _farmerAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly ILossAdjustmentOrderAppService _lossAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;

    public AutoDocumentNumberTests()
    {
        _farmerAppService = GetRequiredService<IFarmerAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _lossAppService = GetRequiredService<ILossAdjustmentOrderAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
    }

    private static string NewPhone() => "09" + Math.Abs(Guid.NewGuid().GetHashCode() % 100000000).ToString("D8");

    private Task<FarmerDto> CreateFarmerAsync(string? code) =>
        _farmerAppService.CreateAsync(new CreateUpdateFarmerDto
        {
            Code = code,
            FullName = "Nong dan tu sinh ma",
            PhoneNumber = NewPhone()
        });

    [Fact]
    public async Task Farmer_Blank_Code_Is_Generated_With_ND_Prefix()
    {
        var farmer = await CreateFarmerAsync("");

        farmer.Code.ShouldStartWith("ND");
        farmer.Code.Length.ShouldBeGreaterThan("ND261230-0001".Length - 1);
    }

    [Fact]
    public async Task Farmer_Whitespace_Code_Is_Generated()
    {
        var farmer = await CreateFarmerAsync("   ");

        farmer.Code.ShouldStartWith("ND");
    }

    [Fact]
    public async Task Farmer_Two_Creates_Get_Different_Codes()
    {
        var a = await CreateFarmerAsync(null);
        var b = await CreateFarmerAsync(null);

        a.Code.ShouldStartWith("ND");
        b.Code.ShouldStartWith("ND");
        a.Code.ShouldNotBe(b.Code);
    }

    [Fact]
    public async Task Farmer_Client_Code_Is_Kept()
    {
        var code = "ND-KEEP-" + Guid.NewGuid().ToString("N")[..8];

        var farmer = await CreateFarmerAsync(code);

        farmer.Code.ShouldBe(code);
    }

    [Fact]
    public async Task PurchaseOrder_Blank_OrderNo_Is_Generated_And_Unique()
    {
        var (farmerId, sessionId) = await CreateFarmerAndSessionAsync();

        var a = await CreateOrderAsync(farmerId, sessionId, "");
        var b = await CreateOrderAsync(farmerId, sessionId, null);

        a.OrderNo.ShouldStartWith("PM");
        b.OrderNo.ShouldStartWith("PM");
        a.OrderNo.ShouldNotBe(b.OrderNo);
    }

    [Fact]
    public async Task PurchaseOrder_Client_OrderNo_Is_Kept()
    {
        var (farmerId, sessionId) = await CreateFarmerAndSessionAsync();
        var orderNo = "PO-KEEP-" + Guid.NewGuid().ToString("N")[..8];

        var order = await CreateOrderAsync(farmerId, sessionId, orderNo);

        order.OrderNo.ShouldBe(orderNo);
    }

    [Fact]
    public async Task LossAdjustment_Blank_AdjustmentNo_Is_Generated_And_Unique()
    {
        var (farmerId, sessionId) = await CreateFarmerAndSessionAsync();
        var order = await CreateOrderAsync(farmerId, sessionId, null);

        var a = await CreateLossAsync(farmerId, order.Id, "");
        var b = await CreateLossAsync(farmerId, order.Id, null);

        a.AdjustmentNo.ShouldStartWith("HH");
        b.AdjustmentNo.ShouldStartWith("HH");
        a.AdjustmentNo.ShouldNotBe(b.AdjustmentNo);
    }

    [Fact]
    public async Task LossAdjustment_Client_AdjustmentNo_Is_Kept()
    {
        var (farmerId, sessionId) = await CreateFarmerAndSessionAsync();
        var order = await CreateOrderAsync(farmerId, sessionId, null);
        var no = "HH-KEEP-" + Guid.NewGuid().ToString("N")[..8];

        var loss = await CreateLossAsync(farmerId, order.Id, no);

        loss.AdjustmentNo.ShouldBe(no);
    }

    private async Task<(Guid FarmerId, Guid SessionId)> CreateFarmerAndSessionAsync()
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "F-AUTO-" + Guid.NewGuid().ToString("N")[..8], "Nong dan auto", NewPhone());
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), null, "S-AUTO-" + Guid.NewGuid().ToString("N")[..8], "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = Arily.Enums.CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));
        return (farmer.Id, session.Id);
    }

    private Task<PurchaseOrderDto> CreateOrderAsync(Guid farmerId, Guid sessionId, string? orderNo) =>
        _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = sessionId,
            FarmerId = farmerId,
            ProductId = Guid.NewGuid(),
            OrderNo = orderNo,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });

    private Task<LossAdjustmentOrderDto> CreateLossAsync(Guid farmerId, Guid purchaseOrderId, string? adjustmentNo) =>
        _lossAppService.CreateAsync(new CreateLossAdjustmentOrderDto
        {
            LotId = Guid.NewGuid(),
            FarmerId = farmerId,
            PurchaseOrderId = purchaseOrderId,
            AdjustmentNo = adjustmentNo,
            LossQuantityKg = 1,
            LossAmount = 10_000
        });
}
