using System;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Arily.Notifications;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace Arily.Plans;

/// <summary>
/// Đăng ký tenant mới (W-15): tạo tenant, admin, seed, gói Trial. Cổng cờ App:Signup:Enabled và rate limit nằm ở controller/host.
/// Không có cổng thanh toán, không xác minh SĐT/email (chưa có ISignupVerification).
/// </summary>
[RemoteService(IsEnabled = false)]
[AllowAnonymous]
public class SignupAppService : ArilyAppService, ISignupAppService
{
    private readonly ITenantManager _tenantManager;
    private readonly ITenantRepository _tenantRepository;
    private readonly IDataSeeder _dataSeeder;
    private readonly IDataFilter _dataFilter;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IdentityUserManager _userManager;
    private readonly PlanLimitChecker _planLimitChecker;
    private readonly ITenantNormalizer _tenantNormalizer;

    public SignupAppService(
        ITenantManager tenantManager,
        ITenantRepository tenantRepository,
        IDataSeeder dataSeeder,
        IDataFilter dataFilter,
        IRepository<IdentityUser, Guid> userRepository,
        IdentityUserManager userManager,
        PlanLimitChecker planLimitChecker,
        ITenantNormalizer tenantNormalizer)
    {
        _tenantNormalizer = tenantNormalizer;
        _tenantManager = tenantManager;
        _tenantRepository = tenantRepository;
        _dataSeeder = dataSeeder;
        _dataFilter = dataFilter;
        _userRepository = userRepository;
        _userManager = userManager;
        _planLimitChecker = planLimitChecker;
    }

    [UnitOfWork]
    public virtual async Task<SignupResultDto> SignupAsync(SignupInput input)
    {
        var company = (input.CompanyName ?? string.Empty).Trim();
        var email = (input.Email ?? string.Empty).Trim();
        if (company.Length == 0 || company.Length > 128 || string.IsNullOrEmpty(input.Password))
            throw new BusinessException(ArilyDomainErrorCodes.SignupFieldInvalid);

        if (!PhoneNumberNormalizer.TryNormalize(input.Phone, out var phone))
            throw new BusinessException(ArilyDomainErrorCodes.SignupPhoneInvalid);

        if (!IsValidEmail(email))
            throw new BusinessException(ArilyDomainErrorCodes.SignupEmailInvalid);

        // Tìm trùng trên mọi tenant (tắt filter tenant). Phản hồi trùng chung một mã, không lộ trường nào đã dùng.
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var normalizedEmail = email.ToUpperInvariant();
            var query = await _userRepository.GetQueryableAsync();
            var exists = await AsyncExecuter.AnyAsync(
                query.Where(u => u.PhoneNumber == phone || u.NormalizedEmail == normalizedEmail));
            if (exists)
                throw new BusinessException(ArilyDomainErrorCodes.SignupAlreadyRegistered);
        }

        var tenantName = await GenerateTenantNameAsync(company);
        var tenant = await _tenantManager.CreateAsync(tenantName);
        await _tenantRepository.InsertAsync(tenant, autoSave: true);

        await _planLimitChecker.SetPlanAsync(tenant.Id, ArilyPlans.Trial);

        using (CurrentTenant.Change(tenant.Id, tenant.Name))
        {
            try
            {
                await _dataSeeder.SeedAsync(
                    new DataSeedContext(tenant.Id)
                        .WithProperty(IdentityDataSeedContributor.AdminEmailPropertyName, email)
                        .WithProperty(IdentityDataSeedContributor.AdminPasswordPropertyName, input.Password));
            }
            catch (AbpIdentityResultException)
            {
                // Ném lại BusinessException để UoW rollback cả tenant vừa tạo.
                throw new BusinessException(ArilyDomainErrorCodes.SignupPasswordInvalid);
            }

            var admin = await _userManager.FindByNameAsync(IdentityDataSeedContributor.AdminUserNameDefaultValue)
                ?? throw new BusinessException(ArilyDomainErrorCodes.SignupFieldInvalid);
            var phoneResult = await _userManager.SetPhoneNumberAsync(admin, phone);
            if (!phoneResult.Succeeded)
                throw new BusinessException(ArilyDomainErrorCodes.SignupPhoneInvalid); // không trả chi tiết lỗi Identity ra ngoài
        }

        return new SignupResultDto
        {
            TenantName = tenant.Name,
            AdminUserName = IdentityDataSeedContributor.AdminUserNameDefaultValue,
            Plan = ArilyPlans.Trial.Name
        };
    }

    private async Task<string> GenerateTenantNameAsync(string company)
    {
        var slug = Slugify(company);
        for (var i = 0; i < 20; i++)
        {
            var candidate = $"{slug}-{Random.Shared.Next(1000, 10000)}";
            if (await _tenantRepository.FindByNameAsync(_tenantNormalizer.NormalizeName(candidate)) == null)
                return candidate;
        }

        throw new BusinessException(ArilyDomainErrorCodes.SignupFieldInvalid);
    }

    private static string Slugify(string text)
    {
        var d = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(c == 'đ' || c == 'Đ' ? 'd' : c);
        }

        var slug = Regex.Replace(sb.ToString().ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 40) slug = slug[..40].Trim('-');
        return slug.Length == 0 ? "tenant" : slug;
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length == 0 || email.Length > 256) return false;
        try { return new MailAddress(email).Address == email; }
        catch (FormatException) { return false; }
    }
}
