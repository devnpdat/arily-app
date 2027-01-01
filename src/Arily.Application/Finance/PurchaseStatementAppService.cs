using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arily.Collection;
using Arily.Crm;
using Arily.Catalog;
using Arily.Enums;
using Arily.Finance.PurchaseStatements;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;

namespace Arily.Finance;

/// <summary>
/// P2-02: bảng kê thu mua không hoá đơn (02/TNDN). Một đơn thuộc tối đa một bảng kê đã khoá nhờ cột
/// PurchaseStatementLine.LockedPurchaseOrderId + unique index lọc NOT NULL (xem EF mapping).
/// </summary>
[RemoteService(IsEnabled = false)]
[Authorize(ArilyPermissions.PurchaseStatements.Default)]
public class PurchaseStatementAppService : ArilyAppService, IPurchaseStatementAppService
{
    private readonly IRepository<PurchaseStatement, Guid> _repository;
    private readonly IRepository<PurchaseStatementLine, Guid> _lineRepository;
    private readonly IRepository<PurchaseOrder, Guid> _orderRepository;
    private readonly IRepository<PurchaseOrderDetail, Guid> _detailRepository;
    private readonly IRepository<WeighingTicket, Guid> _ticketRepository;
    private readonly IRepository<Farmer, Guid> _farmerRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly PurchaseStatementManager _manager;

    public PurchaseStatementAppService(
        IRepository<PurchaseStatement, Guid> repository,
        IRepository<PurchaseStatementLine, Guid> lineRepository,
        IRepository<PurchaseOrder, Guid> orderRepository,
        IRepository<PurchaseOrderDetail, Guid> detailRepository,
        IRepository<WeighingTicket, Guid> ticketRepository,
        IRepository<Farmer, Guid> farmerRepository,
        IRepository<Product, Guid> productRepository,
        PurchaseStatementManager manager)
    {
        _repository = repository;
        _lineRepository = lineRepository;
        _orderRepository = orderRepository;
        _detailRepository = detailRepository;
        _ticketRepository = ticketRepository;
        _farmerRepository = farmerRepository;
        _productRepository = productRepository;
        _manager = manager;
    }

    public async Task<PurchaseStatementDto> GetAsync(Guid id)
    {
        var entity = await GetEntityAsync(id);
        return await ToDtoAsync(entity, includeLines: true);
    }

    public async Task<PagedResultDto<PurchaseStatementDto>> GetListAsync(GetPurchaseStatementListInput input)
    {
        var query = await _repository.GetQueryableAsync();
        if (input.Status.HasValue)
            query = query.Where(x => x.Status == input.Status.Value);

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime).Skip(input.SkipCount).Take(Math.Clamp(input.MaxResultCount, 1, 200)));

        var dtos = new List<PurchaseStatementDto>();
        foreach (var item in items)
            dtos.Add(await ToDtoAsync(item, includeLines: false));
        return new PagedResultDto<PurchaseStatementDto>(total, dtos);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task<PurchaseStatementDto> CreateAsync(CreatePurchaseStatementDto input)
    {
        PurchaseStatement.ValidateRange(input.PeriodFrom, input.PeriodTo);
        var lines = await BuildLinesAsync(Guid.Empty, input.PeriodFrom, input.PeriodTo);

        var no = await _manager.NextNoAsync();
        var entity = new PurchaseStatement(
            GuidGenerator.Create(), CurrentTenant.Id, no, input.PeriodFrom, input.PeriodTo,
            input.PlaceOfPurchase, CurrentUser.Id, CurrentUser.Name ?? CurrentUser.UserName);

        await _repository.InsertAsync(entity, autoSave: true);
        await ReplaceLinesAsync(entity, lines);
        return await ToDtoAsync(entity, includeLines: true);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task<PurchaseStatementDto> RegenerateAsync(Guid id, CreatePurchaseStatementDto input)
    {
        var entity = await GetEntityAsync(id);
        entity.EnsureDraft();
        entity.UpdateHeader(input.PeriodFrom, input.PeriodTo, input.PlaceOfPurchase);

        var lines = await BuildLinesAsync(entity.Id, input.PeriodFrom, input.PeriodTo);
        await ReplaceLinesAsync(entity, lines);
        return await ToDtoAsync(entity, includeLines: true);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Create)]
    public async Task DeleteAsync(Guid id)
    {
        var entity = await GetEntityAsync(id);
        entity.EnsureDraft();

        var lines = await AsyncExecuter.ToListAsync(
            (await _lineRepository.GetQueryableAsync()).Where(x => x.StatementId == id));
        if (lines.Count > 0)
            await _lineRepository.DeleteManyAsync(lines);
        await _repository.DeleteAsync(entity, autoSave: true);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Lock)]
    public async Task<PurchaseStatementDto> LockAsync(Guid id)
    {
        var entity = await GetEntityAsync(id);
        entity.EnsureDraft();

        var lines = await AsyncExecuter.ToListAsync(
            (await _lineRepository.GetQueryableAsync()).Where(x => x.StatementId == id));
        if (lines.Count == 0)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementNoOrders);

        // Kiểm tra trước để báo lỗi rõ; unique index vẫn là chốt chặn nếu hai request khoá cùng lúc.
        var orderIds = lines.Select(x => x.PurchaseOrderId).ToList();
        var taken = await LockedOrderIdsAsync(orderIds);
        if (taken.Count > 0)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementOrderAlreadyLocked);

        foreach (var line in lines)
            line.MarkLocked();
        entity.Lock(Clock.Now);

        try
        {
            await _lineRepository.UpdateManyAsync(lines);
            await _repository.UpdateAsync(entity, autoSave: true);
        }
        catch (Exception ex) when (IsDbUpdateException(ex))
        {
            // Vi phạm unique (TenantId, LockedPurchaseOrderId) do request khác vừa khoá cùng đơn.
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementOrderAlreadyLocked, innerException: ex);
        }

        return await ToDtoAsync(entity, includeLines: true);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Export)]
    public async Task<IRemoteStreamContent> ExportCsvAsync(Guid id)
    {
        await EnsureCanExportAsync();
        var dto = await GetAsync(id);
        return PurchaseStatementExporter.ToCsv(dto);
    }

    [Authorize(ArilyPermissions.PurchaseStatements.Export)]
    public async Task<IRemoteStreamContent> ExportHtmlAsync(Guid id, PurchaseStatementBuyerInfo? buyer)
    {
        var dto = await GetAsync(id);
        return PurchaseStatementExporter.ToHtml(dto, buyer);
    }

    // ---- nội bộ ----

    // Application không tham chiếu EF Core nên nhận diện theo tên kiểu trong chuỗi InnerException (cùng mẫu FarmerPaymentIntentAppService).
    private static bool IsDbUpdateException(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.GetType().Name == "DbUpdateException")
                return true;
        return false;
    }

    private async Task<PurchaseStatement> GetEntityAsync(Guid id)
    {
        var query = (await _repository.GetQueryableAsync()).Where(x => x.Id == id);
        var entity = await AsyncExecuter.FirstOrDefaultAsync(query);
        return entity ?? throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementNotFound);
    }

    private async Task<List<Guid>> LockedOrderIdsAsync(List<Guid> orderIds)
    {
        var query = (await _lineRepository.GetQueryableAsync())
            .Where(x => x.LockedPurchaseOrderId != null && orderIds.Contains(x.PurchaseOrderId))
            .Select(x => x.PurchaseOrderId);
        return await AsyncExecuter.ToListAsync(query);
    }

    /// <summary>[00:00 ngày from giờ VN, 00:00 ngày to+1 giờ VN) đổi sang UTC.</summary>
    internal static (DateTime StartUtc, DateTime EndUtc) ToUtcRange(DateOnly from, DateOnly to)
    {
        var start = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) - VietnamDate.Offset;
        var end = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) - VietnamDate.Offset;
        return (start, end);
    }

    /// <summary>
    /// Đơn Confirmed/Completed trong kỳ (giờ VN) chưa nằm trong bảng kê đã khoá, mỗi đơn một dòng.
    /// Số lượng/thành tiền ưu tiên số thực cân (tổng PayableWeightKg các phiếu cân); đơn không có phiếu thì lấy chi tiết đơn,
    /// không có nữa thì dùng ExpectedQuantityKg và GrossAmount (hoặc SL × đơn giá).
    /// </summary>
    private async Task<List<PurchaseStatementLine>> BuildLinesAsync(Guid statementId, DateOnly from, DateOnly to)
    {
        var (startUtc, endUtc) = ToUtcRange(from, to);

        var lockedIds = (await _lineRepository.GetQueryableAsync())
            .Where(x => x.LockedPurchaseOrderId != null)
            .Select(x => x.PurchaseOrderId);

        var orderQuery = (await _orderRepository.GetQueryableAsync())
            .Where(x => (x.Status == PurchaseOrderStatus.Confirmed || x.Status == PurchaseOrderStatus.Completed)
                        && x.PurchaseDate >= startUtc && x.PurchaseDate < endUtc
                        && !lockedIds.Contains(x.Id))
            .OrderBy(x => x.PurchaseDate).ThenBy(x => x.OrderNo)
            .Take(PurchaseStatement.MaxLines + 1);
        var orders = await AsyncExecuter.ToListAsync(orderQuery);

        if (orders.Count == 0)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementNoOrders);
        if (orders.Count > PurchaseStatement.MaxLines)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseStatementTooManyLines);

        var orderIds = orders.Select(x => x.Id).ToList();
        var farmerIds = orders.Select(x => x.FarmerId).Distinct().ToList();
        var productIds = orders.Select(x => x.ProductId).Distinct().ToList();

        var farmers = (await AsyncExecuter.ToListAsync(
            (await _farmerRepository.GetQueryableAsync()).Where(x => farmerIds.Contains(x.Id))))
            .ToDictionary(x => x.Id);
        var products = (await AsyncExecuter.ToListAsync(
            (await _productRepository.GetQueryableAsync()).Where(x => productIds.Contains(x.Id))))
            .ToDictionary(x => x.Id);
        // Phiếu cân (chưa xoá) của mọi đơn trong kỳ, lấy một lần; repository đã lọc xoá mềm và tenant.
        var tickets = (await AsyncExecuter.ToListAsync(
            (await _ticketRepository.GetQueryableAsync()).Where(x => orderIds.Contains(x.PurchaseOrderId))))
            .GroupBy(x => x.PurchaseOrderId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var details = (await AsyncExecuter.ToListAsync(
            (await _detailRepository.GetQueryableAsync()).Where(x => orderIds.Contains(x.PurchaseOrderId))))
            .GroupBy(x => x.PurchaseOrderId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var lines = new List<PurchaseStatementLine>();
        var no = 0;
        foreach (var o in orders)
        {
            decimal qty, amount, price;
            if (tickets.TryGetValue(o.Id, out var ts) && ts.Count > 0)
            {
                // Số thực cân: cùng cách ghi sổ công nợ (WeighingTicketAppService): làm tròn từng phiếu.
                qty = ts.Sum(t => t.PayableWeightKg);
                price = o.UnitPrice;
                amount = ts.Sum(t => VndMoney.Round(t.PayableWeightKg * o.UnitPrice));
            }
            else if (details.TryGetValue(o.Id, out var ds) && ds.Count > 0)
            {
                qty = ds.Sum(d => d.QuantityKg);
                amount = VndMoney.Round(ds.Sum(d => d.Amount));
                price = qty > 0 ? VndMoney.Round(amount / qty) : o.UnitPrice;
            }
            else
            {
                qty = o.ExpectedQuantityKg;
                price = o.UnitPrice;
                amount = o.GrossAmount > 0 ? VndMoney.Round(o.GrossAmount) : VndMoney.Round(qty * price);
            }

            farmers.TryGetValue(o.FarmerId, out var farmer);
            products.TryGetValue(o.ProductId, out var product);
            var vnDate = VietnamDate.Today(o.PurchaseDate);

            lines.Add(new PurchaseStatementLine(
                GuidGenerator.Create(), CurrentTenant.Id, statementId, ++no, o.Id, vnDate,
                farmer?.FullName ?? string.Empty, farmer?.Address, product?.Name ?? string.Empty,
                qty, price, amount));
        }

        return lines;
    }

    private async Task ReplaceLinesAsync(PurchaseStatement entity, List<PurchaseStatementLine> newLines)
    {
        var old = await AsyncExecuter.ToListAsync(
            (await _lineRepository.GetQueryableAsync()).Where(x => x.StatementId == entity.Id));
        if (old.Count > 0)
            await _lineRepository.DeleteManyAsync(old);

        // BuildLinesAsync chạy trước khi biết Id bảng kê khi tạo mới, nên gán lại bằng cách dựng dòng mới.
        var lines = newLines.Select(l => new PurchaseStatementLine(
            GuidGenerator.Create(), CurrentTenant.Id, entity.Id, l.LineNo, l.PurchaseOrderId, l.PurchaseDate,
            l.SellerName, l.SellerAddress, l.ItemName, l.QuantityKg, l.UnitPrice, l.Amount)).ToList();

        await _lineRepository.InsertManyAsync(lines);
        entity.SetTotal(lines.Sum(x => x.Amount));
        await _repository.UpdateAsync(entity, autoSave: true);
    }

    private async Task<PurchaseStatementDto> ToDtoAsync(PurchaseStatement e, bool includeLines)
    {
        var lineQuery = (await _lineRepository.GetQueryableAsync()).Where(x => x.StatementId == e.Id);
        var dto = new PurchaseStatementDto
        {
            Id = e.Id,
            No = e.No,
            PeriodFrom = e.PeriodFrom,
            PeriodTo = e.PeriodTo,
            Status = e.Status,
            PlaceOfPurchase = e.PlaceOfPurchase,
            PreparedByUserId = e.PreparedByUserId,
            PreparedByName = e.PreparedByName,
            TotalAmount = e.TotalAmount,
            LockedAt = e.LockedAt,
            CreationTime = e.CreationTime
        };

        if (includeLines)
        {
            var lines = await AsyncExecuter.ToListAsync(lineQuery.OrderBy(x => x.LineNo));
            dto.Lines = lines.Select(l => new PurchaseStatementLineDto
            {
                LineNo = l.LineNo,
                PurchaseOrderId = l.PurchaseOrderId,
                PurchaseDate = l.PurchaseDate,
                SellerName = l.SellerName,
                SellerAddress = l.SellerAddress,
                ItemName = l.ItemName,
                QuantityKg = l.QuantityKg,
                UnitPrice = l.UnitPrice,
                Amount = l.Amount
            }).ToList();
            dto.LineCount = lines.Count;
        }
        else
        {
            dto.LineCount = await AsyncExecuter.CountAsync(lineQuery);
        }

        return dto;
    }
}
