using Moq;
using FluentAssertions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Azure.Functions.Worker.Http;
using System.Net;
using rakuraku_functions.Functions.Announcements;
using rakuraku_functions.Services.AnnouncementService;
using rakuraku_functions.Services.AuthService;
using rakuraku_functions.Services.RateLimitService;
using rakuraku_functions.Models;
using rakuraku_functions.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Azure.Core.Serialization;

namespace rakuraku_functions.Tests.Unit.Announcements;

/// <summary>
/// Unit tests for GetAnnouncementsFunction
/// Tests various scenarios including authentication, filtering, pagination, and error handling
/// </summary>
public class GetAnnouncementsFunctionTests
{
    private static FunctionContext CreateMockFunctionContext()
    {
        var ctx = new Mock<FunctionContext>();

        var services = new ServiceCollection();
        services.AddSingleton<ObjectSerializer>(new TestJsonObjectSerializer());
        services.Configure<WorkerOptions>(o =>
        {
            o.Serializer = new TestJsonObjectSerializer();
        });
        var provider = services.BuildServiceProvider();

        ctx.Setup(c => c.InstanceServices).Returns(provider);

        return ctx.Object;
    }

    private static TestHttpRequestData NewRequest(string queryString = "", bool withAuth = true, string token = "abc")
    {
        var ctx = CreateMockFunctionContext();
        var url = $"http://localhost:7071/api/announcements{queryString}";
        var req = new TestHttpRequestData(ctx, url, "", "GET");
        if (withAuth)
            req.Headers.Add("Authorization", $"Bearer {token}");
        return req;
    }

    [Fact]
    public async Task Run_Returns_TooManyRequests_When_RateLimited()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync("1.1.1.1", 60)).ReturnsAsync(true);

        var authMock = new Mock<IAuthService>();
        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Run_Returns_Unauthorized_When_No_Token()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var authMock = new Mock<IAuthService>();
        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest(withAuth: false);

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Default_Pagination_When_No_Query_Parameters()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Test 1", Desc = "Description 1" },
            new() { Id = "2", Title = "Test 2", Desc = "Description 2" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(2);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f => f.Page == 1 && f.PageSize == 10)), Times.Once);
        annMock.Verify(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>()), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Custom_Pagination_Parameters()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Test 1", Desc = "Description 1" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(1);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?page=2&pageSize=5");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f => f.Page == 2 && f.PageSize == 5)), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Title_Filter()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Important Notice", Desc = "Description 1" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(1);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?title=Important");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f => f.Title == "Important")), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Search_Text_Filter()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Test", Desc = "Maintenance scheduled" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(1);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?search=maintenance");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f => f.SearchText == "maintenance")), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Date_Filters()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Test", Desc = "Description" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(1);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?createdAfter=2024-01-01&createdBefore=2024-12-31");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f =>
            f.CreatedAfter.HasValue && f.CreatedBefore.HasValue)), Times.Once);
    }

    [Fact]
    public async Task Run_Limits_PageSize_To_Maximum_50()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>();

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(0);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?pageSize=100");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f => f.PageSize == 50)), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_InternalServerError_When_Service_Throws()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ThrowsAsync(new Exception("Database error"));

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Empty_Results()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>();

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(0);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>()), Times.Once);
        annMock.Verify(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>()), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_With_Complex_Filter_Combination()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var announcements = new List<Announcement>
        {
            new() { Id = "1", Title = "Important Update", Desc = "System maintenance" }
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetFilteredAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(announcements);
        annMock.Setup(a => a.GetCountAsync(It.IsAny<AnnouncementFilterDto>())).ReturnsAsync(1);

        var logger = Mock.Of<ILogger<GetAnnouncementsFunction>>();

        var fn = new GetAnnouncementsFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("?title=Important&search=maintenance&page=1&pageSize=20&createdAfter=2024-01-01");

        // Act
        var res = await fn.Run(req);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetFilteredAsync(It.Is<AnnouncementFilterDto>(f =>
            f.Title == "Important" &&
            f.SearchText == "maintenance" &&
            f.Page == 1 &&
            f.PageSize == 20 &&
            f.CreatedAfter.HasValue)), Times.Once);
    }
}
