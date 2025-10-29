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
/// Tests for RegisterFunction covering rate limit, validation, conflict, and success.
/// </summary>
public class RegisterFunctionTests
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
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/register", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync("1.1.1.1", 20)).ReturnsAsync(true);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Models.RegisterRequest { Email = "a@b.com", Password = "pw", ConfirmPassword = "pw", Role = "User" });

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

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);

        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/register", "", "POST");

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_400_When_Required_Fields_Missing()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        var loggerFactory = CreateLoggerFactory();

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new { email = "", password = "", confirmPassword = "", role = "" });
        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_400_When_Role_Admin()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new rakuraku_functions.Models.RegisterRequest { Email = "a@b.com", Password = "pw", ConfirmPassword = "pw", Role = "Admin" });
        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_409_When_Service_Reports_Conflict()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.RegisterAsync(It.IsAny<rakuraku_functions.Models.RegisterRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { Message = "Email already exists" });
        var loggerFactory = CreateLoggerFactory();

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new rakuraku_functions.Models.RegisterRequest { Email = "a@b.com", Password = "pw", ConfirmPassword = "pw", Role = "User" });
        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Returns_201_When_Success()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.RegisterAsync(It.IsAny<rakuraku_functions.Models.RegisterRequest>()))
            .ReturnsAsync(new rakuraku_functions.Models.AuthResponse { AccessToken = "t", RefreshToken = "rt" });
        var loggerFactory = CreateLoggerFactory();

        var fn = new RegisterFunction(loggerFactory, auth.Object, rl.Object);

        var req = NewRequest(new rakuraku_functions.Models.RegisterRequest { Email = "a@b.com", Password = "pw", ConfirmPassword = "pw", Role = "User" });
        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}


