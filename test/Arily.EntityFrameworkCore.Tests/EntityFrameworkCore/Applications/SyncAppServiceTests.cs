using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Collection;
using Arily.Collection.PurchaseAdvances;
using Arily.Collection.PurchaseOrders;
using Arily.Collection.WeighingTickets;
using Arily.Crm;
using Arily.Finance;
using Arily.Permissions;
using Arily.Sync;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Linq;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class SyncAppServiceTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly ISyncAppService _sync;
    private readonly IPurchaseOrderAppService _orderAppService;
    private readonly IRepository<CollectionSession, Guid> _sessionRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<PurchaseAdvance, Guid> _advanceRepository;
    private readonly IRepository<FarmerPayment, Guid> _paymentRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<UnitOfMeasure, Guid> _unitRepository;
    private readonly IAsyncQueryableExecuter AsyncExecuter;
    private readonly IDbContextProvider<ArilyDbContext> _dbProvider;

    public SyncAppServiceTests()
    {
        AsyncExecuter = GetRequiredService<IAsyncQueryableExecuter>();
        _dbProvider = GetRequiredService<IDbContextProvider<ArilyDbContext>>();
        _sync = GetRequiredService<ISyncAppService>();
        _orderAppService = GetRequiredService<IPurchaseOrderAppService>();
        _sessionRepository = GetRequiredService<IRepository<CollectionSession, Guid>>();
        _ticketRepository = GetRequiredService<IRepository<WeighingTicket, Guid>>();
        _advanceRepository = GetRequiredService<IRepository<PurchaseAdvance, Guid>>();
        _paymentRepository = GetRequiredService<IRepository<FarmerPayment, Guid>>();
        _farmerRepository = GetRequiredService<IRepository<Farmer, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _unitRepository = GetRequiredService<IRepository<UnitOfMeasure, Guid>>();
    }

    // ------------------------------------------------------------------ push

    [Fact]
    public async Task Push_New_Items_Should_Be_Created()
    {
        var order = await CreateOrderAsync("PO-SYNC-1");
        var rid1 = NewRid();
        var rid2 = NewRid();

        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto>
            {
                TicketItem(rid1, order.Id, "WT-SYNC-1"),
                AdvanceItem(rid2, order.Id, order.FarmerId, 100_000)
            }
        });

        result.Results.Count.ShouldBe(2);
        result.Results[0].Status.ShouldBe(SyncPushStatus.Created);
        result.Results[0].ServerId.ShouldNotBeNull();
        result.Results[1].Status.ShouldBe(SyncPushStatus.Created, result.Results[1].ErrorCode + " " + result.Results[1].ErrorMessage);
        result.Results[1].ServerId.ShouldNotBeNull();

        var tickets = await WithUnitOfWorkAsync(async () =>
            await _ticketRepository.GetListAsync(x => x.ClientRequestId == rid1));
        tickets.Count.ShouldBe(1);
        tickets[0].Id.ShouldBe(result.Results[0].ServerId!.Value);
    }

    [Fact]
    public async Task Push_Same_Batch_Twice_Should_Return_Duplicate_And_Not_Create_Again()
    {
        var order = await CreateOrderAsync("PO-SYNC-2");
        var input = new SyncPushInput
        {
            Items = new List<SyncPushItemDto>
            {
                TicketItem(NewRid(), order.Id, "WT-SYNC-2"),
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 50_000)
            }
        };

        var first = await _sync.PushAsync(input);
        var second = await _sync.PushAsync(input);

        first.Results.ShouldAllBe(x => x.Status == SyncPushStatus.Created);
        second.Results.ShouldAllBe(x => x.Status == SyncPushStatus.Duplicate);
        second.Results[0].ServerId.ShouldBe(first.Results[0].ServerId);
        second.Results[1].ServerId.ShouldBe(first.Results[1].ServerId);

        var ticketCount = await WithUnitOfWorkAsync(async () => await _ticketRepository.CountAsync(x => x.PurchaseOrderId == order.Id));
        var advanceCount = await WithUnitOfWorkAsync(async () => await _advanceRepository.CountAsync(x => x.PurchaseOrderId == order.Id));
        ticketCount.ShouldBe(1);
        advanceCount.ShouldBe(1);
    }

    [Fact]
    public async Task Push_Mixed_Batch_Should_Reject_Bad_Items_And_Keep_Good_Ones()
    {
        var order = await CreateOrderAsync("PO-SYNC-3");
        var goodRid = NewRid();
        var missingOrderRid = NewRid();

        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto>
            {
                TicketItem(missingOrderRid, Guid.NewGuid(), "WT-SYNC-3A"),          // đơn không tồn tại
                new() { ClientRequestId = NewRid(), Type = "Bogus", Payload = Json(new { }) }, // loại lạ
                new() { ClientRequestId = "", Type = SyncItemTypes.WeighingTicket, Payload = Json(new { }) }, // thiếu id
                new() { ClientRequestId = NewRid(), Type = SyncItemTypes.WeighingTicket }, // thiếu payload
                TicketItem(goodRid, order.Id, "WT-SYNC-3B")
            }
        });

        result.Results.Count.ShouldBe(5);
        result.Results[0].Status.ShouldBe(SyncPushStatus.Rejected);
        result.Results[0].ErrorMessage.ShouldNotBeNullOrWhiteSpace();
        result.Results[1].Status.ShouldBe(SyncPushStatus.Rejected);
        result.Results[1].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncItemTypeInvalid);
        result.Results[1].ErrorMessage.ShouldNotBe(ArilyDomainErrorCodes.SyncItemTypeInvalid);
        result.Results[2].Status.ShouldBe(SyncPushStatus.Rejected);
        result.Results[2].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncClientRequestIdRequired);
        result.Results[3].Status.ShouldBe(SyncPushStatus.Rejected);
        result.Results[3].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncPayloadInvalid);
        result.Results[4].Status.ShouldBe(SyncPushStatus.Created);

        var rejectedSaved = await WithUnitOfWorkAsync(async () =>
            await _ticketRepository.CountAsync(x => x.ClientRequestId == missingOrderRid));
        rejectedSaved.ShouldBe(0);
        var goodSaved = await WithUnitOfWorkAsync(async () =>
            await _ticketRepository.CountAsync(x => x.ClientRequestId == goodRid));
        goodSaved.ShouldBe(1);
    }

    [Fact]
    public async Task Push_Rejected_Item_Can_Be_Retried_After_Fix()
    {
        var order = await CreateOrderAsync("PO-SYNC-4");
        var rid = NewRid();

        var bad = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto> { TicketItem(rid, Guid.NewGuid(), "WT-SYNC-4") }
        });
        bad.Results[0].Status.ShouldBe(SyncPushStatus.Rejected);

        var good = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto> { TicketItem(rid, order.Id, "WT-SYNC-4") }
        });
        good.Results[0].Status.ShouldBe(SyncPushStatus.Created);
    }

    [Fact]
    public async Task Push_More_Than_200_Items_Should_Be_Refused()
    {
        var items = Enumerable.Range(0, SyncLimits.MaxPushItems + 1)
            .Select(_ => new SyncPushItemDto { ClientRequestId = NewRid(), Type = SyncItemTypes.WeighingTicket, Payload = Json(new { }) })
            .ToList();

        var ex = await Should.ThrowAsync<BusinessException>(() => _sync.PushAsync(new SyncPushInput { Items = items }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SyncBatchTooLarge);
    }

    [Fact]
    public async Task Push_Empty_Batch_Should_Be_Refused()
    {
        var ex = await Should.ThrowAsync<BusinessException>(() => _sync.PushAsync(new SyncPushInput()));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SyncBatchEmpty);
    }

    // ------------------------------------------------------------------ pull

    [Fact]
    public async Task Pull_Should_Return_Delta_Since_And_Mask_Phone()
    {
        var before = DateTime.UtcNow.AddMinutes(-5);
        var farmer = new Farmer(Guid.NewGuid(), null, "NDSYNC1", "Nguyễn Văn Sync", "0901234123");
        var unit = new UnitOfMeasure(Guid.NewGuid(), null, "KGSYNC", "Ki-lô-gam");
        var product = new Product(Guid.NewGuid(), null, Guid.NewGuid(), unit.Id, "SPSYNC1", "Sầu riêng sync");
        await WithUnitOfWorkAsync(async () =>
        {
            await _farmerRepository.InsertAsync(farmer);
            await _unitRepository.InsertAsync(unit);
            await _productRepository.InsertAsync(product);
        });

        var all = await _sync.PullAsync(new SyncPullInput { Since = before, Take = SyncLimits.MaxPullTake });

        all.HasMore.ShouldBeFalse();
        all.ServerTime.ShouldBeGreaterThan(before);
        all.NextSince.ShouldBe(all.ServerTime);
        var f = all.Farmers.Single(x => x.Id == farmer.Id);
        f.FullName.ShouldBe("Nguyễn Văn Sync");
        all.Products.ShouldContain(x => x.Id == product.Id);
        all.Units.ShouldContain(x => x.Id == unit.Id);

        // Mốc sau mọi thay đổi: không còn gì.
        var later = await _sync.PullAsync(new SyncPullInput { Since = all.ServerTime.AddMinutes(1) });
        later.Farmers.ShouldBeEmpty();
        later.Products.ShouldBeEmpty();
        later.Units.ShouldBeEmpty();
        later.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task Pull_Should_Never_Expose_Full_Phone()
    {
        var farmer = new Farmer(Guid.NewGuid(), null, "NDSYNC2", "Trần Thị Che", "0901234123");
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));

        var result = await _sync.PullAsync(new SyncPullInput { Since = DateTime.UtcNow.AddMinutes(-5) });

        var f = result.Farmers.Single(x => x.Id == farmer.Id);
        f.MaskedPhone.ShouldBe("090****123");
        JsonSerializer.Serialize(result).ShouldNotContain("0901234123");
    }

    [Fact]
    public async Task Pull_Should_Return_Tombstone_For_Soft_Deleted_Record()
    {
        var since = DateTime.UtcNow.AddMinutes(-5);
        var farmer = new Farmer(Guid.NewGuid(), null, "NDSYNC3", "Lê Văn Xoá", "0912345678");
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        await WithUnitOfWorkAsync(() => _farmerRepository.DeleteAsync(farmer.Id));

        var result = await _sync.PullAsync(new SyncPullInput { Since = since });

        result.Deleted.ShouldContain(x => x.Type == "Farmer" && x.Id == farmer.Id);
        result.Farmers.ShouldNotContain(x => x.Id == farmer.Id);
    }

    [Fact]
    public async Task Pull_Should_Page_Stably_With_HasMore()
    {
        var since = DateTime.UtcNow.AddMinutes(-5);
        var ids = new List<Guid>();
        await WithUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < 5; i++)
            {
                var farmer = new Farmer(Guid.NewGuid(), null, "NDPAGE" + i, "Nông dân trang " + i, "09000000" + i + "0");
                ids.Add(farmer.Id);
                await _farmerRepository.InsertAsync(farmer);
            }
        });

        var seen = new List<Guid>();
        var cursor = since;
        var pages = 0;
        SyncPullResultDto page;
        do
        {
            page = await _sync.PullAsync(new SyncPullInput { Since = cursor, Take = 2 });
            seen.AddRange(page.Farmers.Select(x => x.Id));
            cursor = page.NextSince;
            pages++;
            pages.ShouldBeLessThan(20);
        } while (page.HasMore);

        pages.ShouldBeGreaterThan(1);
        seen.Distinct().Count().ShouldBe(seen.Count);
        foreach (var id in ids)
            seen.ShouldContain(id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    [InlineData(-1)]
    public async Task Pull_Invalid_Take_Should_Be_Refused(int take)
    {
        var ex = await Should.ThrowAsync<BusinessException>(() => _sync.PullAsync(new SyncPullInput { Take = take }));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.SyncPullTakeInvalid);
    }

    [Fact]
    public async Task Pull_First_Time_Should_Return_Confirmed_Order_But_Not_Completed()
    {
        var confirmed = await CreateOrderAsync("PO-SYNC-P1");
        await _orderAppService.ConfirmAsync(confirmed.Id);
        var completed = await CreateOrderAsync("PO-SYNC-P2");
        await _orderAppService.ConfirmAsync(completed.Id);
        await _orderAppService.CompleteAsync(completed.Id);

        var result = await _sync.PullAsync(new SyncPullInput { Take = SyncLimits.MaxPullTake });

        var dto = result.PurchaseOrders.Single(x => x.Id == confirmed.Id);
        dto.Status.ShouldBe("Confirmed");
        dto.OrderNo.ShouldBe("PO-SYNC-P1");
        dto.FarmerId.ShouldBe(confirmed.FarmerId);
        dto.UnitPrice.ShouldBe(12_500);
        result.PurchaseOrders.ShouldNotContain(x => x.Id == completed.Id);
    }

    [Fact]
    public async Task Pull_Delta_Should_Return_Order_Changed_To_Cancelled()
    {
        var order = await CreateOrderAsync("PO-SYNC-P3");
        await _orderAppService.ConfirmAsync(order.Id);
        await Task.Delay(50);
        var since = DateTime.UtcNow;
        await Task.Delay(50);
        await _orderAppService.CancelAsync(order.Id, new CancelPurchaseOrderDto { Reason = "Nông dân bán cho người khác" });

        var result = await _sync.PullAsync(new SyncPullInput { Since = since, Take = SyncLimits.MaxPullTake });

        result.PurchaseOrders.Single(x => x.Id == order.Id).Status.ShouldBe("Cancelled");
    }

    [Fact]
    public async Task Pull_Should_Return_Tombstone_For_Soft_Deleted_Order()
    {
        var since = DateTime.UtcNow.AddMinutes(-5);
        var order = await CreateOrderAsync("PO-SYNC-P4");
        await _orderAppService.DeleteAsync(order.Id);

        var result = await _sync.PullAsync(new SyncPullInput { Since = since, Take = SyncLimits.MaxPullTake });

        result.Deleted.ShouldContain(x => x.Type == "PurchaseOrder" && x.Id == order.Id);
        result.PurchaseOrders.ShouldNotContain(x => x.Id == order.Id);
    }

    // ------------------------------------------------------------------ helpers

    private static string NewRid() => Guid.NewGuid().ToString("N");

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    private static SyncPushItemDto TicketItem(string rid, Guid orderId, string ticketNo) => new()
    {
        ClientRequestId = rid,
        Type = SyncItemTypes.WeighingTicket,
        ClientCreatedAt = DateTime.UtcNow,
        Payload = Json(new
        {
            purchaseOrderId = orderId,
            ticketNo,
            grossWeightKg = 100,
            tareWeightKg = 2,
            weighedAt = DateTime.UtcNow
        })
    };

    private static SyncPushItemDto AdvanceItem(
        string rid, Guid orderId, Guid farmerId, decimal amount, DateTime? advancedAt = null, string paymentMethod = "Cash") => new()
    {
        ClientRequestId = rid,
        Type = SyncItemTypes.PurchaseAdvance,
        ClientCreatedAt = DateTime.UtcNow,
        Payload = Json(new
        {
            purchaseOrderId = orderId,
            farmerId,
            amount,
            paymentMethod,
            advancedAt = advancedAt ?? DateTime.UtcNow
        })
    };

    // ------------------------------------------------------------------ cảnh báo tiền mặt (P2-01c)

    [Fact]
    public async Task Push_Advance_Cash_Over_Threshold_Should_Flag()
    {
        var order = await CreateOrderAsync("PO-SYNC-C1");
        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto>
            {
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 5_000_000),
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 100_000, paymentMethod: "BankTransfer")
            }
        });

        result.Results[0].Status.ShouldBe(SyncPushStatus.Created, result.Results[0].ErrorCode);
        result.Results[0].CashOverNonCashThreshold.ShouldBeTrue();
        result.Results[1].Status.ShouldBe(SyncPushStatus.Created, result.Results[1].ErrorCode);
        result.Results[1].CashOverNonCashThreshold.ShouldBeFalse();
    }

    [Fact]
    public async Task Push_Advance_Same_Vn_Day_Should_Accumulate_And_Other_Day_Should_Not()
    {
        var order = await CreateOrderAsync("PO-SYNC-C2");
        // Ngày VN hôm qua (đã qua hẳn nên không bị coi là tương lai) và ngày VN cách đó 2 ngày.
        var (todayStart, _) = CashPaymentWarning.VietnamDayRangeUtc(DateTime.UtcNow);
        var yesterday = todayStart.AddDays(-1);
        var twoDaysAgo = todayStart.AddDays(-2);

        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto>
            {
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 3_000_000, yesterday.AddHours(1)),
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 2_000_000, yesterday.AddHours(5)),  // 3tr + 2tr = 5tr cùng ngày VN
                AdvanceItem(NewRid(), order.Id, order.FarmerId, 2_000_000, twoDaysAgo.AddHours(1))  // ngày khác: chỉ 2tr
            }
        });

        result.Results.ShouldAllBe(x => x.Status == SyncPushStatus.Created);
        result.Results[0].CashOverNonCashThreshold.ShouldBeFalse();
        result.Results[1].CashOverNonCashThreshold.ShouldBeTrue();
        result.Results[2].CashOverNonCashThreshold.ShouldBeFalse();
    }

    [Fact]
    public async Task Push_Advance_Duplicate_Should_Not_Flag_And_Not_Double_Count()
    {
        var order = await CreateOrderAsync("PO-SYNC-C3");
        var (todayStart, _) = CashPaymentWarning.VietnamDayRangeUtc(DateTime.UtcNow);
        var day = todayStart.AddDays(-1);
        var rid = NewRid();
        var first = AdvanceItem(rid, order.Id, order.FarmerId, 3_000_000, day.AddHours(1));

        var r1 = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { first } });
        var r2 = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { first } });
        r1.Results[0].CashOverNonCashThreshold.ShouldBeFalse();
        r2.Results[0].Status.ShouldBe(SyncPushStatus.Duplicate);
        r2.Results[0].CashOverNonCashThreshold.ShouldBeFalse();

        // Bản lặp không được tạo thêm dòng nên khoản 1tr tiếp theo (3tr + 1tr = 4tr) vẫn dưới ngưỡng.
        var r3 = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto> { AdvanceItem(NewRid(), order.Id, order.FarmerId, 1_000_000, day.AddHours(2)) }
        });
        r3.Results[0].Status.ShouldBe(SyncPushStatus.Created);
        r3.Results[0].CashOverNonCashThreshold.ShouldBeFalse();
    }

    [Fact]
    public async Task Push_Advance_Duplicate_Of_Flagged_Advance_Should_Keep_Flag()
    {
        var order = await CreateOrderAsync("PO-SYNC-C4");
        var (todayStart, _) = CashPaymentWarning.VietnamDayRangeUtc(DateTime.UtcNow);
        var day = todayStart.AddDays(-1);
        var small = AdvanceItem(NewRid(), order.Id, order.FarmerId, 1_000_000, day.AddHours(1));
        var big = AdvanceItem(NewRid(), order.Id, order.FarmerId, 4_500_000, day.AddHours(2)); // 1tr + 4,5tr = 5,5tr

        var r1 = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { small, big } });
        r1.Results[0].CashOverNonCashThreshold.ShouldBeFalse();
        r1.Results[1].CashOverNonCashThreshold.ShouldBeTrue();

        // App mất mạng trước khi nhận kết quả rồi gửi lại cả lô: cờ phải giống lần đầu, không tự cộng chính nó.
        var r2 = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { small, big } });
        r2.Results.ShouldAllBe(x => x.Status == SyncPushStatus.Duplicate);
        r2.Results[0].CashOverNonCashThreshold.ShouldBeFalse();
        r2.Results[1].CashOverNonCashThreshold.ShouldBeTrue();
    }

    [Fact]
    public async Task Push_Advance_With_Numeric_Payment_Method_Should_Be_Accepted()
    {
        // App Flutter gửi enum dạng số (PaymentMethod.Cash = 1).
        var order = await CreateOrderAsync("PO-SYNC-N1");
        var item = new SyncPushItemDto
        {
            ClientRequestId = NewRid(),
            Type = SyncItemTypes.PurchaseAdvance,
            ClientCreatedAt = DateTime.UtcNow,
            Payload = Json(new
            {
                purchaseOrderId = order.Id,
                farmerId = order.FarmerId,
                amount = 5_000_000,
                paymentMethod = 1,
                advancedAt = DateTime.UtcNow
            })
        };

        var result = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { item } });
        result.Results[0].Status.ShouldBe(SyncPushStatus.Created, result.Results[0].ErrorCode);
        result.Results[0].CashOverNonCashThreshold.ShouldBeTrue();
    }

    // ------------------------------------------------------------------ FarmerPayment (W-11)

    private static SyncPushItemDto PaymentItem(
        string rid, Guid farmerId, decimal amount, string paymentMethod = "BankTransfer", DateTime? paidAt = null) => new()
    {
        ClientRequestId = rid,
        Type = SyncItemTypes.FarmerPayment,
        ClientCreatedAt = DateTime.UtcNow,
        Payload = Json(new { farmerId, amount, paymentMethod, paidAt = paidAt ?? DateTime.UtcNow })
    };

    private async Task<Guid> CreateFarmerAsync(string code)
    {
        var farmer = new Farmer(Guid.NewGuid(), null, code, "Nông dân " + code, "09" + Random.Shared.Next(10000000, 99999999));
        await WithUnitOfWorkAsync(() => _farmerRepository.InsertAsync(farmer));
        return farmer.Id;
    }

    [Fact]
    public async Task Push_FarmerPayment_Twice_Should_Create_One_Record()
    {
        var farmerId = await CreateFarmerAsync("F-SYNC-PAY1");
        var item = PaymentItem(NewRid(), farmerId, 700_000);
        var input = new SyncPushInput { Items = new List<SyncPushItemDto> { item } };

        var first = await _sync.PushAsync(input);
        var second = await _sync.PushAsync(input);

        first.Results[0].Status.ShouldBe(SyncPushStatus.Created, first.Results[0].ErrorCode);
        second.Results[0].Status.ShouldBe(SyncPushStatus.Duplicate);
        second.Results[0].ServerId.ShouldBe(first.Results[0].ServerId);

        var count = await WithUnitOfWorkAsync(async () =>
            (await _paymentRepository.GetQueryableAsync()).Count(x => x.ClientRequestId == item.ClientRequestId));
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Push_FarmerPayment_Same_RequestId_Different_Amount_Should_Be_Rejected()
    {
        var farmerId = await CreateFarmerAsync("F-SYNC-PAYC");
        var rid = NewRid();

        var first = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { PaymentItem(rid, farmerId, 700_000) } });
        var second = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { PaymentItem(rid, farmerId, 900_000) } });

        first.Results[0].Status.ShouldBe(SyncPushStatus.Created, first.Results[0].ErrorCode);
        second.Results[0].Status.ShouldBe(SyncPushStatus.Rejected);
        second.Results[0].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncClientRequestConflict);
        second.Results[0].ServerId.ShouldBeNull();

        var count = await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<Volo.Abp.Linq.IAsyncQueryableExecuter>().CountAsync(
                (await _paymentRepository.GetQueryableAsync()).Where(x => x.ClientRequestId == rid)));
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Push_FarmerPayment_Cash_Over_Threshold_Should_Flag()
    {
        var farmerId = await CreateFarmerAsync("F-SYNC-PAY2");
        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto> { PaymentItem(NewRid(), farmerId, 5_000_000, "Cash") }
        });
        result.Results[0].Status.ShouldBe(SyncPushStatus.Created, result.Results[0].ErrorCode);
        result.Results[0].CashOverNonCashThreshold.ShouldBeTrue();
    }

    [Fact]
    public async Task Push_FarmerPayment_Without_Permission_Should_Be_Rejected()
    {
        var farmerId = await CreateFarmerAsync("F-SYNC-PAY3");
        var item = PaymentItem(NewRid(), farmerId, 100_000);
        DenyPermissionAuthorizationService.DenyPolicy = ArilyPermissions.FarmerPayments.Create;
        try
        {
            var result = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { item } });
            result.Results[0].Status.ShouldBe(SyncPushStatus.Rejected);
            result.Results[0].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncNotAllowed);
        }
        finally
        {
            DenyPermissionAuthorizationService.DenyPolicy = null;
        }

        var count = await WithUnitOfWorkAsync(async () =>
            (await _paymentRepository.GetQueryableAsync()).Count(x => x.ClientRequestId == item.ClientRequestId));
        count.ShouldBe(0);
    }

    // ------------------------------------------------------------------ Farmer (W-11 phase B)

    private static SyncPushItemDto FarmerItem(string rid, string fullName, string phone) => new()
    {
        ClientRequestId = rid,
        Type = SyncItemTypes.Farmer,
        ClientCreatedAt = DateTime.UtcNow,
        Payload = Json(new { code = "", fullName, phoneNumber = phone, address = "Xã B", status = 1 })
    };

    [Fact]
    public async Task Push_Farmer_Twice_Should_Create_One_Record()
    {
        var item = FarmerItem(NewRid(), "Nông dân offline", "0912345601");
        var input = new SyncPushInput { Items = new List<SyncPushItemDto> { item } };

        var first = await _sync.PushAsync(input);
        var second = await _sync.PushAsync(input);

        first.Results[0].Status.ShouldBe(SyncPushStatus.Created, first.Results[0].ErrorCode);
        first.Results[0].ServerId.ShouldNotBeNull();
        second.Results[0].Status.ShouldBe(SyncPushStatus.Duplicate);
        second.Results[0].ServerId.ShouldBe(first.Results[0].ServerId);

        var count = await WithUnitOfWorkAsync(async () =>
            await AsyncExecuter.CountAsync((await _farmerRepository.GetQueryableAsync()).Where(x => x.ClientRequestId == item.ClientRequestId)));
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Push_Farmer_Without_Permission_Should_Be_Rejected()
    {
        var item = FarmerItem(NewRid(), "Nông dân bị chặn", "0912345602");
        DenyPermissionAuthorizationService.DenyPolicy = ArilyPermissions.Farmers.Create;
        try
        {
            var result = await _sync.PushAsync(new SyncPushInput { Items = new List<SyncPushItemDto> { item } });
            result.Results[0].Status.ShouldBe(SyncPushStatus.Rejected);
            result.Results[0].ErrorCode.ShouldBe(ArilyDomainErrorCodes.SyncNotAllowed);
        }
        finally
        {
            DenyPermissionAuthorizationService.DenyPolicy = null;
        }

        var count = await WithUnitOfWorkAsync(async () =>
            await AsyncExecuter.CountAsync((await _farmerRepository.GetQueryableAsync()).Where(x => x.ClientRequestId == item.ClientRequestId)));
        count.ShouldBe(0);
    }

    [Fact]
    public async Task Push_Batch_Should_Process_Farmer_Items_First_And_Keep_Result_Order()
    {
        var existingFarmerId = await CreateFarmerAsync("F-SYNC-ORD");
        var order = await CreateOrderAsync("PO-SYNC-ORD");
        // Item phụ thuộc nông dân đứng TRƯỚC item Farmer trong mảng.
        var payment = PaymentItem(NewRid(), existingFarmerId, 100_000);
        var advance = AdvanceItem(NewRid(), order.Id, order.FarmerId, 200_000, paymentMethod: "BankTransfer");
        var farmerItem = FarmerItem(NewRid(), "Nông dân đến sau", "0912345603");

        // Ghi lại thứ tự bản ghi thực sự được lưu (mỗi item một unit of work riêng → sự kiện theo đúng thứ tự xử lý).
        var saved = new List<(string Type, Guid Id)>();
        var bus = GetRequiredService<ILocalEventBus>();
        SyncPushResultDto result;
        using (bus.Subscribe<EntityCreatedEventData<Farmer>>(e =>
               {
                   saved.Add((SyncItemTypes.Farmer, e.Entity.Id));
                   return Task.CompletedTask;
               }))
        using (bus.Subscribe<EntityCreatedEventData<FarmerPayment>>(e =>
               {
                   saved.Add((SyncItemTypes.FarmerPayment, e.Entity.Id));
                   return Task.CompletedTask;
               }))
        using (bus.Subscribe<EntityCreatedEventData<PurchaseAdvance>>(e =>
               {
                   saved.Add((SyncItemTypes.PurchaseAdvance, e.Entity.Id));
                   return Task.CompletedTask;
               }))
        {
            result = await _sync.PushAsync(new SyncPushInput
            {
                Items = new List<SyncPushItemDto> { payment, advance, farmerItem }
            });
        }

        // Kết quả giữ đúng thứ tự gửi.
        result.Results.Select(x => x.ClientRequestId)
            .ShouldBe(new[] { payment.ClientRequestId, advance.ClientRequestId, farmerItem.ClientRequestId });
        result.Results.Select(x => x.Type)
            .ShouldBe(new[] { SyncItemTypes.FarmerPayment, SyncItemTypes.PurchaseAdvance, SyncItemTypes.Farmer });
        foreach (var r in result.Results)
            r.Status.ShouldBe(SyncPushStatus.Created, r.ErrorCode);

        // Farmer được tạo thật.
        var farmerId = result.Results[2].ServerId!.Value;
        var farmer = await WithUnitOfWorkAsync(() => _farmerRepository.GetAsync(farmerId));
        farmer.FullName.ShouldBe("Nông dân đến sau");
        farmer.ClientRequestId.ShouldBe(farmerItem.ClientRequestId);

        // Thứ tự xử lý: Farmer trước, các item còn lại giữ thứ tự gửi.
        var ids = new HashSet<Guid> { farmerId, result.Results[0].ServerId!.Value, result.Results[1].ServerId!.Value };
        saved.Where(x => ids.Contains(x.Id)).Select(x => x.Type)
            .ShouldBe(new[] { SyncItemTypes.Farmer, SyncItemTypes.FarmerPayment, SyncItemTypes.PurchaseAdvance });
    }

    [Fact]
    public async Task Push_Farmer_Should_Encrypt_Phone_Like_Normal_Create()
    {
        const string phone = "0912345604";
        var result = await _sync.PushAsync(new SyncPushInput
        {
            Items = new List<SyncPushItemDto> { FarmerItem(NewRid(), "Nông dân PII", phone) }
        });
        result.Results[0].Status.ShouldBe(SyncPushStatus.Created, result.Results[0].ErrorCode);
        var id = result.Results[0].ServerId!.Value;

        string? rawPhone = null, rawHash = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await _dbProvider.GetDbContextAsync();
            rawPhone = (await db.Database
                .SqlQueryRaw<string>("SELECT \"PhoneNumber\" AS \"Value\" FROM \"AppFarmers\" WHERE \"Id\" = {0}", id)
                .ToListAsync()).SingleOrDefault();
            rawHash = (await db.Database
                .SqlQueryRaw<string>("SELECT \"PhoneHash\" AS \"Value\" FROM \"AppFarmers\" WHERE \"Id\" = {0}", id)
                .ToListAsync()).SingleOrDefault();
        });
        rawPhone.ShouldNotBeNull();
        rawPhone.ShouldStartWith("enc:v1:");
        rawPhone.ShouldNotContain(phone);
        rawHash.ShouldNotBeNull();

        var loaded = await WithUnitOfWorkAsync(() => _farmerRepository.GetAsync(id));
        loaded.PhoneNumber.ShouldBe(phone);
    }

    [Fact]
    public async Task Pull_Should_Return_Non_Cash_Threshold()
    {
        var result = await _sync.PullAsync(new SyncPullInput { Take = 1 });
        result.NonCashThresholdVnd.ShouldBe(CashPaymentWarning.DefaultThresholdVnd);
    }

    private async Task<PurchaseOrderDto> CreateOrderAsync(string orderNo)
    {
        var session = new CollectionSession(Guid.NewGuid(), null, "S-" + orderNo, "Phien test", DateTime.UtcNow, Guid.NewGuid())
        {
            Status = Arily.Enums.CollectionSessionStatus.Open
        };
        await WithUnitOfWorkAsync(() => _sessionRepository.InsertAsync(session));

        return await _orderAppService.CreateAsync(new CreatePurchaseOrderDto
        {
            SessionId = session.Id,
            FarmerId = Guid.NewGuid(),
            ProductId = Guid.NewGuid(),
            OrderNo = orderNo,
            PurchaseDate = DateTime.UtcNow,
            ExpectedQuantityKg = 100,
            UnitPrice = 12_500
        });
    }
}
