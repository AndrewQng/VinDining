using System.Net;
using System.Text.Json;
using API.DTOs;
using API.Models.Enums;

namespace UnitTests.Rbac;

public class RbacOrderAndKitchenIntegrationTests
{
    [Fact]
    public async Task OrderAndPassEndpoints_WithoutToken_Return401()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var dummyOrderId = Guid.NewGuid();
        var dummyItemId = Guid.NewGuid();

        var endpoints = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Post, "/api/orders", new CreateOrderDto(data.TableB03.Id, Items: new List<OrderItemRequestDto> { new(data.AppetizerItem.Id, 1) })),
            (HttpMethod.Get, $"/api/orders/{dummyOrderId}", null),
            (HttpMethod.Get, $"/api/orders/table/{data.TableB03.Id}", null),
            (HttpMethod.Post, $"/api/orders/{dummyOrderId}/items", new AddItemsDto(new List<OrderItemRequestDto> { new(data.DessertItem.Id, 1) })),
            (HttpMethod.Post, $"/api/orders/{dummyOrderId}/fire-course", new FireCourseDto(CourseType.MainCourse)),
            (HttpMethod.Patch, $"/api/orders/{dummyOrderId}/items/{dummyItemId}/cancel", new CancelItemDto("Hủy")),
            (HttpMethod.Delete, $"/api/orders/{dummyOrderId}/items/{dummyItemId}", null),
            (HttpMethod.Patch, $"/api/orders/{dummyOrderId}/items/{dummyItemId}/serve", null),
            (HttpMethod.Post, $"/api/orders/{dummyOrderId}/items/{dummyItemId}/remake", new RemakeItemDto("Làm lại")),
            (HttpMethod.Patch, $"/api/orders/{dummyOrderId}/items/{dummyItemId}/remake", new RemakeItemDto("Làm lại")),
            (HttpMethod.Get, "/api/orders/pass/history", null)
        };

        foreach (var (method, url, body) in endpoints)
        {
            var res = await RbacWebApplicationFactory.SendAsync(client, method, url, jsonBody: body);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(res, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task OrderCreateReadUpdateFireAndCancel_EnforceRbacMatrixAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        // Seat B03 and B04 via walk-in
        Assert.Equal(HttpStatusCode.OK, (await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/walk-in", data.WaitstaffToken,
            new WalkInDto("Khách B03", "0901010101", 2))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/tables/{data.TableB04.Id}/walk-in", data.WaitstaffToken,
            new WalkInDto("Khách B04", "0902020202", 2))).StatusCode);

        var createDto = new CreateOrderDto(
            data.TableB03.Id,
            Items: new List<OrderItemRequestDto>
            {
                new(data.AppetizerItem.Id, 1, "Ít tiêu"),
                new(data.MainCourseItem.Id, 1, "Medium")
            });

        // order.create: Expediter & Cashier -> 403; Waitstaff -> 201; Admin -> 201
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/orders", data.ExpediterToken, createDto),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/orders", data.CashierToken, createDto),
            HttpStatusCode.Forbidden);

        var waitCreate = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/orders", data.WaitstaffToken, createDto);
        Assert.Equal(HttpStatusCode.Created, waitCreate.StatusCode);
        var createdJson = await RbacWebApplicationFactory.ReadJsonAsync(waitCreate);
        var orderId = createdJson.GetProperty("id").GetGuid();
        Assert.Equal(orderId, createdJson.GetProperty("orderId").GetGuid());
        Assert.Equal(data.TableB03.Id, createdJson.GetProperty("tableId").GetGuid());
        Assert.Equal("Processing", createdJson.GetProperty("status").GetString());
        Assert.Equal(2, createdJson.GetProperty("items").GetArrayLength());

        // Admin also allowed to create order on B04
        var adminCreate = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/order", data.AdminToken,
            new CreateOrderDto(data.TableB04.Id, Items: new List<OrderItemRequestDto> { new(data.AppetizerItem.Id, 1) }));
        Assert.Equal(HttpStatusCode.Created, adminCreate.StatusCode);

        // order.read: Guest role -> 403; Waitstaff, Expediter, Cashier, Admin -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/orders/{orderId}", data.GuestRoleToken),
            HttpStatusCode.Forbidden);

        foreach (var token in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken, data.AdminToken })
        {
            var detailRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/orders/{orderId}", token);
            Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
            var detailJson = await RbacWebApplicationFactory.ReadJsonAsync(detailRes);
            Assert.Equal(orderId, detailJson.GetProperty("id").GetGuid());
            Assert.Equal("B03", detailJson.GetProperty("tableNumber").GetString());

            var byTableRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/orders/table/{data.TableB03.Id}", token);
            Assert.Equal(HttpStatusCode.OK, byTableRes.StatusCode);
        }

        // order.update (add items): Expediter & Cashier -> 403; Waitstaff -> 200
        var addItemsDto = new AddItemsDto(new List<OrderItemRequestDto>
        {
            new(data.DessertItem.Id, 1),
            new(data.BeverageItem.Id, 1)
        });
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/orders/{orderId}/items", data.ExpediterToken, addItemsDto),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/orders/{orderId}/items", data.CashierToken, addItemsDto),
            HttpStatusCode.Forbidden);

        var addRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/orders/{orderId}/items", data.WaitstaffToken, addItemsDto);
        Assert.Equal(HttpStatusCode.OK, addRes.StatusCode);
        var addJson = await RbacWebApplicationFactory.ReadJsonAsync(addRes);
        Assert.True(addJson.GetProperty("success").GetBoolean());
        Assert.Equal(2, addJson.GetProperty("addedCount").GetInt32());
        Assert.Equal(4, addJson.GetProperty("items").GetArrayLength());

        var itemsArray = addJson.GetProperty("items").EnumerateArray().ToList();
        var dessertItemId = itemsArray.Single(i => i.GetProperty("menuItemId").GetGuid() == data.DessertItem.Id).GetProperty("id").GetGuid();
        var beverageItemId = itemsArray.Single(i => i.GetProperty("menuItemId").GetGuid() == data.BeverageItem.Id).GetProperty("id").GetGuid();

        // course.fire: Expediter & Cashier -> 403; Waitstaff -> 200
        var fireDto = new FireCourseDto(CourseType.MainCourse, IsPriority: true);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/orders/{orderId}/fire-course", data.ExpediterToken, fireDto),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/orders/{orderId}/fire-course", data.CashierToken, fireDto),
            HttpStatusCode.Forbidden);

        var fireRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/orders/{orderId}/fire-course", data.WaitstaffToken, fireDto);
        Assert.Equal(HttpStatusCode.OK, fireRes.StatusCode);
        var fireJson = await RbacWebApplicationFactory.ReadJsonAsync(fireRes);
        Assert.True(fireJson.GetProperty("success").GetBoolean());
        Assert.Equal(1, fireJson.GetProperty("firedCount").GetInt32());

        // order.update (cancel item PATCH & DELETE): Expediter & Cashier -> 403; Waitstaff -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{dessertItemId}/cancel", data.ExpediterToken, new CancelItemDto("Khách đổi ý")),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Delete, $"/api/orders/{orderId}/items/{beverageItemId}", data.CashierToken),
            HttpStatusCode.Forbidden);

        var cancelPatchRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{dessertItemId}/cancel", data.WaitstaffToken, new CancelItemDto("Khách no"));
        Assert.Equal(HttpStatusCode.OK, cancelPatchRes.StatusCode);
        Assert.True((await RbacWebApplicationFactory.ReadJsonAsync(cancelPatchRes)).GetProperty("success").GetBoolean());

        var cancelDeleteRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/orders/{orderId}/items/{beverageItemId}", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, cancelDeleteRes.StatusCode);
        Assert.True((await RbacWebApplicationFactory.ReadJsonAsync(cancelDeleteRes)).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task ExpediterPassEndpoints_ServeRemakeAndHistory_EnforceRbacMatrixAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        // Seat B03 and create order with Appetizer + MainCourse (both fired)
        Assert.Equal(HttpStatusCode.OK, (await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/walk-in", data.WaitstaffToken,
            new WalkInDto("Khách Pass", "0903030303", 2))).StatusCode);

        var createRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/orders", data.WaitstaffToken,
            new CreateOrderDto(data.TableB03.Id, Items: new List<OrderItemRequestDto>
            {
                new(data.AppetizerItem.Id, 1),
                new(data.MainCourseItem.Id, 1)
            }));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var orderJson = await RbacWebApplicationFactory.ReadJsonAsync(createRes);
        var orderId = orderJson.GetProperty("id").GetGuid();
        var items = orderJson.GetProperty("items").EnumerateArray().ToList();
        var appItemId = items.Single(i => i.GetProperty("menuItemId").GetGuid() == data.AppetizerItem.Id).GetProperty("id").GetGuid();
        var mainItemId = items.Single(i => i.GetProperty("menuItemId").GetGuid() == data.MainCourseItem.Id).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/orders/{orderId}/fire-course", data.WaitstaffToken,
            new FireCourseDto(CourseType.MainCourse))).StatusCode);

        // Public Wall KDS endpoint works anonymously
        var kdsRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/orders/kitchen/pending");
        Assert.Equal(HttpStatusCode.OK, kdsRes.StatusCode);
        var kdsJson = await RbacWebApplicationFactory.ReadJsonAsync(kdsRes);
        Assert.True(kdsJson.GetArrayLength() >= 2);

        // item.serve: Waitstaff & Cashier -> 403; Expediter -> 200; Admin -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{appItemId}/serve", data.WaitstaffToken),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{appItemId}/serve", data.CashierToken),
            HttpStatusCode.Forbidden);

        var expServeRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{appItemId}/serve", data.ExpediterToken);
        Assert.Equal(HttpStatusCode.OK, expServeRes.StatusCode);
        var expServeJson = await RbacWebApplicationFactory.ReadJsonAsync(expServeRes);
        Assert.True(expServeJson.GetProperty("success").GetBoolean());
        Assert.Equal("Served", expServeJson.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, expServeJson.GetProperty("servedAt").ValueKind);

        // item.remake (POST & PATCH): Waitstaff & Cashier -> 403; Expediter & Admin -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Post, $"/api/orders/{orderId}/items/{mainItemId}/remake", data.WaitstaffToken, new RemakeItemDto("Nguội")),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{mainItemId}/remake", data.CashierToken, new RemakeItemDto("Nguội")),
            HttpStatusCode.Forbidden);

        var expRemakeRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/orders/{orderId}/items/{mainItemId}/remake", data.ExpediterToken, new RemakeItemDto("Chưa đạt độ chín"));
        Assert.Equal(HttpStatusCode.OK, expRemakeRes.StatusCode);
        var remakeJson = await RbacWebApplicationFactory.ReadJsonAsync(expRemakeRes);
        Assert.True(remakeJson.GetProperty("success").GetBoolean());
        Assert.Equal("Preparing", remakeJson.GetProperty("status").GetString());
        Assert.True(remakeJson.GetProperty("isRemake").GetBoolean());
        Assert.Equal(1, remakeJson.GetProperty("remakeCount").GetInt32());

        var adminPatchRemakeRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{mainItemId}/remake", data.AdminToken, new RemakeItemDto("Trang trí lại"));
        Assert.Equal(HttpStatusCode.OK, adminPatchRemakeRes.StatusCode);
        var patchRemakeJson = await RbacWebApplicationFactory.ReadJsonAsync(adminPatchRemakeRes);
        Assert.True(patchRemakeJson.GetProperty("success").GetBoolean());
        Assert.Equal(2, patchRemakeJson.GetProperty("remakeCount").GetInt32());

        // Admin serves MainCourse
        var adminServeRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/orders/{orderId}/items/{mainItemId}/serve", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, adminServeRes.StatusCode);

        // pass.read: Waitstaff & Cashier -> 403; Expediter & Admin -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/orders/pass/history", data.WaitstaffToken),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/orders/pass/history", data.CashierToken),
            HttpStatusCode.Forbidden);

        var passHistoryRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/orders/pass/history", data.ExpediterToken);
        Assert.Equal(HttpStatusCode.OK, passHistoryRes.StatusCode);
        var passHistoryJson = await RbacWebApplicationFactory.ReadJsonAsync(passHistoryRes);
        Assert.True(passHistoryJson.GetArrayLength() >= 2);
        var servedMain = passHistoryJson.EnumerateArray().Single(i => i.GetProperty("orderItemId").GetGuid() == mainItemId);
        Assert.Equal("B03", servedMain.GetProperty("tableNumber").GetString());
        Assert.Equal(2, servedMain.GetProperty("remakeCount").GetInt32());
    }
}
