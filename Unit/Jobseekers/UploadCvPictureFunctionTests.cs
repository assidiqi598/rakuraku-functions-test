using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using rakuraku_functions.Functions.Jobseekers;
using rakuraku_functions.Services.StorageService;
using rakuraku_functions.Services.JobseekerService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Jobseekers;

public class UploadCvPictureFunctionTests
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

    private static TestHttpRequestData NewRequest(Stream body)
    {
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/jobseekers/upload-photo", "", "POST");
        // Replace Body stream using reflection not available; TestHttpRequestData reads body from constructor only.
        // Instead instantiate with text that will cause parser to fail.
        return new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/jobseekers/upload-photo", "not-multipart", "POST");
    }

    private static rakuraku_functions.Models.User Jobseeker() => new() { Id = "u1", Role = "Jobseeker" };
    private static rakuraku_functions.Models.Jobseeker Existing() => new() { Id = "js1", UserId = "u1", CvPicURL = "https://test-foto-url.com?id=23" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();
        var logger = CreateLoggerFactory().CreateLogger<UploadCvPictureFunction>();

        var fn = new UploadCvPictureFunction(storage.Object, js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(Stream.Null);
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        var logger = CreateLoggerFactory().CreateLogger<UploadCvPictureFunction>();

        var fn = new UploadCvPictureFunction(storage.Object, js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(Stream.Null);
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_404_When_Jobseeker_Not_Found()
    {
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync((rakuraku_functions.Models.Jobseeker?)null);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UploadCvPictureFunction>();

        var fn = new UploadCvPictureFunction(storage.Object, js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(Stream.Null);
        req.Headers.Add("Authorization", "Bearer t");
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_400_When_Invalid_Multipart()
    {
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByUserIdAsync("u1")).ReturnsAsync(Existing());
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(Jobseeker());
        var logger = CreateLoggerFactory().CreateLogger<UploadCvPictureFunction>();

        var fn = new UploadCvPictureFunction(storage.Object, js.Object, rl.Object, auth.Object, logger);
        var req = NewRequest(Stream.Null);
        req.Headers.Add("Authorization", "Bearer t");
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}


