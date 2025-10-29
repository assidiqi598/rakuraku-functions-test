using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using rakuraku_functions.Functions.JobPosts;
using rakuraku_functions.Services.JobPostService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.JobPosts;

public class GetJobPostFunctionTests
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

    private static TestHttpRequestData NewRequest(string id = "jp1")
    {
        var req = new TestHttpRequestData(CreateContext(), $"http://localhost:7071/api/jobposts/{id}", "", "GET");
        return req;
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var svc = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<GetJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 60)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();

        var fn = new GetJobPostFunction(svc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_400_When_Id_Missing()
    {
        var svc = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<GetJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new GetJobPostFunction(svc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetJobPost(req, "");
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_404_When_NotFound()
    {
        var svc = new Mock<IJobPostService>();
        svc.Setup(s => s.GetJobPostByIdAsync("jp1", true)).ReturnsAsync((rakuraku_functions.Models.JobPost?)null);
        var logger = CreateLoggerFactory().CreateLogger<GetJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new GetJobPostFunction(svc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_200_When_Found()
    {
        var svc = new Mock<IJobPostService>();
        svc.Setup(s => s.GetJobPostByIdAsync("jp1", true)).ReturnsAsync(new rakuraku_functions.Models.JobPost { Id = "jp1" });
        var logger = CreateLoggerFactory().CreateLogger<GetJobPostFunction>();
        var rate = new Mock<IRateLimiter>();
        rate.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rate.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();

        var fn = new GetJobPostFunction(svc.Object, logger, rate.Object, auth.Object);
        var req = NewRequest();

        var res = await fn.GetJobPost(req, "jp1");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


