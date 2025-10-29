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
using System.Text.Json;

namespace rakuraku_functions.Tests.Unit.Announcements;

/// <summary>
/// Unit tests for UpdateAnnouncementFunction
/// Tests various scenarios including authentication, authorization, validation, and error handling
/// </summary>
public class UpdateAnnouncementFunctionTests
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

    private static TestHttpRequestData NewRequest(string body = "{}", string id = "test-id", bool withAuth = true, string token = "abc")
    {
        var ctx = CreateMockFunctionContext();
        var req = new TestHttpRequestData(ctx, $"http://localhost:7071/api/announcements/{id}", body, "PUT");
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
        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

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
        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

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
        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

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
        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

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
        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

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

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto { Title = "Updated Title" };
        var json = JsonSerializer.Serialize(updateDto);
        var req = NewRequest(json, "non-existent-id");

        // Act
        var res = await fn.Run(req, "non-existent-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
        annMock.Verify(a => a.GetByIdAsync("non-existent-id"), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Empty_Body()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Original", Desc = "Original Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("");

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Invalid_Json()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Original", Desc = "Original Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var req = NewRequest("{ invalid json }");

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_BadRequest_When_Validation_Fails()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Original", Desc = "Original Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        // Create DTO with invalid data (desc too long)
        var updateDto = new UpdateAnnouncementDto { Desc = new string('A', 2001) }; // Exceeds 2000 character limit
        var json = JsonSerializer.Serialize(updateDto, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Run_Returns_InternalServerError_When_Update_Fails()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement { Id = "test-id", Title = "Original", Desc = "Original Description" };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.UpdateAsync("test-id", It.IsAny<Announcement>())).ReturnsAsync(false);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto { Title = "Updated Title" };
        var json = JsonSerializer.Serialize(updateDto);
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.UpdateAsync("test-id", It.IsAny<Announcement>()), Times.Once);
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

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto { Title = "Updated Title" };
        var json = JsonSerializer.Serialize(updateDto);
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Run_Returns_OK_When_Valid_Request_With_Partial_Update()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement
        {
            Id = "test-id",
            Title = "Original Title",
            Desc = "Original Description",
            CreatedAt = DateTime.UtcNow.AddDays(-1)
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.UpdateAsync("test-id", It.IsAny<Announcement>())).ReturnsAsync(true);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto { Title = "Updated Title" }; // Only update title
        var json = JsonSerializer.Serialize(updateDto);
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.UpdateAsync("test-id", It.IsAny<Announcement>()), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_When_Valid_Request_With_Full_Update()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement
        {
            Id = "test-id",
            Title = "Original Title",
            Desc = "Original Description",
            CreatedAt = DateTime.UtcNow.AddDays(-1)
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.UpdateAsync("test-id", It.IsAny<Announcement>())).ReturnsAsync(true);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto
        {
            Title = "Updated Title",
            Desc = "Updated Description"
        };
        var json = JsonSerializer.Serialize(updateDto, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        Console.WriteLine(res);

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.UpdateAsync("test-id", It.Is<Announcement>(x =>
            x.Title == "Updated Title" &&
            x.Desc == "Updated Description"
        )), Times.Once);
    }

    [Fact]
    public async Task Run_Returns_OK_When_Valid_Request_With_Empty_Fields()
    {
        // Arrange
        var rlMock = new Mock<IRateLimiter>();
        rlMock.Setup(r => r.GetClientIp(It.IsAny<HttpRequestData>())).Returns("1.1.1.1");
        rlMock.Setup(r => r.IsRateLimitedAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(false);

        var user = new User { Id = "u1", Role = "Admin" };

        var authMock = new Mock<IAuthService>();
        authMock.Setup(a => a.ValidateAccessTokenAsync("abc")).ReturnsAsync(user);

        var existingAnnouncement = new Announcement
        {
            Id = "test-id",
            Title = "Original Title",
            Desc = "Original Description",
            CreatedAt = DateTime.UtcNow.AddDays(-1)
        };

        var annMock = new Mock<IAnnouncementService>();
        annMock.Setup(a => a.GetByIdAsync("test-id")).ReturnsAsync(existingAnnouncement);
        annMock.Setup(a => a.UpdateAsync("test-id", It.IsAny<Announcement>())).ReturnsAsync(true);

        var logger = Mock.Of<ILogger<UpdateAnnouncementFunction>>();

        var fn = new UpdateAnnouncementFunction(rlMock.Object, authMock.Object, annMock.Object, logger);

        var updateDto = new UpdateAnnouncementDto(); // Empty DTO - should keep original values
        var json = JsonSerializer.Serialize(updateDto);
        var req = NewRequest(json);

        // Act
        var res = await fn.Run(req, "test-id");

        // Assert
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        annMock.Verify(a => a.GetByIdAsync("test-id"), Times.Once);
        annMock.Verify(a => a.UpdateAsync("test-id", It.Is<Announcement>(a =>
            a.Title == "Original Title" &&
            a.Desc == "Original Description" &&
            a.CreatedAt == existingAnnouncement.CreatedAt)), Times.Once);
    }
}
