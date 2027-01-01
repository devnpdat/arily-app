using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Authorization.Permissions;
using IdentityOptions = Microsoft.AspNetCore.Identity.IdentityOptions;

namespace Arily.Plans;

/// <summary>
/// Thay IdentityUserAppService của ABP để chặn tạo người dùng vượt MaxUsers của gói (W-15). Host được miễn.
/// Chỉ chặn đường tạo qua app service; seed admin và Account Register không đi qua đây.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IIdentityUserAppService), typeof(IdentityUserAppService), typeof(ArilyIdentityUserAppService))]
public class ArilyIdentityUserAppService : IdentityUserAppService
{
    private readonly PlanLimitChecker _planLimitChecker;

    public ArilyIdentityUserAppService(
        IdentityUserManager userManager,
        IIdentityUserRepository userRepository,
        IIdentityRoleRepository roleRepository,
        IOptions<IdentityOptions> identityOptions,
        IPermissionChecker permissionChecker,
        PlanLimitChecker planLimitChecker)
        : base(userManager, userRepository, roleRepository, identityOptions, permissionChecker)
    {
        _planLimitChecker = planLimitChecker;
    }

    public override async Task<IdentityUserDto> CreateAsync(IdentityUserCreateDto input)
    {
        await _planLimitChecker.EnsureCanAddUserAsync();
        return await base.CreateAsync(input);
    }
}
