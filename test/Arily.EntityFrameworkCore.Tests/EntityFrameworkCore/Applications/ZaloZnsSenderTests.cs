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
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Encryption;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

public class ZaloZnsSenderTests : ArilyEntityFrameworkCoreTestBase
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public string? Body { get; private set; }
        public HttpRequestMessage? Request { get; private set; }
        public string? AccessToken { get; private set; }
        public int Calls { get; private set; }

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            AccessToken = request.Headers.TryGetValues("access_token", out var v) ? string.Join(",", v) : null;
            return _respond(request);
        }
    }

    private sealed class FakeFactory : IZnsHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public FakeFactory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient() => new(_handler, disposeHandler: false);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json)
        => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static readonly Guid OutboxId = Guid.NewGuid();

    private async Task<SendResult> SendAsync(FakeHandler handler)
    {
        var currentTenant = GetRequiredService<ICurrentTenant>();
        var settingRepo = GetRequiredService<IRepository<TenantNotificationSetting, Guid>>();
        var encryption = GetRequiredService<IStringEncryptionService>();
        var sender = new ZaloZnsSender(
            new FakeFactory(handler), settingRepo, encryption, GetRequiredService<IConfiguration>(),
            currentTenant, GetRequiredService<IAsyncQueryableExecuter>(), NullLogger<ZaloZnsSender>.Instance,
            GetRequiredService<ZaloTokenRefresher>());

        using (currentTenant.Change(Guid.NewGuid()))
        {
            return await WithUnitOfWorkAsync(async () =>
            {
                var setting = new TenantNotificationSetting(Guid.NewGuid(), currentTenant.Id);
                setting.Update("ZaloZns,PrintOnly", "oa-1", "tpl-123", 12, true);
                setting.SetZnsAccessTokenEncrypted(encryption.Encrypt("secret-token")!);
                await settingRepo.InsertAsync(setting, autoSave: true);

                var message = new NotificationMessage(
                    OutboxId, "+84912345678", "WEIGHING_TICKET_V1", 1,
                    new Dictionary<string, string> { ["ticket_no"] = "WT-1" },
                    new string('k', 100));
                return await sender.SendAsync(message);
            });
        }
    }

    [Fact]
    public async Task ZaloZns_Sends_Expected_Request_And_Parses_Success()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"error\":0,\"message\":\"Success\",\"data\":{\"msg_id\":\"m-1\"}}"));
        var result = await SendAsync(handler);

        result.Success.ShouldBeTrue($"{result.Failure} {result.ProviderCode} {result.ProviderMessage}");
        result.ProviderMessageId.ShouldBe("m-1");
        handler.Request!.Method.ShouldBe(HttpMethod.Post);
        handler.Request.RequestUri!.AbsolutePath.ShouldBe("/message/template");
        handler.AccessToken.ShouldBe("secret-token");

        using var doc = JsonDocument.Parse(handler.Body!);
        doc.RootElement.GetProperty("phone").GetString().ShouldBe("84912345678");
        doc.RootElement.GetProperty("template_id").GetString().ShouldBe("tpl-123");
        var trackingId = doc.RootElement.GetProperty("tracking_id").GetString()!;
        trackingId.Length.ShouldBe(32);
        trackingId.ShouldBe(OutboxId.ToString("N"));
        doc.RootElement.GetProperty("template_data").GetProperty("ticket_no").GetString().ShouldBe("WT-1");
    }

    [Theory]
    [InlineData(500, "{}", NotificationFailureKind.Transient)]
    [InlineData(429, "{}", NotificationFailureKind.Transient)]
    [InlineData(200, "{\"error\":-118,\"message\":\"sdt khong dung\"}", NotificationFailureKind.InvalidRecipient)]
    [InlineData(200, "{\"error\":-129,\"message\":\"template\"}", NotificationFailureKind.TemplateRejected)]
    [InlineData(200, "{\"error\":-135,\"message\":\"quota\"}", NotificationFailureKind.QuotaExceeded)]
    [InlineData(200, "{\"error\":-999,\"message\":\"la\"}", NotificationFailureKind.Transient)]
    [InlineData(400, "not json", NotificationFailureKind.Permanent)]
    public async Task ZaloZns_Classifies_Failures(int status, string body, NotificationFailureKind expected)
    {
        var handler = new FakeHandler(_ => Json((HttpStatusCode)status, body));
        var result = await SendAsync(handler);

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(expected);
    }

    [Fact]
    public async Task ZaloZns_Timeout_Is_Transient_And_Does_Not_Throw()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException("timeout"));
        var result = await SendAsync(handler);

        result.Success.ShouldBeFalse();
        result.Failure.ShouldBe(NotificationFailureKind.Transient);
        result.ProviderCode.ShouldBe("TIMEOUT");
    }

    [Fact]
    public async Task ZaloZns_Provider_Message_Has_Phone_Numbers_Filtered()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "{\"error\":-118,\"message\":\"So 84912345678 khong co Zalo\"}"));
        var result = await SendAsync(handler);

        result.ProviderMessage!.ShouldNotContain("84912345678");
    }
}
