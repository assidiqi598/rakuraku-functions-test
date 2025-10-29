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
/// Tests for RefreshTokenFunction covering rate limit, validation, unauthorized, and success.
/// </summary>
public class RefreshTokenFunctionTests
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
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/refresh-token", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync("1.1.1.1", 20)).ReturnsAsync(true);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new RefreshTokenFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new { refreshToken = "rt" });

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_400_When_Body_Invalid()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new RefreshTokenFunction(loggerFactory, auth.Object, rl.Object);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/refresh-token", "", "POST");

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_401_When_Service_Reports_Invalid_Token()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.RefreshTokenAsync(It.IsAny<rakuraku_functions.Models.RefreshTokenRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { Message = "無効" });
        var loggerFactory = CreateLoggerFactory();

        var fn = new RefreshTokenFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Models.RefreshTokenRequest { RefreshToken = "rt" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_200_When_Success()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.RefreshTokenAsync(It.IsAny<rakuraku_functions.Models.RefreshTokenRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { AccessToken = "t2", RefreshToken = "rt2" });
        var loggerFactory = CreateLoggerFactory();

        var fn = new RefreshTokenFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Models.RefreshTokenRequest { RefreshToken = "rt" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


