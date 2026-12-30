using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Arily.Enums;
using Arily.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class SmsBrandnameSenderTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public string? Body { get; private set; }
        public HttpRequestMessage? Request { get; private set; }
        public int Calls { get; private set; }

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return _respond(request);
        }
    }

    private sealed class FakeFactory : IZnsHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public FakeFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient() => new(_handler, disposeHandler: false);
    }

    private sealed class FakeEnv : IAbpHostEnvironment
    {
        public string? EnvironmentName { get; set; } = "Production";
    }

    private static readonly Guid OutboxId = Guid.NewGuid();

    private static HttpResponseMessage Json(HttpStatusCode code, string json)
        => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static Dictionary<string, string?> FullConfig() => new()
    {
        ["App:Sms:Provider"] = "esms",
        ["App:Sms:Esms:ApiKey"] = "test-api-key",
        ["App:Sms:Esms:SecretKey"] = "test-secret-key",
        ["App:Sms:Esms:Brandname"] = "ARILY",
        ["App:Sms:Esms:Sandbox"] = "true"
    };

    private static SmsBrandnameSender Create(FakeHandler handler, Dictionary<string, string?>? config = null, string env = "Production")
        => new(
            new FakeFactory(handler),
            new ConfigurationBuilder().AddInMemoryCollection(config ?? FullConfig()).Build(),
            new FakeEnv { EnvironmentName = env },
            NullLogger<SmsBrandnameSender>.Instance);

    private static NotificationMessage Message() => new(
        OutboxId, "+84912345678", NotificationOutbox.TemplatePriceAlertV1, 1,
        new Dictionary<string, string>
        {
            ["trader_name"] = "Thương lái Bảy",
            ["product_name"] = "Sầu riêng",
            ["price"] = "45.500 đ/kg",
            ["effective_date"] = "30/12/2026"
        },
        new string('k', 100));

    [Fact]
    public async Task Code_100_Is_Success_And_Request_Is_Correct()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"100\",\"SMSID\":\"sms-1\"}"));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeTrue($"{result.Failure} {result.ProviderCode}");
        result.ProviderMessageId.ShouldBe("sms-1");
        result.ProviderCode.ShouldBe("100");
        handler.Request!.Method.ShouldBe(HttpMethod.Post);
        handler.Request.RequestUri!.AbsoluteUri.ShouldBe(SmsBrandnameSender.DefaultEndpoint);

        using var doc = JsonDocument.Parse(handler.Body!);
        var root = doc.RootElement;
        root.GetProperty("ApiKey").GetString().ShouldBe("test-api-key");
        root.GetProperty("SecretKey").GetString().ShouldBe("test-secret-key");
        root.GetProperty("Phone").GetString().ShouldBe("84912345678");
        root.GetProperty("Brandname").GetString().ShouldBe("ARILY");
        root.GetProperty("SmsType").GetString().ShouldBe("2");
        root.GetProperty("IsUnicode").GetString().ShouldBe("1");
        root.GetProperty("Sandbox").GetString().ShouldBe("1");
        root.GetProperty("RequestId").GetString().ShouldBe(OutboxId.ToString("N"));
        root.GetProperty("Content").GetString()!.ShouldContain("Sầu riêng");
    }

    [Fact]
    public async Task Code_124_Duplicate_RequestId_Is_Treated_As_Sent()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"124\",\"ErrorMessage\":\"Trung RequestId\"}"));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeTrue();
        result.ProviderCode.ShouldBe("124");
    }

    [Fact]
    public async Task Code_101_Wrong_Key_Is_Permanent()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"101\",\"ErrorMessage\":\"Sai key\"}"));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.Permanent);
        result.ProviderCode.ShouldBe("101");
    }

    [Fact]
    public async Task Code_103_Out_Of_Balance_Is_Transient()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"103\",\"ErrorMessage\":\"Het so du\"}"));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.Transient);
        result.ProviderCode.ShouldBe("103");
    }

    [Fact]
    public async Task Timeout_Is_Transient()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException("timeout"));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.Transient);
        result.ProviderCode.ShouldBe("TIMEOUT");
    }

    [Fact]
    public async Task Empty_Provider_Is_Not_Available_And_Does_Not_Call_Api()
    {
        var config = FullConfig();
        config["App:Sms:Provider"] = "";
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"100\"}"));
        var sender = Create(handler, config);

        (await sender.IsAvailableAsync(null)).ShouldBeFalse();
        var result = await sender.SendAsync(Message());
        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.Permanent);
        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Configured_Provider_Is_Available()
    {
        var sender = Create(new FakeHandler(_ => Json(HttpStatusCode.OK, "{}")));
        (await sender.IsAvailableAsync(null)).ShouldBeTrue();
    }

    [Fact]
    public async Task Missing_Secret_Is_Not_Available()
    {
        var config = FullConfig();
        config.Remove("App:Sms:Esms:SecretKey");
        var sender = Create(new FakeHandler(_ => Json(HttpStatusCode.OK, "{}")), config);
        (await sender.IsAvailableAsync(null)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(500, "{}", NotificationFailureKind.Transient, "HTTP_500")]
    [InlineData(200, "{\"CodeResult\":\"99\"}", NotificationFailureKind.InvalidRecipient, "99")]
    [InlineData(200, "{\"CodeResult\":\"108\"}", NotificationFailureKind.InvalidRecipient, "108")]
    [InlineData(200, "{\"CodeResult\":\"146\"}", NotificationFailureKind.TemplateRejected, "146")]
    [InlineData(200, "{\"CodeResult\":\"104\"}", NotificationFailureKind.Permanent, "104")]
    [InlineData(200, "{\"CodeResult\":\"140\"}", NotificationFailureKind.Permanent, "140")]
    [InlineData(200, "{\"CodeResult\":\"777\"}", NotificationFailureKind.Permanent, "777")]
    [InlineData(200, "not json", NotificationFailureKind.Transient, "BAD_RESPONSE")]
    public async Task Classify_Maps_Codes(int http, string body, NotificationFailureKind kind, string code)
    {
        var handler = new FakeHandler(_ => Json((HttpStatusCode)http, body));
        var result = await Create(handler).SendAsync(Message());

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(kind);
        result.ProviderCode.ShouldBe(code);
    }

    [Fact]
    public async Task Sandbox_Defaults_To_True_In_Development_And_False_Otherwise()
    {
        var config = FullConfig();
        config.Remove("App:Sms:Esms:Sandbox");

        var dev = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"100\"}"));
        await Create(dev, config, "Development").SendAsync(Message());
        JsonDocument.Parse(dev.Body!).RootElement.GetProperty("Sandbox").GetString().ShouldBe("1");

        var prod = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"100\"}"));
        await Create(prod, config, "Production").SendAsync(Message());
        JsonDocument.Parse(prod.Body!).RootElement.GetProperty("Sandbox").GetString().ShouldBe("0");
    }

    [Fact]
    public async Task Unknown_Template_Is_Rejected_Without_Calling_Api()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"CodeResult\":\"100\"}"));
        var msg = Message() with { TemplateCode = "UNKNOWN_V9" };
        var result = await Create(handler).SendAsync(msg);

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.TemplateRejected);
        handler.Calls.ShouldBe(0);
    }
}
