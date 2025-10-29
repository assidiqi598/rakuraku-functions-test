using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Auth;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Auth;

/// <summary>
/// Tests for LogoutFunction covering rate limit, validation, and outcomes.
/// </summary>
public class LogoutFunctionTests
{
    private static ILoggerFactory CreateLoggerFactory()
    {
        var loggerMock = new Mock<ILogger>();
        var lf = new Mock<ILoggerFactory>();
        lf.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(loggerMock.Object);
        return lf.Object;
    }
    private static FunctionContext CreateContext()
    {
        var ctx = new Mock<FunctionContext>();
        var services = new ServiceCollection();
        services.AddSingleton<ObjectSerializer>(new TestJsonObjectSerializer());
        services.Configure<WorkerOptions>(o => { o.Serializer = new TestJsonObjectSerializer(); });
        ctx.Setup(c => c.InstanceServices).Returns(services.BuildServiceProvider());
        return ctx.Object;
    }

    private static TestHttpRequestData NewRequest(object body)
    {
        var json = JsonSerializer.Serialize(body);
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/logout", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new LogoutFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new { refreshToken = "rt" });

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_400_When_Missing_RefreshToken()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new LogoutFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.LogoutRequest { RefreshToken = "" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_404_When_Token_Not_Found()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.LogoutAsync("rt")).ReturnsAsync(false);
        var loggerFactory = CreateLoggerFactory();

        var fn = new LogoutFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.LogoutRequest { RefreshToken = "rt" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_200_When_Success()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.LogoutAsync("rt")).ReturnsAsync(true);
        var loggerFactory = CreateLoggerFactory();

        var fn = new LogoutFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.LogoutRequest { RefreshToken = "rt" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


