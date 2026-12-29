using System;
using System.Linq;
using System.Threading.Tasks;
using Arily.Enums;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;

namespace Arily.Collection;

/// <summary>
/// Dùng chung cho các AppService đụng tới chứng từ của đơn mua.
/// Thứ tự bắt buộc: lấy FarmerId (projection, không track) → khoá nông dân → mới đọc đơn,
/// để Status đọc ra không cũ hơn lúc có khoá.
/// </summary>
internal static class PurchaseOrderGuard
{
    /// <summary>Trả về FarmerId của đơn, hoặc null nếu không có đơn. Không đưa entity vào change tracker.</summary>
    public static async Task<Guid?> FindFarmerIdAsync(
        IRepository<PurchaseOrder, Guid> repository,
        IAsyncQueryableExecuter executer,
        Guid orderId)
    {
        var query = await repository.GetQueryableAsync();
        return await executer.FirstOrDefaultAsync(
            query.Where(x => x.Id == orderId).Select(x => (Guid?)x.FarmerId));
    }

    /// <summary>Tạo phiếu cân / tạm ứng: chỉ khi Draft hoặc Confirmed.</summary>
    public static void EnsureOpenForDocuments(PurchaseOrder order)
    {
        if (order.Status != PurchaseOrderStatus.Draft && order.Status != PurchaseOrderStatus.Confirmed)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderNotOpenForDocuments)
                .WithData("Status", order.Status);
    }

    /// <summary>Xoá chứng từ: chặn khi đơn đã Completed.</summary>
    public static void EnsureNotLocked(PurchaseOrder order)
    {
        if (order.Status == PurchaseOrderStatus.Completed)
            throw new BusinessException(ArilyDomainErrorCodes.PurchaseOrderLocked);
    }
}
