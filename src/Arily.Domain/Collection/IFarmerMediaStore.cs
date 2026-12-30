using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Arily.Collection;

/// <summary>
/// Nơi lưu ảnh/ghi âm của nông dân, truy cập theo khoá do server sinh. Repo không có ABP BlobStoring nên dùng interface riêng.
/// </summary>
public interface IFarmerMediaStore
{
    /// <summary>Lưu nội dung, trả về khoá mới (Guid dạng N).</summary>
    Task<string> SaveAsync(Stream content, CancellationToken cancellationToken = default);

    /// <summary>Mở tệp để đọc; trả null nếu khoá không hợp lệ hoặc không tồn tại.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Xoá tệp; khoá không hợp lệ hoặc không tồn tại thì bỏ qua.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}
