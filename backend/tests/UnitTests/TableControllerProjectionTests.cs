using System.Text.Json;
using API.Controllers;
using API.DTOs;
using API.Models.Enums;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace UnitTests;

public class TableControllerProjectionTests
{
    [Fact]
    public async Task GetTableById_AnonymousRedactsReservationAndStaffDetails()
    {
        var table = SensitiveTable();
        var tables = new Mock<ITableService>(MockBehavior.Strict);
        var orders = new Mock<IOrderService>(MockBehavior.Strict);
        var reservations = new Mock<IReservationService>(MockBehavior.Strict);
        var authorization = AuthorizationMock(canReadReservation: false, canReadOrder: false);
        tables.Setup(s => s.GetTableByIdAsync(table.Id, default)).ReturnsAsync(table);

        var result = await new TableController(tables.Object, orders.Object, reservations.Object, authorization.Object)
            .GetTableByIdAsync(table.Id, default);
        var json = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, JsonSerializerOptions.Web);

        Assert.Equal(JsonValueKind.Null, json.GetProperty("currentReservationCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("guestCount").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("activeReservation").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("table").GetProperty("currentReservationCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("table").GetProperty("guestCount").ValueKind);
        orders.VerifyNoOtherCalls();
        reservations.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetTableById_StaffWithReservationPermissionKeepsReservationDetails()
    {
        var table = SensitiveTable();
        var tables = new Mock<ITableService>(MockBehavior.Strict);
        var orders = new Mock<IOrderService>(MockBehavior.Strict);
        var reservations = new Mock<IReservationService>(MockBehavior.Strict);
        var authorization = AuthorizationMock(canReadReservation: true, canReadOrder: false);
        var detail = new ReservationDetailDto(
            Guid.NewGuid(), "BOOK-TABLE", "Guest", "0900000000", null, table.Id, table.TableNumber,
            DateTime.UtcNow.AddHours(2), 2, ReservationStatus.Confirmed, null, null, null);
        tables.Setup(s => s.GetTableByIdAsync(table.Id, default)).ReturnsAsync(table);
        reservations.Setup(s => s.GetReservationByCodeAsync(table.CurrentReservationCode!, default)).ReturnsAsync(detail);

        var result = await new TableController(tables.Object, orders.Object, reservations.Object, authorization.Object)
            .GetTableByIdAsync(table.Id, default);
        var json = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, JsonSerializerOptions.Web);

        Assert.Equal(table.CurrentReservationCode, json.GetProperty("currentReservationCode").GetString());
        Assert.Equal(table.GuestCount, json.GetProperty("guestCount").GetInt32());
        Assert.Equal(table.CurrentReservationCode, json.GetProperty("table").GetProperty("currentReservationCode").GetString());
        Assert.NotEqual(JsonValueKind.Null, json.GetProperty("activeReservation").ValueKind);
        orders.VerifyNoOtherCalls();
    }

    private static TableDto SensitiveTable() => new(
        Guid.NewGuid(), "A-01", 4, TableZone.MainHall, TableStatus.Reserved,
        CurrentReservationCode: "BOOK-TABLE", GuestCount: 3,
        AssignedStaffId: Guid.NewGuid(), AssignedStaffName: "Staff", CurrentOrderId: Guid.NewGuid());

    private static Mock<IAuthorizationService> AuthorizationMock(bool canReadReservation, bool canReadOrder)
    {
        var authorization = new Mock<IAuthorizationService>(MockBehavior.Strict);
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), (object?)null, "Permission:reservation.read"))
            .ReturnsAsync(canReadReservation ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), (object?)null, "Permission:order.read"))
            .ReturnsAsync(canReadOrder ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        return authorization;
    }
}
