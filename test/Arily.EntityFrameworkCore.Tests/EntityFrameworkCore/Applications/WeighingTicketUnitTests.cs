using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Enums;
using Arily.Scales;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class WeighingTicketUnitTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IScaleAppService _scaleAppService;
    private readonly IWeighingTicketAppService _ticketAppService;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly ICurrentTenant _currentTenant;

    public WeighingTicketUnitTests()
    {
        _scaleAppService = GetRequiredService<IScaleAppService>();
        _ticketAppService = GetRequiredService<IWeighingTicketAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Create_With_Ta_Should_Store_Kg_And_Keep_Input_Unit()
    {
        var orderId = await CreateOrderAsync("TA");

        var created = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-TA", 12.5m, 0.5m, WeightUnit.Ta));

        created.GrossWeightKg.ShouldBe(1250m);
        created.TareWeightKg.ShouldBe(50m);
        created.NetWeightKg.ShouldBe(1200m);
        created.PayableWeightKg.ShouldBe(1200m);
        created.InputUnit.ShouldBe(WeightUnit.Ta);
        created.NetWeightDisplay.ShouldBe("12 tạ (1.200 kg)");

        var loaded = await _ticketAppService.GetAsync(created.Id);
        loaded.GrossWeightKg.ShouldBe(1250m);
        loaded.InputUnit.ShouldBe(WeightUnit.Ta);
        loaded.PayableWeightDisplay.ShouldBe("12 tạ (1.200 kg)");
    }

    [Fact]
    public async Task Create_Without_InputUnit_Should_Behave_As_Kg()
    {
        var orderId = await CreateOrderAsync("KG");
        var input = new CreateWeighingTicketDto
        {
            PurchaseOrderId = orderId,
            TicketNo = "WT-U-KG",
            GrossWeightKg = 1250,
            TareWeightKg = 50,
            WeighedAt = DateTime.UtcNow
        };

        var created = await _ticketAppService.CreateAsync(input);

        created.InputUnit.ShouldBe(WeightUnit.Kg);
        created.GrossWeightKg.ShouldBe(1250m);
        created.TareWeightKg.ShouldBe(50m);
        created.NetWeightKg.ShouldBe(1200m);
        created.NetWeightDisplay.ShouldBe("1.200 kg");
    }

    [Fact]
    public async Task Gross_Over_100000_Kg_After_Conversion_Should_Throw()
    {
        var orderId = await CreateOrderAsync("BIG");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-BIG", 1001m, 0m, WeightUnit.Tan)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeighingGrossTooLarge);

        (await _ticketAppService.GetListAsync(orderId)).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Too_Precise_Value_Should_Throw_And_Create_Nothing()
    {
        var orderId = await CreateOrderAsync("PREC");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-PREC", 0.0000001m, 0m, WeightUnit.Tan)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeightTooPrecise);

        (await _ticketAppService.GetListAsync(orderId)).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Tare_Not_Less_Than_Gross_After_Conversion_Should_Throw()
    {
        var orderId = await CreateOrderAsync("TARE");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-TARE", 5m, 5m, WeightUnit.Ta)));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeighingTareMustBeLessThanGross);
    }

    [Fact]
    public async Task Scale_Capacity_Is_Checked_Against_Converted_Kg()
    {
        var scale = await _scaleAppService.CreateAsync(new CreateScaleDto
        {
            Code = "SC-UNIT",
            Name = "Can SC-UNIT",
            MaxCapacityKg = 1000,
            DivisionKg = 0.1m
        });
        var orderId = await CreateOrderAsync("CAP");

        // 12 tạ = 1200 kg > 1000 kg
        var input = NewTicket(orderId, "WT-U-CAP", 12m, 0m, WeightUnit.Ta);
        input.ScaleId = scale.Id;
        var ex = await Should.ThrowAsync<BusinessException>(() => _ticketAppService.CreateAsync(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ScaleOverCapacity);

        // 9 tạ = 900 kg ≤ 1000 kg
        var ok = NewTicket(orderId, "WT-U-CAP-OK", 9m, 0m, WeightUnit.Ta);
        ok.ScaleId = scale.Id;
        (await _ticketAppService.CreateAsync(ok)).GrossWeightKg.ShouldBe(900m);
    }

    [Fact]
    public async Task Same_ClientRequestId_Should_Return_Same_Ticket()
    {
        var orderId = await CreateOrderAsync("IDEM");
        var input = NewTicket(orderId, "WT-U-IDEM", 12.5m, 0.5m, WeightUnit.Ta);
        input.ClientRequestId = "req-unit-idem-1";

        var first = await _ticketAppService.CreateAsync(input);
        var second = await _ticketAppService.CreateAsync(input);

        second.Id.ShouldBe(first.Id);
        second.GrossWeightKg.ShouldBe(1250m);
        second.InputUnit.ShouldBe(WeightUnit.Ta);
        (await _ticketAppService.GetListAsync(orderId)).Items.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(58, 32, ReceiptCharset.Unicode)]
    [InlineData(80, 48, ReceiptCharset.NoDiacritics)]
    public async Task GetReceipt_Should_Return_Lines_And_EscPos_Bytes(int width, int maxChars, ReceiptCharset charset)
    {
        var orderId = await CreateOrderAsync("RC" + width);
        var created = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-RC-" + width, 12.5m, 0.5m, WeightUnit.Ta));

        var receipt = await _ticketAppService.GetReceiptAsync(created.Id, width, charset);

        receipt.Lines.ShouldNotBeEmpty();
        receipt.Lines.ShouldAllBe(l => l.Length <= maxChars);
        var text = string.Join("\n", receipt.Lines);
        text.ShouldContain("WT-U-RC-" + width);
        text.ShouldContain("12 tạ (1.200 kg)"); // cân tịnh = 12,5 − 0,5 tạ
        text.ShouldContain("****"); // SĐT đã che, không in nguyên số

        var bytes = Convert.FromBase64String(receipt.EscPosBase64);
        bytes[0].ShouldBe((byte)0x1B);
        bytes[1].ShouldBe((byte)0x40);
        bytes.TakeLast(4).ToArray().ShouldBe(new byte[] { 0x1D, 0x56, 0x42, 0x00 });
    }

    [Fact]
    public async Task GetReceipt_Should_Reject_Unsupported_Width()
    {
        var orderId = await CreateOrderAsync("RCW");
        var created = await _ticketAppService.CreateAsync(NewTicket(orderId, "WT-U-RCW", 100m, 0m, WeightUnit.Kg));

        await Should.ThrowAsync<UserFriendlyException>(
            () => _ticketAppService.GetReceiptAsync(created.Id, 57, ReceiptCharset.Unicode));
    }

    private static CreateWeighingTicketDto NewTicket(Guid orderId, string ticketNo, decimal gross, decimal tare, WeightUnit unit) => new()
    {
        PurchaseOrderId = orderId,
        TicketNo = ticketNo,
        GrossWeightKg = gross,
        TareWeightKg = tare,
        InputUnit = unit,
        WeighedAt = DateTime.UtcNow
    };

    private async Task<Guid> CreateOrderAsync(string suffix)
    {
        var farmer = new Farmer(Guid.NewGuid(), _currentTenant.Id, "F-WU-" + suffix, "Nong dan " + suffix, "09" + Random.Shared.Next(10_000_000, 99_999_999));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var session = new CollectionSession(Guid.NewGuid(), _currentTenant.Id, "S-WU-" + suffix, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        var order = await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = farmer.Id,
            ProductId = Guid.NewGuid(),
            OrderNo = "PO-WU-" + suffix,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });
        return order.Id;
    }
}
