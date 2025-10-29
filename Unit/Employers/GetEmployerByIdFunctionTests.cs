using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using rakuraku_functions.Functions.Employers;
using rakuraku_functions.Services.EmployerService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Employers;

public class GetEmployerByIdFunctionTests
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

    private static TestHttpRequestData NewRequest(string id = "id1")
    {
        var req = new TestHttpRequestData(CreateContext(), $"http://localhost:7071/api/employers/{id}", "", "GET");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<GetEmployerByIdFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();

        var fn = new GetEmployerByIdFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetEmployerById(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<GetEmployerByIdFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new GetEmployerByIdFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetEmployerById(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_404_When_NotFound()
    {
        var service = new Mock<IEmployerService>();
        service.Setup(s => s.GetEmployerByIdAsync("id1")).ReturnsAsync((rakuraku_functions.Models.Employer?)null);
        var logger = CreateLoggerFactory().CreateLogger<GetEmployerByIdFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Role = "Admin" });

        var fn = new GetEmployerByIdFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetEmployerById(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_200_When_Found()
    {
        var service = new Mock<IEmployerService>();
        service.Setup(s => s.GetEmployerByIdAsync("id1")).ReturnsAsync(new rakuraku_functions.Models.Employer { Id = "id1" });
        var logger = CreateLoggerFactory().CreateLogger<GetEmployerByIdFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Role = "Admin" });

        var fn = new GetEmployerByIdFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetEmployerById(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


