using System;
using System.Threading.Tasks;

namespace Arily.Privacy;

/// <summary>Các bảng có cột PII mã hoá bằng <see cref="IPiiProtector"/> (qua EF value converter).</summary>
public enum PiiEncryptedTable
{
    /// <summary>AppFarmers: PhoneNumber, Address, Latitude, Longitude.</summary>
    Farmers,

    /// <summary>AppCustomers: PhoneNumber, Address.</summary>
    Customers,

    /// <summary>AppFarmerGardens: Latitude, Longitude, BoundaryGeoJson.</summary>
    FarmerGardens
}

/// <summary>
/// Truy cập cột thô cho job mã hoá lại PII sau khi xoay khoá (W-06). Cài đặt ở tầng EF.
/// Bản ghi "cũ" = có ít nhất một cột PII dạng <c>enc:v1:</c> mà không bắt đầu bằng <c>enc:v1:&lt;kid hiện tại&gt;:</c>.
/// Bộ lọc tenant và soft-delete bị bỏ qua. Không đụng PhoneHash (blind index).
/// </summary>
public interface IPiiReEncryptionRepository
{
    /// <summary>Đếm bản ghi còn cột PII mang kid khác <paramref name="currentKeyId"/>.</summary>
    Task<long> CountStaleAsync(PiiEncryptedTable table, string currentKeyId);

    /// <summary>
    /// Mã hoá lại tối đa <paramref name="batchSize"/> bản ghi cũ có Id &gt; <paramref name="afterId"/>, theo Id tăng dần.
    /// Trả số bản ghi đã ghi và Id cuối của lô (null nếu hết).
    /// </summary>
    Task<(int Rewritten, Guid? LastId)> ReEncryptBatchAsync(
        PiiEncryptedTable table, string currentKeyId, Guid? afterId, int batchSize);
}
