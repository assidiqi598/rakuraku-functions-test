using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.JobPosts;
using rakuraku_functions.Services.JobPostService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.EmployerService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.JobPosts;

public class UpdateJobPostFunctionTests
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
        var req = new TestHttpRequestData(CreateContext(), $"http://localhost:7071/api/jobposts/{id}", json, "PUT");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    private static rakuraku_functions.Models.User Admin() => new() { Id = "u1", Role = "Admin", Email = "admin@ex.com" };
    private static rakuraku_functions.Models.User Employer() => new() { Id = "u2", Role = "Employer", Email = "emp@ex.com" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var svc = new Mock<IJobPostService>();
        var empSvc = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();

        var fn = new UpdateJobPostFunction(svc.Object, empSvc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("jp1", new { });

        var res = await fn.UpdateJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var svc = new Mock<IJobPostService>();
        var empSvc = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new UpdateJobPostFunction(svc.Object, empSvc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("jp1", new { });

        var res = await fn.UpdateJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_404_When_NotFound()
    {
        var svc = new Mock<IJobPostService>();
        svc.Setup(s => s.GetJobPostByIdAsync("jp1", false)).ReturnsAsync((rakuraku_functions.Models.JobPost?)null);
        var empSvc = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Admin());

        var fn = new UpdateJobPostFunction(svc.Object, empSvc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("jp1", new { jobType = "Care" });

        var res = await fn.UpdateJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_200_When_Updated()
    {
        var svc = new Mock<IJobPostService>();
        svc.Setup(s => s.GetJobPostByIdAsync("jp1", false)).ReturnsAsync(new rakuraku_functions.Models.JobPost { Id = "jp1", EmployerId = "e1" });
        svc.Setup(s => s.UpdateJobPostAsync("jp1", It.IsAny<rakuraku_functions.Models.UpdateJobPostDto>()))
            .ReturnsAsync(new rakuraku_functions.Models.JobPost { Id = "jp1" });
        var empSvc = new Mock<IEmployerService>();
        empSvc.Setup(e => e.GetEmployerByEmailAsync("emp@ex.com")).ReturnsAsync(new rakuraku_functions.Models.Employer { Id = "e1", EmailAddress = "emp@ex.com" });
        var logger = CreateLoggerFactory().CreateLogger<UpdateJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Employer());

        var fn = new UpdateJobPostFunction(svc.Object, empSvc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest("jp1", new { jobType = "Care" });

        var res = await fn.UpdateJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


