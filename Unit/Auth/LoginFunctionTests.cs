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
/// Tests for LoginFunction covering rate limit, validation, auth failure, and success.
/// </summary>
public class LoginFunctionTests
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
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/login", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new LoginFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Models.LoginRequest { Email = "a@b.com", Password = "pw" });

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

        var fn = new LoginFunction(loggerFactory, auth.Object, rl.Object);

        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/login", "", "POST");

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_401_When_Invalid_Credentials()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.LoginAsync(It.IsAny<rakuraku_functions.Models.LoginRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { Message = "メールアドレスまたはパスワードが正しくありません" });

        var loggerFactory = CreateLoggerFactory();
        var fn = new LoginFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new rakuraku_functions.Models.LoginRequest { Email = "a@b.com", Password = "wrong" });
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
        auth.Setup(a => a.LoginAsync(It.IsAny<rakuraku_functions.Models.LoginRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { AccessToken = "token", RefreshToken = "rt" });

        var loggerFactory = CreateLoggerFactory();
        var fn = new LoginFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new rakuraku_functions.Models.LoginRequest { Email = "a@b.com", Password = "ok" });
        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        auth.Verify(a => a.LoginAsync(It.IsAny<rakuraku_functions.Models.LoginRequest>()), Times.Once);
    }
}


