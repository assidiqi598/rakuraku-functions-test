using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using rakuraku_functions.Functions.Users;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.EmployerService;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Users;

public class GetUserByIdFunctionTests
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

    private static TestHttpRequestData NewRequest()
    {
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/user", "", "GET");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    private static rakuraku_functions.Models.User EmployerUser() => new() { Id = "u1", Role = "Employer", Email = "emp@ex.com", UserName = "Emp" };
    private static rakuraku_functions.Models.User AdminUser() => new() { Id = "u2", Role = "Admin", Email = "admin@ex.com", UserName = "Adm" };

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 30)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();
        var emp = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<GetUserByIdFunction>();

        var fn = new GetUserByIdFunction(rl.Object, auth.Object, emp.Object, logger);
        var req = NewRequest();
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        var emp = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<GetUserByIdFunction>();

        var fn = new GetUserByIdFunction(rl.Object, auth.Object, emp.Object, logger);
        var req = NewRequest();
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_403_When_Employer_Not_Found()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(EmployerUser());
        var emp = new Mock<IEmployerService>();
        emp.Setup(e => e.GetEmployerByEmailAsync("emp@ex.com")).ReturnsAsync((rakuraku_functions.Models.Employer?)null);
        var logger = CreateLoggerFactory().CreateLogger<GetUserByIdFunction>();

        var fn = new GetUserByIdFunction(rl.Object, auth.Object, emp.Object, logger);
        var req = NewRequest();
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Returns_200_For_Employer_With_EmployerId()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(EmployerUser());
        var emp = new Mock<IEmployerService>();
        emp.Setup(e => e.GetEmployerByEmailAsync("emp@ex.com")).ReturnsAsync(new rakuraku_functions.Models.Employer { Id = "e1" });
        var logger = CreateLoggerFactory().CreateLogger<GetUserByIdFunction>();

        var fn = new GetUserByIdFunction(rl.Object, auth.Object, emp.Object, logger);
        var req = NewRequest();
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Returns_200_For_NonEmployer_User()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(AdminUser());
        var emp = new Mock<IEmployerService>();
        var logger = CreateLoggerFactory().CreateLogger<GetUserByIdFunction>();

        var fn = new GetUserByIdFunction(rl.Object, auth.Object, emp.Object, logger);
        var req = NewRequest();
        var res = await fn.Run(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


