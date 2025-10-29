using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Auth;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.EmailVerificationService;
using rakuraku_functions.Services.UserService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Auth;

/// <summary>
/// Tests for VerifyEmailFunction covering rate limit, validation, and outcomes.
/// </summary>
public class VerifyEmailFunctionTests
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
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/verify-email", json, "POST");
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync("1.1.1.1", 20)).ReturnsAsync(true);

        var ev = new Mock<IEmailVerificationService>();
        var users = new Mock<IUserService>();
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.EmailVerificationRequest { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_400_When_Body_Empty()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        var users = new Mock<IUserService>();
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/verify-email", "", "POST");

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_400_When_Invalid_Token()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        ev.Setup(x => x.DecodeEmailVerificationToken("tok")).Returns((rakuraku_functions.Services.EmailVerificationService.EmailVerificationData?)null);
        var users = new Mock<IUserService>();
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.EmailVerificationRequest { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_404_When_User_Not_Found()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        ev.Setup(x => x.DecodeEmailVerificationToken("tok"))
            .Returns(new rakuraku_functions.Services.EmailVerificationService.EmailVerificationData { UserId = "u1", Email = "a@b.com" });
        var users = new Mock<IUserService>();
        users.Setup(x => x.GetByIdAsync("u1")).ReturnsAsync((rakuraku_functions.Models.User?)null);
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.EmailVerificationRequest { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_400_When_Email_Mismatch()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        ev.Setup(x => x.DecodeEmailVerificationToken("tok"))
            .Returns(new rakuraku_functions.Services.EmailVerificationService.EmailVerificationData { UserId = "u1", Email = "a@b.com" });
        var users = new Mock<IUserService>();
        users.Setup(x => x.GetByIdAsync("u1")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Email = "x@y.com", Role = "User" });
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.EmailVerificationRequest { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_200_When_Already_Verified()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        ev.Setup(x => x.DecodeEmailVerificationToken("tok"))
            .Returns(new rakuraku_functions.Services.EmailVerificationService.EmailVerificationData { UserId = "u1", Email = "a@b.com" });
        var users = new Mock<IUserService>();
        users.Setup(x => x.GetByIdAsync("u1")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Email = "a@b.com", IsEmailVerified = true, Role = "User" });
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new rakuraku_functions.Functions.Auth.EmailVerificationRequest { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Returns_200_When_Successful_Verification()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(x => x.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(x => x.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var ev = new Mock<IEmailVerificationService>();
        ev.Setup(x => x.DecodeEmailVerificationToken("tok"))
            .Returns(new rakuraku_functions.Services.EmailVerificationService.EmailVerificationData { UserId = "u1", Email = "a@b.com" });
        var users = new Mock<IUserService>();
        users.Setup(x => x.GetByIdAsync("u1")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Email = "a@b.com", IsEmailVerified = false, Role = "Jobseeker" });
        users.Setup(x => x.UpdateAsync("u1", It.IsAny<rakuraku_functions.Models.User>())).ReturnsAsync(true);
        var logger = CreateLoggerFactory().CreateLogger<VerifyEmailFunction>();

        var fn = new VerifyEmailFunction(logger, ev.Object, users.Object, rl.Object);
        var req = NewRequest(new { Token = "tok" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        users.Verify(x => x.UpdateAsync("u1", It.Is<rakuraku_functions.Models.User>(u => u.IsEmailVerified)), Times.Once);
    }
}


