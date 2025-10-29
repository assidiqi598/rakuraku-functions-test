using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Employers;
using rakuraku_functions.Services.EmployerService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Employers;

public class CreateEmployerFunctionTests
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

    private static TestHttpRequestData NewRequest(object body, bool withAuth = true)
    {
        var json = JsonSerializer.Serialize(body);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/employers", json, "POST");
        if (withAuth) req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    private static rakuraku_functions.Models.User Admin() => new() { Id = "u1", Role = "Admin" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<CreateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();

        var fn = new CreateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest(new { }, withAuth: false);

        var res = await fn.CreateEmployer(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<CreateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new CreateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest(new { }, withAuth: false);

        var res = await fn.CreateEmployer(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_403_When_Not_Admin()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<CreateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u2", Role = "User" });

        var fn = new CreateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest(new { });

        var res = await fn.CreateEmployer(req);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Returns_400_When_Empty_Body()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<CreateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Admin());

        var fn = new CreateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/employers", "", "POST");
        req.Headers.Add("Authorization", "Bearer t");

        var res = await fn.CreateEmployer(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_201_When_Created()
    {
        var service = new Mock<IEmployerService>();
        service.Setup(s => s.CreateEmployerAsync(It.IsAny<rakuraku_functions.Models.CreateEmployerDto>())).ReturnsAsync(true);
        var logger = CreateLoggerFactory().CreateLogger<CreateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Admin());

        var fn = new CreateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var body = new
        {
            corporateName = "Corp",
            facilityName = "Fac",
            emailAddress = "e@ex.com",
            phone = "090",
            personInCharge = "PIC",
            prefecture = "P",
            city = "C",
            address = "A",
            start = DateTime.UtcNow,
            end = DateTime.UtcNow.AddDays(1)
        };
        var req = NewRequest(body);

        var res = await fn.CreateEmployer(req);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}


