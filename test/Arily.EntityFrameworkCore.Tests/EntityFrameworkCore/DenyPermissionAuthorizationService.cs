using System;
using System.Collections.Generic;
using Volo.Abp.Authorization;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Arily.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Arily.EntityFrameworkCore;

/// <summary>
/// Chỉ dùng trong test: giống AlwaysAllow, nhưng từ chối quyền Arily.Pii.ViewFullPhone khi cờ
/// <see cref="DenyViewFullPhone"/> bật (AsyncLocal, nên không ảnh hưởng test chạy song song).
/// </summary>
public class DenyPermissionAuthorizationService : IAbpAuthorizationService
{
    public IServiceProvider ServiceProvider { get; } = null!;

    public ClaimsPrincipal CurrentPrincipal { get; } = new();

    private static readonly AsyncLocal<bool> Deny = new();

    public static bool DenyViewFullPhone
    {
        get => Deny.Value;
        set => Deny.Value = value;
    }

    public Task<AuthorizationResult> AuthorizeAsync(
        ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
        => Task.FromResult(AuthorizationResult.Success());

    public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName)
    {
        if (DenyViewFullPhone && policyName == ArilyPermissions.Pii.ViewFullPhone)
            return Task.FromResult(AuthorizationResult.Failed());
        return Task.FromResult(AuthorizationResult.Success());
    }
}
