using System;
using System.Threading.Tasks;
using Arily.Enums;

namespace Arily.Consents;

/// <summary>Cổng duy nhất kiểm tra consent trước khi gửi tin hoặc cấp link (AC-03).</summary>
public interface IConsentChecker
{
    /// <summary>
    /// Nông dân (của tenant hiện tại) có consent còn hiệu lực cho đúng (mục đích, kênh) không.
    /// Khớp chính xác kênh; consent kênh <see cref="ConsentChannel.Any"/> không tự áp cho kênh khác.
    /// </summary>
    Task<bool> HasConsentAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel);
}
