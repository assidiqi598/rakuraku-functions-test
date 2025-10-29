using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Email;
using rakuraku_functions.Services.EmailService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.StorageService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Email;

public class SendEmailFunctionTests
{
    private static FunctionContext CreateContext()
    {
        var ctx = new Mock<FunctionContext>();
        var services = new ServiceCollection();
        services.AddSingleton<ObjectSerializer>(new TestJsonObjectSerializer());
        services.Configure<WorkerOptions>(o => { o.Serializer = new TestJsonObjectSerializer(); });
        ctx.Setup(c => c.InstanceServices).Returns(services.BuildServiceProvider());
        return ctx.Object;
    }

    private static ILoggerFactory CreateLoggerFactory()
    {
        var loggerMock = new Mock<ILogger>();
        var lf = new Mock<ILoggerFactory>();
        lf.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(loggerMock.Object);
        return lf.Object;
    }

    private static TestHttpRequestData NewRequest(object body)
    {
        var json = JsonSerializer.Serialize(body);
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/send-email", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 10)).ReturnsAsync(true);
        var storage = new Mock<IStorageService>();
        var logger = CreateLoggerFactory().CreateLogger<SendEmailFunction>();

        var fn = new SendEmailFunction(email.Object, rl.Object, storage.Object, logger);
        var req = NewRequest(new { To = "to@ex.com", Name = "N", SenderEmail = "s@ex.com", Subject = "Sub", Details = "D", EmailTemplate = "general-inquiry", Phone = "123" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_400_When_Body_Invalid()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        var logger = CreateLoggerFactory().CreateLogger<SendEmailFunction>();

        var fn = new SendEmailFunction(email.Object, rl.Object, storage.Object, logger);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/send-email", "", "POST");

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_400_When_Missing_Required_Fields()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        var logger = CreateLoggerFactory().CreateLogger<SendEmailFunction>();

        var fn = new SendEmailFunction(email.Object, rl.Object, storage.Object, logger);
        // Missing Phone for general-inquiry should 400
        var req = NewRequest(new { To = "to@ex.com", Name = "N", SenderEmail = "s@ex.com", Subject = "Sub", Details = "D", EmailTemplate = "general-inquiry" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_200_When_Email_Sent()
    {
        var email = new Mock<IBrevoEmailService>();
        email.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.GetParsedTemplateAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>())).ReturnsAsync("tmpl");
        var logger = CreateLoggerFactory().CreateLogger<SendEmailFunction>();

        var fn = new SendEmailFunction(email.Object, rl.Object, storage.Object, logger);
        var req = NewRequest(new { To = "to@ex.com", Name = "N", SenderEmail = "s@ex.com", Subject = "Sub", Details = "D", EmailTemplate = "general-inquiry", Phone = "123" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Returns_500_When_Email_Fails()
    {
        var email = new Mock<IBrevoEmailService>();
        email.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(false);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.GetParsedTemplateAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>())).ReturnsAsync("tmpl");
        var logger = CreateLoggerFactory().CreateLogger<SendEmailFunction>();

        var fn = new SendEmailFunction(email.Object, rl.Object, storage.Object, logger);
        var req = NewRequest(new { To = "to@ex.com", Name = "N", SenderEmail = "s@ex.com", Subject = "Sub", Details = "D", EmailTemplate = "general-inquiry", Phone = "123" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}


