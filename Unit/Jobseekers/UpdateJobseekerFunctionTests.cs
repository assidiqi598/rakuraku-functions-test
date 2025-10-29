using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Jobseekers;
using rakuraku_functions.Services.JobseekerService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Jobseekers;

public class UpdateJobseekerFunctionTests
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
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/jobseeker", json, "PUT");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    private static rakuraku_functions.Models.User Jobseeker() => new() { Id = "u1", Role = "Jobseeker" };
    private static rakuraku_functions.Models.Jobseeker Existing() => new() { Id = "js1", UserId = "u1", FirstName = "T", LastName = "Y" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var js = new Mock<IJobseekerService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var js = new Mock<IJobseekerService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_401_When_Not_Jobseeker()
    {
        var js = new Mock<IJobseekerService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u1", Role = "User" });
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_404_When_Profile_Not_Found()
    {
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync((rakuraku_functions.Models.Jobseeker?)null);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_400_When_Empty_Body()
    {
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync(Existing());
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/jobseeker", "", "PUT");
        req.Headers.Add("Authorization", "Bearer t");
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_400_When_Invalid_Json()
    {
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync(Existing());
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/jobseeker", "{ invalid json }", "PUT");
        req.Headers.Add("Authorization", "Bearer t");
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_500_When_Update_Fails()
    {
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync(Existing());
        js.Setup(s => s.UpdateAsync("js1", It.IsAny<rakuraku_functions.Models.Jobseeker>())).ReturnsAsync(false);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { firstName = "New" });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Returns_200_When_Updated()
    {
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync(Existing());
        js.Setup(s => s.UpdateAsync("js1", It.IsAny<rakuraku_functions.Models.Jobseeker>())).ReturnsAsync(true);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobseekerFunction>();

        var fn = new UpdateJobseekerFunction(js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(new { firstName = "New" });
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


