using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;
using rakuraku_functions.Functions.Email;
using rakuraku_functions.Services.EmailService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.StorageService;
using rakuraku_functions.Services.JobseekerService;
using rakuraku_functions.Services.EmployerService;
using rakuraku_functions.Services.JobPostService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Email;

public class SalaryEstimationRequestFunctionTests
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

    private static TestHttpRequestData NewRequest(object body, string token = "t")
    {
        var json = JsonSerializer.Serialize(body);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/salary-estimation-request", json, "POST");
        req.Headers.Add("Authorization", $"Bearer {token}");
        return req;
    }

    private static rakuraku_functions.Models.User JobseekerUser() => new() { Id = "u1", Role = "Jobseeker", Email = "js@ex.com" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 20)).ReturnsAsync(true);
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        var emp = new Mock<IEmployerService>();
        var jp = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<SalaryEstimationRequestFunction>();
        var auth = new Mock<IAuthService>();

        var fn = new SalaryEstimationRequestFunction(email.Object, rl.Object, storage.Object, js.Object, emp.Object, jp.Object, logger, auth.Object);
        var req = NewRequest(new rakuraku_functions.Models.SalaryEstimationRequest());

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Not_Jobseeker()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        var emp = new Mock<IEmployerService>();
        var jp = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<SalaryEstimationRequestFunction>();
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new rakuraku_functions.Models.User { Id = "u2", Role = "User" });

        var fn = new SalaryEstimationRequestFunction(email.Object, rl.Object, storage.Object, js.Object, emp.Object, jp.Object, logger, auth.Object);
        var req = NewRequest(new rakuraku_functions.Models.SalaryEstimationRequest());

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_400_When_Invalid_Body()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        var emp = new Mock<IEmployerService>();
        var jp = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<SalaryEstimationRequestFunction>();
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(JobseekerUser());

        var fn = new SalaryEstimationRequestFunction(email.Object, rl.Object, storage.Object, js.Object, emp.Object, jp.Object, logger, auth.Object);
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/salary-estimation-request", "", "POST");
        req.Headers.Add("Authorization", "Bearer t");

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Returns_404_When_Entities_Missing()
    {
        var email = new Mock<IBrevoEmailService>();
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByIdAsync("js1")).ReturnsAsync((rakuraku_functions.Models.Jobseeker?)null);
        var emp = new Mock<IEmployerService>();
        var jp = new Mock<IJobPostService>();
        var logger = CreateLoggerFactory().CreateLogger<SalaryEstimationRequestFunction>();
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(JobseekerUser());

        var fn = new SalaryEstimationRequestFunction(email.Object, rl.Object, storage.Object, js.Object, emp.Object, jp.Object, logger, auth.Object);
        var req = NewRequest(new { jobseekerId = "js1", employerId = "e1", jobPostId = "jp1" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Returns_200_When_Success()
    {
        var email = new Mock<IBrevoEmailService>();
        email.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.GetParsedTemplateAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>())).ReturnsAsync("tmpl");
        var js = new Mock<IJobseekerService>();
        js.Setup(s => s.GetByIdAsync("js1")).ReturnsAsync(new rakuraku_functions.Models.Jobseeker { LastName = "Yamada", FirstName = "Taro", BirthDate = DateTime.UtcNow.AddYears(-30), Email = "js@ex.com", Phone = "090" });
        var emp = new Mock<IEmployerService>();
        emp.Setup(s => s.GetEmployerByIdAsync("e1")).ReturnsAsync(new rakuraku_functions.Models.Employer { PersonInCharge = "PIC", EmailAddress = "emp@ex.com" });
        var jp = new Mock<IJobPostService>();
        jp.Setup(s => s.GetJobPostByIdAsync("jp1", false)).ReturnsAsync(new rakuraku_functions.Models.JobPost { JobType = "Care", FacilityName = "Fac" });
        var logger = CreateLoggerFactory().CreateLogger<SalaryEstimationRequestFunction>();
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(JobseekerUser());

        var fn = new SalaryEstimationRequestFunction(email.Object, rl.Object, storage.Object, js.Object, emp.Object, jp.Object, logger, auth.Object);
        var req = NewRequest(new { jobseekerId = "js1", employerId = "e1", jobPostId = "jp1" });

        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


