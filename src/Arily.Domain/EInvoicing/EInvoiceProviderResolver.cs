using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Arily.EInvoicing;

/// <summary>
/// Chọn provider HĐĐT theo cấu hình <c>App:EInvoice:Provider</c>.
/// Chưa cấu hình: Development/Test dùng Fake; mọi môi trường khác ném lỗi (không tự bật Fake ở Production).
/// </summary>
public class EInvoiceProviderResolver : ITransientDependency
{
    public const string ConfigKey = "App:EInvoice:Provider";

    private readonly IReadOnlyList<IEInvoiceProvider> _providers;
    private readonly IConfiguration _configuration;
    private readonly IAbpHostEnvironment _environment;

    public EInvoiceProviderResolver(
        IEnumerable<IEInvoiceProvider> providers,
        IConfiguration configuration,
        IAbpHostEnvironment environment)
    {
        _providers = providers.ToList();
        _configuration = configuration;
        _environment = environment;
    }

    /// <summary>Provider để phát hành hoá đơn mới.</summary>
    public IEInvoiceProvider Resolve()
    {
        var name = _configuration[ConfigKey];
        if (string.IsNullOrWhiteSpace(name))
        {
            if (!IsDevOrTest())
                throw new BusinessException(ArilyDomainErrorCodes.EInvoiceProviderNotConfigured);
            name = FakeEInvoiceProvider.ProviderName;
        }

        return ResolveByName(name.Trim());
    }

    /// <summary>Provider theo tên, dùng cho hoá đơn đã có (huỷ hoá đơn phải đi qua đúng nơi đã phát hành).</summary>
    public IEInvoiceProvider ResolveByName(string name)
    {
        var provider = _providers.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (provider == null)
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceProviderNotConfigured);

        if (provider is FakeEInvoiceProvider && !IsFakeAllowed())
            throw new BusinessException(ArilyDomainErrorCodes.EInvoiceProviderNotConfigured);

        return provider;
    }

    private bool IsFakeAllowed()
        => IsDevOrTest()
           || string.Equals(_configuration[ConfigKey]?.Trim(), FakeEInvoiceProvider.ProviderName, StringComparison.OrdinalIgnoreCase);

    private bool IsDevOrTest()
        => string.Equals(_environment.EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase)
           || string.Equals(_environment.EnvironmentName, "Test", StringComparison.OrdinalIgnoreCase);
}
