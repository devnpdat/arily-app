using System;
using System.Collections.Generic;
using System.Linq;
using Arily.FarmerLinks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P1-03d: kiểm tra cấu hình bảo mật của trang /f/{token} không cần dựng host.</summary>
public class FarmerPortalSecurityTests
{
    [Fact]
    public void AppService_Disables_Auditing()
    {
        // Host test không bật audit log nên kiểm thuộc tính bằng reflection: token không được vào audit log.
        typeof(FarmerPortalAppService).GetCustomAttributes(typeof(DisableAuditingAttribute), inherit: true)
            .ShouldNotBeEmpty();
    }

    private sealed class FakeEnv : IAbpHostEnvironment
    {
        public string ApplicationName { get; set; } = "Test";
        public string? EnvironmentName { get; set; }
    }

    private static IConfiguration Config(string? key)
    {
        var values = new Dictionary<string, string?>();
        if (key != null)
            values["Arily:Pii:HmacKey"] = key;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void IpHasher_Without_Key_Throws_Outside_Dev_And_Test(string environment)
    {
        Should.Throw<InvalidOperationException>(() =>
            new IpHasher(Config(null), NullLogger<IpHasher>.Instance, new FakeEnv { EnvironmentName = environment }));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Test")]
    public void IpHasher_Without_Key_Uses_Dev_Key_In_Dev_And_Test(string environment)
    {
        var hasher = new IpHasher(Config(null), NullLogger<IpHasher>.Instance, new FakeEnv { EnvironmentName = environment });
        hasher.Hash("203.0.113.7").ShouldNotBeNull().ShouldNotContain("203.0.113.7");
    }

    [Fact]
    public void IpHasher_With_Key_Works_In_Production()
    {
        var hasher = new IpHasher(Config("a-real-key"), NullLogger<IpHasher>.Instance, new FakeEnv { EnvironmentName = "Production" });
        hasher.Hash("203.0.113.7").ShouldNotBeNull();
        hasher.Hash(" ").ShouldBeNull();
    }
}
