using System.Net;
using System.Text.Json;
using API.DTOs;
using API.Models.Enums;

namespace UnitTests.Rbac;

public class RbacReservationAndTableIntegrationTests
{
    [Fact]
    public async Task ReservationAndTableProtectedEndpoints_WithoutToken_Return401()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var endpoints = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, "/api/reservations", null),
            (HttpMethod.Post, "/api/reservations/BOOK-NONE/no-show", new NoShowReservationDto("Khách vắng")),
            (HttpMethod.Post, $"/api/tables/{data.TableB01.Id}/check-in", new CheckInDto("BOOK-NONE")),
            (HttpMethod.Post, $"/api/tables/{data.TableB01.Id}/walk-in", new WalkInDto("Khách", "0901112222", 2)),
            (HttpMethod.Patch, $"/api/tables/{data.TableB01.Id}/status", new UpdateTableStatusDto(TableStatus.Cleaning)),
            (HttpMethod.Post, $"/api/tables/{data.TableB01.Id}/transfer", new TransferTableDto(data.TableB02.Id)),
            (HttpMethod.Post, "/api/tables/merge", new MergeTablesDto(new List<Guid> { data.TableB01.Id, data.TableB02.Id }, data.TableB01.Id)),
            (HttpMethod.Get, "/api/service-calls/active", null),
            (HttpMethod.Patch, $"/api/service-calls/{Guid.NewGuid()}/complete", null)
        };

        foreach (var (method, url, body) in endpoints)
        {
            var res = await RbacWebApplicationFactory.SendAsync(client, method, url, jsonBody: body);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(res, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task ReservationReadAndNoShow_EnforceRbacMatrixAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        await factory.SeedReservationAsync(
            data.TableV01.Id,
            "BOOK-READ-01",
            "Nguyễn Minh Anh",
            "0901234567",
            ReservationStatus.Confirmed,
            DateTime.UtcNow.AddHours(3),
            partySize: 4,
            tableStatus: TableStatus.Reserved);

        await factory.SeedReservationAsync(
            data.TableV02.Id,
            "BOOK-NOSHOW-01",
            "Trần Quốc Bảo",
            "0907654321",
            ReservationStatus.Confirmed,
            DateTime.UtcNow.AddMinutes(-30),
            partySize: 4,
            tableStatus: TableStatus.Reserved);

        // reservation.read: Expediter denied (403); Waitstaff, Cashier, Admin allowed (200)
        var expRead = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/reservations", data.ExpediterToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expRead, HttpStatusCode.Forbidden);

        foreach (var token in new[] { data.WaitstaffToken, data.CashierToken, data.AdminToken })
        {
            var res = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/reservations", token);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var list = await RbacWebApplicationFactory.ReadJsonAsync(res);
            Assert.True(list.GetArrayLength() >= 2);
            var item = list.EnumerateArray().Single(r => r.GetProperty("bookingCode").GetString() == "BOOK-READ-01");
            Assert.Equal("Nguyễn Minh Anh", item.GetProperty("guestName").GetString());
            Assert.Equal("0901234567", item.GetProperty("phoneNumber").GetString());
            Assert.Equal("Confirmed", item.GetProperty("status").GetString());
        }

        // reservation.noshow: Expediter denied (403); Waitstaff allowed (200)
        var expNoShow = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations/BOOK-NOSHOW-01/no-show",
            data.ExpediterToken,
            new NoShowReservationDto("Quá giờ hẹn 15 phút"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expNoShow, HttpStatusCode.Forbidden);

        var waitNoShow = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations/BOOK-NOSHOW-01/no-show",
            data.WaitstaffToken,
            new NoShowReservationDto("Quá giờ hẹn 15 phút"));
        Assert.Equal(HttpStatusCode.OK, waitNoShow.StatusCode);
        var noShowJson = await RbacWebApplicationFactory.ReadJsonAsync(waitNoShow);
        Assert.True(noShowJson.GetProperty("success").GetBoolean());
        Assert.Equal("BOOK-NOSHOW-01", noShowJson.GetProperty("bookingCode").GetString());
        Assert.Equal("Cancelled", noShowJson.GetProperty("status").GetString());
        Assert.False(noShowJson.GetProperty("isRefunded").GetBoolean());
        Assert.Equal(0m, noShowJson.GetProperty("refundAmount").GetDecimal());
    }

    [Fact]
    public async Task GuestReservationLookupConfirmAndCancel_EnforcePhoneOwnershipProof()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        const string ownerPhone = "0912345678";
        const string intruderPhone = "0988887777";

        var createRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations",
            jsonBody: new CreateReservationDto(
                "Phạm Gia Huy",
                ownerPhone,
                "huy.pham@guest.vn",
                data.TableB03.Id,
                DateTime.UtcNow.AddHours(8),
                4,
                "Bàn yên tĩnh"));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createJson = await RbacWebApplicationFactory.ReadJsonAsync(createRes);
        var bookingCode = createJson.GetProperty("bookingCode").GetString()!;
        Assert.Equal(2_000_000m, createJson.GetProperty("depositAmount").GetDecimal());

        // Missing phone proof -> 400 Bad Request
        var missingPhone = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/reservations/{bookingCode}");
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(missingPhone, HttpStatusCode.BadRequest);

        // Wrong guest phone -> 401 Unauthorized on lookup, confirm-deposit, and both cancel routes
        var wrongLookup = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/reservations/{bookingCode}?phoneNumber={intruderPhone}");
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(wrongLookup, HttpStatusCode.Unauthorized);

        var wrongConfirm = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations/confirm-deposit",
            jsonBody: new ConfirmDepositDto(bookingCode, "TX-INTRUDER", PaymentMethod.BankTransfer, intruderPhone));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(wrongConfirm, HttpStatusCode.Unauthorized);

        var wrongCancelPost = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations/cancel",
            jsonBody: new CancelReservationDto(bookingCode, "Hủy trái phép", intruderPhone));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(wrongCancelPost, HttpStatusCode.Unauthorized);

        var wrongCancelPatch = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/reservations/{bookingCode}/cancel",
            jsonBody: new CancelReservationBodyDto("Hủy trái phép", intruderPhone));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(wrongCancelPatch, HttpStatusCode.Unauthorized);

        // Owner phone succeeds on confirm-deposit, lookup, and cancel
        var ownerConfirm = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/reservations/confirm-deposit",
            jsonBody: new ConfirmDepositDto(bookingCode, "TX-OWNER-01", PaymentMethod.BankTransfer, ownerPhone));
        Assert.Equal(HttpStatusCode.OK, ownerConfirm.StatusCode);
        var confirmJson = await RbacWebApplicationFactory.ReadJsonAsync(ownerConfirm);
        Assert.True(confirmJson.GetProperty("success").GetBoolean());

        var ownerLookup = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/reservations/{bookingCode}?phoneNumber={ownerPhone}");
        Assert.Equal(HttpStatusCode.OK, ownerLookup.StatusCode);
        var lookupJson = await RbacWebApplicationFactory.ReadJsonAsync(ownerLookup);
        Assert.Equal(bookingCode, lookupJson.GetProperty("bookingCode").GetString());
        Assert.Equal(ownerPhone, lookupJson.GetProperty("phoneNumber").GetString());
        Assert.Equal("Confirmed", lookupJson.GetProperty("status").GetString());

        var ownerCancel = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/reservations/{bookingCode}/cancel",
            jsonBody: new CancelReservationBodyDto("Thay đổi lịch trình", ownerPhone));
        Assert.Equal(HttpStatusCode.OK, ownerCancel.StatusCode);
        var cancelJson = await RbacWebApplicationFactory.ReadJsonAsync(ownerCancel);
        Assert.True(cancelJson.GetProperty("success").GetBoolean());
        Assert.Equal("Cancelled", cancelJson.GetProperty("status").GetString());
        Assert.True(cancelJson.GetProperty("isRefunded").GetBoolean());
        Assert.Equal(2_000_000m, cancelJson.GetProperty("refundAmount").GetDecimal());
    }

    [Fact]
    public async Task TableCheckInWalkInStatusTransferAndMerge_EnforceRbacMatrixAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        await factory.SeedReservationAsync(
            data.TableV01.Id,
            "BOOK-CHK-01",
            "Lê Thu Thảo",
            "0902223333",
            ReservationStatus.Confirmed,
            DateTime.UtcNow.AddMinutes(15),
            partySize: 4,
            tableStatus: TableStatus.Reserved);

        await factory.SeedReservationAsync(
            data.TableV02.Id,
            "BOOK-CHK-02",
            "Vũ Hoàng Nam",
            "0904445555",
            ReservationStatus.Confirmed,
            DateTime.UtcNow.AddMinutes(20),
            partySize: 4,
            tableStatus: TableStatus.Reserved);

        // table.checkin (check-in): Expediter -> 403; Waitstaff -> 200; Cashier -> 200
        var expCheckIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableV01.Id}/check-in",
            data.ExpediterToken,
            new CheckInDto("BOOK-CHK-01"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expCheckIn, HttpStatusCode.Forbidden);

        var waitCheckIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableV01.Id}/check-in",
            data.WaitstaffToken,
            new CheckInDto("BOOK-CHK-01"));
        Assert.Equal(HttpStatusCode.OK, waitCheckIn.StatusCode);
        var waitCheckInJson = await RbacWebApplicationFactory.ReadJsonAsync(waitCheckIn);
        Assert.True(waitCheckInJson.GetProperty("success").GetBoolean());
        Assert.Equal("Occupied", waitCheckInJson.GetProperty("table").GetProperty("status").GetString());

        var cashierCheckIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableV02.Id}/check-in",
            data.CashierToken,
            new CheckInDto("BOOK-CHK-02"));
        Assert.Equal(HttpStatusCode.OK, cashierCheckIn.StatusCode);

        // table.checkin (walk-in): Expediter -> 403; Cashier -> 200
        var expWalkIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/walk-in",
            data.ExpediterToken,
            new WalkInDto("Khách lẻ", "0906667777", 2));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expWalkIn, HttpStatusCode.Forbidden);

        var cashierWalkIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/walk-in",
            data.CashierToken,
            new WalkInDto("Khách lẻ", "0906667777", 2));
        Assert.Equal(HttpStatusCode.OK, cashierWalkIn.StatusCode);
        var walkInJson = await RbacWebApplicationFactory.ReadJsonAsync(cashierWalkIn);
        Assert.True(walkInJson.GetProperty("success").GetBoolean());
        Assert.Equal(data.TableB01.Id, walkInJson.GetProperty("tableId").GetGuid());
        Assert.Equal("Occupied", walkInJson.GetProperty("status").GetString());
        Assert.Equal(2, walkInJson.GetProperty("guestCount").GetInt32());

        // table.status: Expediter -> 403; Waitstaff -> 200; Cashier -> 200
        var expStatus = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/tables/{data.TableB02.Id}/status",
            data.ExpediterToken,
            new UpdateTableStatusDto(TableStatus.Cleaning));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expStatus, HttpStatusCode.Forbidden);

        var waitStatus = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/tables/{data.TableB02.Id}/status",
            data.WaitstaffToken,
            new UpdateTableStatusDto(TableStatus.Cleaning));
        Assert.Equal(HttpStatusCode.OK, waitStatus.StatusCode);
        var statusJson = await RbacWebApplicationFactory.ReadJsonAsync(waitStatus);
        Assert.True(statusJson.GetProperty("success").GetBoolean());
        Assert.Equal("Cleaning", statusJson.GetProperty("status").GetString());

        var cashierStatus = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/tables/{data.TableB02.Id}/status",
            data.CashierToken,
            new UpdateTableStatusDto(TableStatus.Available));
        Assert.Equal(HttpStatusCode.OK, cashierStatus.StatusCode);

        // table.transfer: Expediter & Cashier -> 403; Waitstaff -> 200
        var expTransfer = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/transfer",
            data.ExpediterToken,
            new TransferTableDto(data.TableB02.Id, "Chuyển bàn"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expTransfer, HttpStatusCode.Forbidden);

        var cashierTransfer = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/transfer",
            data.CashierToken,
            new TransferTableDto(data.TableB02.Id, "Chuyển bàn"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(cashierTransfer, HttpStatusCode.Forbidden);

        var waitTransfer = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/transfer",
            data.WaitstaffToken,
            new TransferTableDto(data.TableB02.Id, "Khách muốn ngồi gần cửa sổ"));
        Assert.Equal(HttpStatusCode.OK, waitTransfer.StatusCode);
        var transferJson = await RbacWebApplicationFactory.ReadJsonAsync(waitTransfer);
        Assert.True(transferJson.GetProperty("success").GetBoolean());
        Assert.Equal("Cleaning", transferJson.GetProperty("sourceTable").GetProperty("status").GetString());
        Assert.Equal("Occupied", transferJson.GetProperty("targetTable").GetProperty("status").GetString());

        // table.merge: Expediter & Cashier -> 403; Waitstaff -> 200
        var mergeBody = new MergeTablesDto(new List<Guid> { data.TableB05.Id, data.TableB06.Id }, data.TableB05.Id, "Đoàn đông");
        var expMerge = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/tables/merge", data.ExpediterToken, mergeBody);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expMerge, HttpStatusCode.Forbidden);

        var cashierMerge = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/tables/merge", data.CashierToken, mergeBody);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(cashierMerge, HttpStatusCode.Forbidden);

        var waitMerge = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/tables/merge", data.WaitstaffToken, mergeBody);
        Assert.Equal(HttpStatusCode.OK, waitMerge.StatusCode);
        var mergeJson = await RbacWebApplicationFactory.ReadJsonAsync(waitMerge);
        Assert.True(mergeJson.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task TableFloorPlanAndDetail_RedactOperationalFieldsBasedOnRolePermissions()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var resv = await factory.SeedReservationAsync(
            data.TableB03.Id,
            "BOOK-REDACT-01",
            "Đinh Tuấn Kiệt",
            "0908889999",
            ReservationStatus.Completed,
            DateTime.UtcNow.AddMinutes(-10),
            partySize: 4);

        var (order, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableB03.Id,
            data.Waitstaff.Id,
            data.AppetizerItem,
            reservationId: resv.Id);

        // Anonymous: both order & reservation fields are redacted
        var anonDetail = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/tables/{data.TableB03.Id}");
        Assert.Equal(HttpStatusCode.OK, anonDetail.StatusCode);
        var anonJson = await RbacWebApplicationFactory.ReadJsonAsync(anonDetail);
        Assert.Equal(JsonValueKind.Null, anonJson.GetProperty("currentOrderId").ValueKind);
        Assert.Equal(JsonValueKind.Null, anonJson.GetProperty("currentReservationCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, anonJson.GetProperty("activeOrder").ValueKind);
        Assert.Equal(JsonValueKind.Null, anonJson.GetProperty("activeReservation").ValueKind);

        // Expediter (has order.read, lacks reservation.read): order visible, reservation redacted
        var expDetail = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/tables/{data.TableB03.Id}", data.ExpediterToken);
        Assert.Equal(HttpStatusCode.OK, expDetail.StatusCode);
        var expJson = await RbacWebApplicationFactory.ReadJsonAsync(expDetail);
        Assert.Equal(order.Id, expJson.GetProperty("currentOrderId").GetGuid());
        Assert.Equal(order.Id, expJson.GetProperty("activeOrder").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, expJson.GetProperty("currentReservationCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, expJson.GetProperty("activeReservation").ValueKind);

        // Waitstaff (has both order.read and reservation.read): both visible
        var waitDetail = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/tables/{data.TableB03.Id}", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, waitDetail.StatusCode);
        var waitJson = await RbacWebApplicationFactory.ReadJsonAsync(waitDetail);
        Assert.Equal(order.Id, waitJson.GetProperty("currentOrderId").GetGuid());
        Assert.Equal("BOOK-REDACT-01", waitJson.GetProperty("currentReservationCode").GetString());
        Assert.Equal("BOOK-REDACT-01", waitJson.GetProperty("activeReservation").GetProperty("bookingCode").GetString());

        // Floor plan list endpoint (/api/tables) also redacts anonymous vs Waitstaff
        var anonFloor = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/tables");
        Assert.Equal(HttpStatusCode.OK, anonFloor.StatusCode);
        var anonTableB03 = (await RbacWebApplicationFactory.ReadJsonAsync(anonFloor)).EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() == data.TableB03.Id);
        Assert.Equal(JsonValueKind.Null, anonTableB03.GetProperty("currentOrderId").ValueKind);
        Assert.Equal(JsonValueKind.Null, anonTableB03.GetProperty("currentReservationCode").ValueKind);

        var waitFloor = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/tables", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, waitFloor.StatusCode);
        var waitTableB03 = (await RbacWebApplicationFactory.ReadJsonAsync(waitFloor)).EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() == data.TableB03.Id);
        Assert.Equal(order.Id, waitTableB03.GetProperty("currentOrderId").GetGuid());
        Assert.Equal("BOOK-REDACT-01", waitTableB03.GetProperty("currentReservationCode").GetString());
    }

    [Fact]
    public async Task ServiceCallEndpoints_EnforceServiceCallHandlePermissionAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        // Walk-in seat B01 so guest can call service
        var walkIn = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/walk-in",
            data.WaitstaffToken,
            new WalkInDto("Khách B01", "0903332211", 2));
        Assert.Equal(HttpStatusCode.OK, walkIn.StatusCode);

        // Guest creates service call anonymously (AllowAnonymous)
        var createCall = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/tables/{data.TableB01.Id}/call-service",
            jsonBody: new ServiceCallDto(data.TableB01.Id, "Châm nước", "Thêm đá"));
        Assert.Equal(HttpStatusCode.OK, createCall.StatusCode);
        var callJson = await RbacWebApplicationFactory.ReadJsonAsync(createCall);
        var callId = callJson.GetProperty("requestId").GetGuid();
        Assert.Equal("Pending", callJson.GetProperty("status").GetString());

        // servicecall.handle: Expediter & Cashier -> 403; Waitstaff -> 200
        var expActive = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/service-calls/active", data.ExpediterToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expActive, HttpStatusCode.Forbidden);

        var cashierActive = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/service-calls/active", data.CashierToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(cashierActive, HttpStatusCode.Forbidden);

        var waitActive = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/service-calls/active", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, waitActive.StatusCode);
        var activeList = await RbacWebApplicationFactory.ReadJsonAsync(waitActive);
        Assert.Contains(activeList.EnumerateArray(), c => c.GetProperty("id").GetGuid() == callId);

        var expComplete = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/service-calls/{callId}/complete", data.ExpediterToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(expComplete, HttpStatusCode.Forbidden);

        var waitComplete = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/service-calls/{callId}/complete", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, waitComplete.StatusCode);
        var completeJson = await RbacWebApplicationFactory.ReadJsonAsync(waitComplete);
        Assert.True(completeJson.GetProperty("success").GetBoolean());
        Assert.Equal("Completed", completeJson.GetProperty("status").GetString());
    }
}
