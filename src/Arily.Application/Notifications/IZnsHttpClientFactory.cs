using System;
using System.Net.Http;
using Volo.Abp.DependencyInjection;

namespace Arily.Notifications;

/// <summary>
/// Thay cho IHttpClientFactory (Microsoft.Extensions.Http chưa được tham chiếu, không được thêm NuGet).
/// Test thay thế bằng bản trả HttpClient với HttpMessageHandler giả.
/// </summary>
public interface IZnsHttpClientFactory
{
    HttpClient CreateClient();
}

public class DefaultZnsHttpClientFactory : IZnsHttpClientFactory, ISingletonDependency
{
    // Dùng chung một handler (SocketsHttpHandler có pool kết nối, tự làm mới DNS theo PooledConnectionLifetime).
    private static readonly SocketsHttpHandler SharedHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    public HttpClient CreateClient()
        => new(SharedHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
}
