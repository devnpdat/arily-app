using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.Account;
using Volo.Abp.Account.Emailing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using IdentityOptions = Microsoft.AspNetCore.Identity.IdentityOptions;

namespace Arily.Plans;

/// <summary>
/// Thay AccountAppService của ABP (POST api/account/register) để tự đăng ký cũng bị chặn theo MaxUsers của gói (W-15).
/// Host được miễn. Seed admin khi signup không đi qua đây (tenant mới chưa có user nào).
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(Volo.Abp.Account.IAccountAppService), typeof(Volo.Abp.Account.AccountAppService), typeof(ArilyRegisterAccountAppService))]
public class ArilyRegisterAccountAppService : Volo.Abp.Account.AccountAppService
{
    private readonly PlanLimitChecker _planLimitChecker;

    public ArilyRegisterAccountAppService(
        IdentityUserManager userManager,
        IIdentityRoleRepository roleRepository,
        IAccountEmailer accountEmailer,
        IdentitySecurityLogManager identitySecurityLogManager,
        IOptions<IdentityOptions> identityOptions,
        PlanLimitChecker planLimitChecker)
        : base(userManager, roleRepository, accountEmailer, identitySecurityLogManager, identityOptions)
    {
        _planLimitChecker = planLimitChecker;
    }

    public override async Task<IdentityUserDto> RegisterAsync(RegisterDto input)
    {
        await _planLimitChecker.EnsureCanAddUserAsync();
        return await base.RegisterAsync(input);
    }
}
