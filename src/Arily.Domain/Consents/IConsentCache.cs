using System;
using System.Threading.Tasks;
using Arily.Enums;

namespace Arily.Consents;

/// <summary>
/// Cache kết quả HasConsent (TTL ≤ 60 giây, triển khai ở tầng Application bằng Redis). Mọi hàm không được ném lỗi:
/// Redis hỏng thì coi như cache miss để người gọi đọc DB.
/// Key gồm tenantId, farmerId, purpose, channel; không chứa SĐT hay dữ liệu cá nhân thô.
/// </summary>
public interface IConsentCache
{
    Task<bool?> TryGetAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel);

    Task SetAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel, bool hasConsent);

    Task InvalidateAsync(Guid? tenantId, Guid farmerId, ConsentPurpose purpose, ConsentChannel channel);
}
