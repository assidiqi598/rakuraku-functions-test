using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using System.Net;
using rakuraku_functions.Functions.PrefectureCities;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.PrefectureCitiesService;
using rakuraku_functions.Models;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.PrefectureCities;

public class GetPrefecturesCitiesFunctionsTests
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

    private static TestHttpRequestData NewRequest()
    {
        var req = new TestHttpRequestData(CreateContext(), "http://localhost:7071/api/prefectures-cities", "", "GET");
        req.Headers.Add("Authorization", "Bearer t");
        return req;
    }

    [Fact]
    public async Task Returns_429_When_RateLimited()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 20)).ReturnsAsync(true);
        var auth = new Mock<IAuthService>();
        var pcs = new Mock<IPrefectureCitiesService>();

        var fn = new GetPrefecturesCitiesFunctions(rl.Object, auth.Object, pcs.Object);
        var req = NewRequest();
        var res = await fn.GetPrefecturesCities(req);
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Returns_401_When_Unauthenticated()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        var pcs = new Mock<IPrefectureCitiesService>();

        var fn = new GetPrefecturesCitiesFunctions(rl.Object, auth.Object, pcs.Object);
        var req = NewRequest();
        var res = await fn.GetPrefecturesCities(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_401_When_Wrong_Role()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new User { Id = "u1", Role = "Jobseeker" });
        var pcs = new Mock<IPrefectureCitiesService>();

        var fn = new GetPrefecturesCitiesFunctions(rl.Object, auth.Object, pcs.Object);
        var req = NewRequest();
        var res = await fn.GetPrefecturesCities(req);
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Returns_200_With_Data()
    {
        var rl = new Mock<IRateLimiter>();
        rl.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rl.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);
        var auth = new Mock<IAuthService>();
        auth.Setup(a => a.ValidateAccessTokenAsync("t")).ReturnsAsync(new User { Id = "u1", Role = "Admin" });
        var pcs = new Mock<IPrefectureCitiesService>();
        pcs.Setup(p => p.GetAllAsync()).ReturnsAsync(new List<rakuraku_functions.Models.PrefectureCities>());

        var fn = new GetPrefecturesCitiesFunctions(rl.Object, auth.Object, pcs.Object);
        var req = NewRequest();
        var res = await fn.GetPrefecturesCities(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


