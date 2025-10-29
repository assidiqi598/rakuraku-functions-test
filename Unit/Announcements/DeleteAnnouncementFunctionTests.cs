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
/// Unit tests for DeleteAnnouncementFunction
/// Tests various scenarios including authentication, authorization, validation, and error handling
/// </summary>
public class DeleteAnnouncementFunctionTests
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

    private static TestHttpRequestData NewRequest(string id = "test-id", bool withAuth = true, string token = "abc")
    {
        var ctx = CreateMockFunctionContext();
        var req = new TestHttpRequestData(ctx, $"http://localhost:7071/api/announcements/{id}", "", "DELETE");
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
        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req, "test-id");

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
        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest(withAuth: false);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Run_Returns_Forbidden_When_User_Not_Admin()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "User" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Id_Is_Empty()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req, "");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Id_Is_Null()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest();

        // Act
        var res = await fn.Run(req, null!);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_NotFound_When_Announcement_Does_Not_Exist()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("non-existent-id")).ReturnsAsync((Announcement?)null);

        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("non-existent-id");

        // Act
        var res = await fn.Run(req, "non-existent-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
        annMock.Verify(a => a.GetByIdAsync("non-existent-id"), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_InternalServerError_When_Delete_Fails()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Test", Desc = "Test Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.DeleteAsync("test-id")).ReturnsAsync(false);

        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("test-id");

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.DeleteAsync("test-id"), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_InternalServerError_When_Service_Throws()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ThrowsAsync(new Exception("Database error"));

        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("test-id");

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Run_Returns_OK_When_Valid_Request()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Test", Desc = "Test Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.DeleteAsync("test-id")).ReturnsAsync(true);

        var logger = Mock.Of<ILogger<DeleteAnnouncementFunction>>();

        var fn = new DeleteAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("test-id");

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.DeleteAsync("test-id"), Times.Once);
    }
}
