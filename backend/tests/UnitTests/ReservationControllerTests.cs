using System.Text.Json;
using API.Controllers;
using API.DTOs;
using API.Middlewares;
using API.Models.Common;
using API.Models.Enums;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace UnitTests;

public class ReservationControllerTests
{
    private readonly Mock<IReservationService> reservations = new(MockBehavior.Strict);
    private readonly Mock<IPaymentGateway> gateway = new(MockBehavior.Strict);
    private readonly DefaultHttpContext http = new();

    private ReservationController CreateController(string environmentName = "Testing")
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environmentName);
        http.RequestServices = new ServiceCollection()
            .AddSingleton(env.Object)
            .BuildServiceProvider();

        return new(reservations.Object, gateway.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    [Fact]
    public async Task GetReservationByCodeAsync_KnownCode_Returns200WithReservation()
    {
        // Arrange
        var detail = new ReservationDetailDto(Guid.NewGuid(), "BOOK-01", "Guest", "0900000000", null,
            Guid.NewGuid(), "A1", new DateTime(2030, 1, 1), 2, ReservationStatus.Confirmed, null, null, null);
        reservations.Setup(s => s.GetReservationByCodeAsync(detail.BookingCode, detail.PhoneNumber, default))
            .ReturnsAsync(detail);
        var controller = CreateController();

        // Act
        var result = await controller.GetReservationByCodeAsync(detail.BookingCode, phoneNumber: detail.PhoneNumber);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(StatusCodes.Status200OK, ok.StatusCode);
        Assert.Equal(detail, Assert.IsType<ReservationDetailDto>(ok.Value));
    }

    [Fact]
    public async Task PublicReservationMutations_ForwardPhoneOwnershipProof()
    {
        var cancel = new CancelReservationDto("BOOK-01", "Đổi kế hoạch", "0900000000");
        reservations.Setup(s => s.CancelReservationAsync(cancel, default))
            .ReturnsAsync(new CancelReservationResultDto(true, cancel.BookingCode, "Cancelled", false, 0m, "ok"));
        var confirm = new ConfirmDepositDto("BOOK-01", "TX-01", PhoneNumber: "0900000000");
        reservations.Setup(s => s.ConfirmDepositAsync(confirm, default)).ReturnsAsync(true);
        var controller = CreateController();

        var directCancel = await controller.CancelReservationAsync(cancel, default);
        var patchCancel = await controller.CancelReservationByCodeAsync(
            "BOOK-01", new CancelReservationBodyDto(cancel.Reason, cancel.PhoneNumber), default);
        var confirmResult = await controller.ConfirmDepositAsync(confirm, default);

        Assert.Equal(StatusCodes.Status200OK, Assert.IsType<OkObjectResult>(directCancel).StatusCode);
        Assert.Equal(StatusCodes.Status200OK, Assert.IsType<OkObjectResult>(patchCancel).StatusCode);
        Assert.Equal(StatusCodes.Status200OK, Assert.IsType<OkObjectResult>(confirmResult).StatusCode);
        reservations.Verify(s => s.CancelReservationAsync(
            It.Is<CancelReservationDto>(d => d.BookingCode == "BOOK-01" && d.PhoneNumber == "0900000000"), default),
            Times.Exactly(2));
        reservations.Verify(s => s.ConfirmDepositAsync(
            It.Is<ConfirmDepositDto>(d => d.BookingCode == "BOOK-01" && d.PhoneNumber == "0900000000"), default),
            Times.Once);
    }

    [Fact]
    public async Task ConfirmDepositAsync_OutsideDevelopmentOrTesting_ThrowsUnauthorized()
    {
        var confirm = new ConfirmDepositDto("BOOK-01", "TX-01", PhoneNumber: "0900000000");
        var controller = CreateController(environmentName: Environments.Production);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.ConfirmDepositAsync(confirm, default));
        reservations.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateReservationAsync_ValidRequest_Returns201WithBookingCode()
    {
        // Arrange
        var request = new CreateReservationDto("Guest", "0900000000", "guest@example.test", Guid.NewGuid(),
            new DateTime(2030, 1, 1), 2);
        var booking = new CreateReservationResultDto(Guid.NewGuid(), "BOOK-01", 100_000m,
            "/pay/BOOK-01", request.ReservationTime.AddMinutes(-15));
        reservations.Setup(s => s.CreateReservationAsync(request, default)).ReturnsAsync(booking);
        var controller = CreateController();

        // Act
        var result = await controller.CreateReservationAsync(request, default);

        // Assert
        var created = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal(booking, Assert.IsType<CreateReservationResultDto>(created.Value));
    }

    [Fact]
    public async Task ProcessVnPayQueryCallbackAsync_InvalidChecksum_Returns400WithoutProcessingPayment()
    {
        // Arrange
        var callback = new VnPayIpnDto(vnp_TxnRef: "BOOK-01");
        http.Request.QueryString = new QueryString("?vnp_TxnRef=BOOK-01");
        gateway.Setup(g => g.VerifyIpnSignature(callback,
            It.Is<IDictionary<string, string>>(p => p["vnp_TxnRef"] == "BOOK-01"))).Returns(false);
        var controller = CreateController();

        // Act
        var result = await controller.ProcessVnPayQueryCallbackAsync(callback, default);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, badRequest.StatusCode);
        var payload = JsonSerializer.SerializeToElement(badRequest.Value);
        Assert.Equal("97", payload.GetProperty("RspCode").GetString());
        Assert.False(payload.GetProperty("Success").GetBoolean());
        reservations.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetReservationByCodeAsync_UnknownCode_Returns404ThroughExceptionMiddleware()
    {
        // Arrange
        const string code = "BOOK-MISSING";
        const string message = "Reservation was not found.";
        const string phone = "0900000000";
        reservations.Setup(s => s.GetReservationByCodeAsync(code, phone, default))
            .ThrowsAsync(new KeyNotFoundException(message));
        var controller = CreateController();
        var middleware = new GlobalExceptionMiddleware(async _ => { await controller.GetReservationByCodeAsync(code, phoneNumber: phone); },
            NullLogger<GlobalExceptionMiddleware>.Instance);
        using var body = new MemoryStream();
        http.Response.Body = body;

        // Act
        await middleware.InvokeAsync(http);

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);
        Assert.Equal("application/json", http.Response.ContentType);
        body.Position = 0;
        var error = await JsonSerializer.DeserializeAsync<ApiErrorResponse>(body, JsonSerializerOptions.Web);
        Assert.NotNull(error);
        Assert.False(error.Success);
        Assert.Equal(StatusCodes.Status404NotFound, error.StatusCode);
        Assert.Equal(message, error.Message);
    }
}
