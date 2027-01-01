using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Arily.Controllers.Plans;
using Arily.Plans;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>
/// Repo chưa có WebApplicationFactory/TestHost (package Mvc.Testing bản net9 không có trong cache, không được thêm package)
/// nên test policy ở mức unit: controller trả 404 khi tắt cờ, và cấu hình limiter từ chối request thứ (limit+1) cùng IP.
/// Middleware UseRateLimiter đổi lượt bị từ chối thành 429 nhờ RejectionStatusCode trong ArilyHttpApiHostModule.
/// </summary>
public class SignupPolicyTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] values)
    {
        var dict = new Dictionary<string, string?>();
        foreach (var (k, v) in values) dict[k] = v;
        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }

    private static SignupInput Input() => new()
    {
        CompanyName = "Test", Email = "a@example.com", Phone = "0912345678", Password = "1q2w3E*"
    };

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("abc")]
    public async Task Signup_Returns_404_And_Skips_Service_When_Flag_Is_Off(string? flag)
    {
        var service = Substitute.For<ISignupAppService>();
        var controller = new SignupController(service, Config(("App:Signup:Enabled", flag)));

        var result = await controller.SignupAsync(Input());

        result.ShouldBeOfType<NotFoundResult>();
        await service.DidNotReceiveWithAnyArgs().SignupAsync(default!);
    }

    [Fact]
    public async Task Signup_Calls_Service_When_Flag_Is_On()
    {
        var service = Substitute.For<ISignupAppService>();
        service.SignupAsync(Arg.Any<SignupInput>()).Returns(new SignupResultDto { TenantName = "t-1234" });
        var controller = new SignupController(service, Config(("App:Signup:Enabled", "true")));

        var result = await controller.SignupAsync(Input());

        result.ShouldBeOfType<OkObjectResult>();
        await service.Received(1).SignupAsync(Arg.Any<SignupInput>());
    }

    [Theory]
    [InlineData(null, SignupRateLimit.DefaultPermitLimit)]
    [InlineData("0", SignupRateLimit.DefaultPermitLimit)]
    [InlineData("-3", SignupRateLimit.DefaultPermitLimit)]
    [InlineData("12", 12)]
    public void PermitLimit_Reads_Config_With_Default(string? value, int expected)
    {
        SignupRateLimit.GetPermitLimit(Config(("App:Signup:RateLimitPerMinute", value))).ShouldBe(expected);
    }

    [Fact]
    public void Limiter_Rejects_Request_Over_Limit_Per_Ip_And_Keeps_Other_Ips_Separate()
    {
        const int limit = 3;
        var ipA = Context("203.0.113.10");
        var ipB = Context("203.0.113.20");

        var partitionA = SignupRateLimit.CreatePartition(ipA, limit);
        var partitionB = SignupRateLimit.CreatePartition(ipB, limit);
        partitionA.PartitionKey.ShouldBe("203.0.113.10");
        partitionB.PartitionKey.ShouldBe("203.0.113.20");

        using var limiterA = partitionA.Factory(partitionA.PartitionKey);
        using var limiterB = partitionB.Factory(partitionB.PartitionKey);

        for (var i = 0; i < limit; i++)
            limiterA.AttemptAcquire().IsAcquired.ShouldBeTrue();

        // Lượt thứ limit+1 trong cùng cửa sổ 1 phút bị từ chối → middleware trả 429. QueueLimit = 0 nên không chờ.
        limiterA.AttemptAcquire().IsAcquired.ShouldBeFalse();

        limiterB.AttemptAcquire().IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public void Requests_Without_Remote_Ip_Share_One_Bucket()
    {
        // Sau proxy mà không bật App:ForwardedHeaders thì mọi client dùng IP của proxy (hoặc "unknown"): chung một hạn mức.
        SignupRateLimit.CreatePartition(new DefaultHttpContext(), 5).PartitionKey.ShouldBe("unknown");
    }

    private static HttpContext Context(string ip)
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        return ctx;
    }
}
