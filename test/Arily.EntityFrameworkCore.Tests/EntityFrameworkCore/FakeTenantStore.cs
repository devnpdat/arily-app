using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.MultiTenancy;

namespace Arily.EntityFrameworkCore;

/// <summary>
/// ITenantStore dùng cho test: tenant là Guid ngẫu nhiên do test tự tạo nên không có trong DB.
/// Mặc định mọi tenant coi như đang hoạt động; test gọi <see cref="Deactivate"/> / <see cref="MarkMissing"/> để giả lập
/// tenant ngừng hoạt động hoặc không còn.
/// </summary>
public class FakeTenantStore : ITenantStore
{
    private readonly ConcurrentDictionary<Guid, bool> _inactive = new();
    private readonly ConcurrentDictionary<Guid, bool> _missing = new();

    public void Deactivate(Guid tenantId) => _inactive[tenantId] = true;

    public void MarkMissing(Guid tenantId) => _missing[tenantId] = true;

    public void Reset()
    {
        _inactive.Clear();
        _missing.Clear();
    }

    public Task<TenantConfiguration?> FindAsync(string normalizedName) => Task.FromResult<TenantConfiguration?>(null);

    public Task<TenantConfiguration?> FindAsync(Guid id) => Task.FromResult(Find(id));

    public TenantConfiguration? Find(string normalizedName) => null;

    public TenantConfiguration? Find(Guid id)
    {
        if (_missing.ContainsKey(id))
            return null;
        return new TenantConfiguration(id, "test-" + id.ToString("N")) { IsActive = !_inactive.ContainsKey(id) };
    }

    public Task<IReadOnlyList<TenantConfiguration>> GetListAsync(bool includeDetails = false)
        => Task.FromResult<IReadOnlyList<TenantConfiguration>>(Array.Empty<TenantConfiguration>());
}
