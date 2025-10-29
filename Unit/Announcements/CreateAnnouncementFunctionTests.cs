using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Azure.Functions.Worker.Http;
using System.Net;
using rakuraku_functions.Functions.Announcements;
using rakuraku_functions.Services.AnnouncementService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Models;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;
namespace rakuraku_functions.Tests.Unit.Announcements;
public class CreateAnnouncementFunctionTests
{
    private static FunctionContext CreateMockFunctionContext()
    {
        var ctx = new Mock<FunctionContext>();

        var services = new ServiceCollection();
        services.AddSingleton<ObjectSerializer>(new TestJsonObjectSerializer());
        services.Configure<WorkerOptions>(o =>
        {
            o.Serializer = new TestJsonObjectSerializer();
        });
        var provider = services.BuildServiceProvider();

        ctx.Setup(c => c.InstanceServices).Returns(provider);

        return ctx.Object;
    }

    private static TestHttpRequestData NewRequest(string body = "{}", bool withAuth = true, string token = "abc")
    {
        var ctx = CreateMockFunctionContext();
        var req = new TestHttpRequestData(ctx, "http://localhost:7071/api/announcements", body);
        if (withAuth)
            req.Headers.Add("Authorization", $"Bearer {token}");
        return req;
    }

    [Fact]
    public async Task Run_Returns_TooManyRequests_When_RateLimited()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 60)).ReturnsAsync(true);

        var authMock = new Mock<IAuthService>();
        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Run_Returns_Unauthorized_When_No_Token()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var authMock = new Mock<IAuthService>();
        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        // IAuthService won't even be called because token is missing
        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest(withAuth: false);

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Run_Returns_Forbidden_When_User_Not_Admin()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Empty_Body()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest(body: "  "); // empty body

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Invalid_Json()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest(body: "{ invalid json }");

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_Created_When_Valid_Request()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.AddAsync(It.IsAny<Announcement>()))
       .Callback<Announcement>(a =>
       {
           a.Id = "test-id"; // ensure it’s serializable
       })
       .Returns(Task.CompletedTask);

        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var json = "{\"title\":\"Hello\",\"desc\":\"World\"}";
        var req = NewRequest(body: json);

        var res = await fn.Run(req);

        Console.WriteLine($"Response Status: {res.StatusCode}");
        if (res.Body != null)
        {
            res.Body.Position = 0;
            using var reader = new StreamReader(res.Body);
            Console.WriteLine(await reader.ReadToEndAsync());
        }

        res.StatusCode.Should().Be(HttpStatusCode.Created);
        annMock.Verify(a => a.AddAsync(It.IsAny<Announcement>()), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_InternalServerError_When_Service_Throws()
    {
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.AddAsync(It.IsAny<Announcement>())).ThrowsAsync(new Exception("DB error"));

        var logger = Mock.Of<ILogger<CreateAnnouncementFunction>>();

        var fn = new CreateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var json = "{\"title\":\"Hello\",\"desc\":\"World\"}";
        var req = NewRequest(body: json);

        var res = await fn.Run(req);

        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}
