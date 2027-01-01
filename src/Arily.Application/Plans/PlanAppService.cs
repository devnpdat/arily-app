using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.TenantManagement;

namespace Arily.Plans;

[RemoteService(IsEnabled = false)]
public class PlanAppService : ArilyAppService, IPlanAppService
{
    private readonly PlanLimitChecker _checker;
    private readonly ITenantRepository _tenantRepository;

    public PlanAppService(PlanLimitChecker checker, ITenantRepository tenantRepository)
    {
        _checker = checker;
        _tenantRepository = tenantRepository;
    }

    public async Task<PlanDto> GetCurrentAsync()
    {
        var plan = await _checker.GetCurrentAsync();
        var dto = ToDto(plan);
        dto.UsedUsers = await _checker.CountUsersAsync();
        dto.UsedTicketsThisMonth = await _checker.CountTicketsThisMonthAsync();
        return dto;
    }

    public async Task<PlanDto> SetTenantPlanAsync(Guid id, SetTenantPlanInput input)
    {
        if (CurrentTenant.Id != null)
            throw new BusinessException(ArilyDomainErrorCodes.PlanHostOnly);

        await AuthorizationService.CheckAsync(TenantManagementPermissions.Tenants.ManageFeatures);

        var preset = ArilyPlans.Find(input.Plan)
            ?? throw new BusinessException(ArilyDomainErrorCodes.PlanNotFound);

        var tenant = await _tenantRepository.FindAsync(id)
            ?? throw new BusinessException(ArilyDomainErrorCodes.PlanTenantNotFound);

        await _checker.SetPlanAsync(tenant.Id, preset);

        return new PlanDto
        {
            Plan = preset.Name,
            MaxUsers = preset.MaxUsers,
            MaxPurchaseTicketsPerMonth = preset.MaxPurchaseTicketsPerMonth,
            MaxDevices = preset.MaxDevices,
            ExcelExport = preset.ExcelExport,
            IsHost = false
        };
    }

    private static PlanDto ToDto(PlanSnapshot p) => new()
    {
        Plan = p.Plan,
        MaxUsers = p.MaxUsers,
        MaxPurchaseTicketsPerMonth = p.MaxPurchaseTicketsPerMonth,
        MaxDevices = p.MaxDevices,
        ExcelExport = p.ExcelExport,
        IsHost = p.IsHost
    };
}
