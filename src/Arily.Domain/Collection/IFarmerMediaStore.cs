using System;
using System.Collections.Generic;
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

    /// <summary>
    /// Liệt kê các tệp hợp lệ (đúng định dạng khoá của store) trong thư mục gốc, kèm thời điểm ghi cuối (UTC).
    /// Bỏ qua mọi mục khác (thư mục con, tên lạ). Dùng cho việc dọn tệp mồ côi.
    /// </summary>
    Task<IReadOnlyList<FarmerMediaFileInfo>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>Khoá tệp và thời điểm ghi cuối (UTC) của tệp trong <see cref="IFarmerMediaStore"/>.</summary>
public sealed record FarmerMediaFileInfo(string Key, DateTime LastModifiedUtc);
