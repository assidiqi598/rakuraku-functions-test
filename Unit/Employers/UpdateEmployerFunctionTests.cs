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

public class UpdateEmployerFunctionTests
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

    private static TestHttpRequestData NewRequest(string id, object body)
    {
        var json = JsonSerializer.Serialize(body);
        var req = new TestHttpRequestData(CreateContext(), $"http://localhost:7071/api/employers/{id}", json, "PUT");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    private static rakuraku_functions.Models.User Admin() => new() { Id = "u1", Role = "Admin" };
    private static rakuraku_functions.Models.User EmployerUser() => new() { Id = "u2", Role = "Employer" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();

        var fn = new UpdateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("id1", new { });

        var res = await fn.UpdateEmployer(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new UpdateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("id1", new { });

        var res = await fn.UpdateEmployer(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_400_When_Empty_Body()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Admin());

        var fn = new UpdateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/employers/id1", "", "PUT");
        req.Headers.Add("Authorization", "Bearer t");

        var res = await fn.UpdateEmployer(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_403_When_Employer_Changes_EmailAddress()
    {
        var service = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(EmployerUser());

        var fn = new UpdateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("id1", new { emailAddress = "new@ex.com" });

        var res = await fn.UpdateEmployer(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Returns_200_When_Updated()
    {
        var service = new Mock<IEmployerService>();
        service.Setup(s => s.UpdateEmployerAsync("id1", It.IsAny<rakuraku_functions.Models.UpdateEmployerDto>()))
            .ReturnsAsync(new rakuraku_functions.Models.Employer { Id = "id1" });
        var logger = CreateLoggerFactory().CreateLogger<UpdateEmployerFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Admin());

        var fn = new UpdateEmployerFunction(service.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("id1", new { facilityName = "New" });

        var res = await fn.UpdateEmployer(req, "id1");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


