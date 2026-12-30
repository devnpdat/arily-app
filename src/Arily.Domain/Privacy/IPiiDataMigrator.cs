using System;
using System.Threading.Tasks;

namespace Arily.Privacy;

/// <summary>
/// Ghi lại các dòng Farmer/Customer còn lưu SĐT/địa chỉ dạng rõ để chúng được mã hoá và có PhoneHash (P1-11).
/// Cài đặt nằm ở tầng EF vì cần truy cập cột thô. Bộ lọc tenant và soft-delete bị bỏ qua.
/// </summary>
public interface IPiiDataMigrator
{
    /// <summary>Xử lý tối đa <paramref name="batchSize"/> Farmer có Id &gt; <paramref name="afterId"/>. Trả số dòng đã ghi và Id cuối của lô (null nếu hết).</summary>
    Task<(int Rewritten, Guid? LastId)> RewriteFarmersBatchAsync(Guid? afterId, int batchSize);

    Task<(int Rewritten, Guid? LastId)> RewriteCustomersBatchAsync(Guid? afterId, int batchSize);

    /// <summary>P1-11c: mã hoá toạ độ tâm và polygon vườn còn dạng rõ.</summary>
    Task<(int Rewritten, Guid? LastId)> RewriteGardensBatchAsync(Guid? afterId, int batchSize);
}
