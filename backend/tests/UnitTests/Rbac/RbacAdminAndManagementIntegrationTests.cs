using System.Net;
using API.DTOs;
using API.Models.Enums;

namespace UnitTests.Rbac;

public class RbacAdminAndManagementIntegrationTests
{
    [Fact]
    public async Task AdminManagementEndpoints_WithoutToken_Return401()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var dummyId = Guid.NewGuid();
        var endpoints = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, "/api/admin/categories", null),
            (HttpMethod.Post, "/api/admin/categories", new CreateCategoryDto("Đặc biệt")),
            (HttpMethod.Get, "/api/admin/menu-items", null),
            (HttpMethod.Post, "/api/admin/menu-items", new CreateMenuItemDto("Món test", 100_000m, CategoryId: data.AppetizerCategory.Id)),
            (HttpMethod.Get, "/api/admin/tasting-menus", null),
            (HttpMethod.Get, "/api/admin/staff", null),
            (HttpMethod.Post, "/api/admin/staff", new CreateStaffDto("Staff", "st_unauth", "Pass123", "st_unauth@vn.vn")),
            (HttpMethod.Post, "/api/admin/tables", new CreateTableDto("T-UNAUTH", 4, TableZone.MainHall)),
            (HttpMethod.Put, "/api/admin/tables/layout", new UpdateFloorPlanDto(new List<TablePositionDto> { new(data.TableB01.Id, 10, 20) })),
            (HttpMethod.Get, "/api/admin/refunds", null),
            (HttpMethod.Post, $"/api/admin/reservations/{dummyId}/manual-refund", new ManualRefundDto("Note", 500_000m, true)),
            (HttpMethod.Get, "/api/admin/reports/dashboard", null),
            (HttpMethod.Get, "/api/admin/reports/export", null),
            (HttpMethod.Get, "/api/feedbacks", null),
            (HttpMethod.Get, "/api/manager/feedbacks", null)
        };

        foreach (var (method, url, body) in endpoints)
        {
            var res = await RbacWebApplicationFactory.SendAsync(client, method, url, jsonBody: body);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(res, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task AdminMenuManagement_EnforcesMenuManagePermissionAndVerifiesJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var catDto = new CreateCategoryDto("Món đặc sản", "Món đặc biệt theo mùa");
        foreach (var deniedToken in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken })
        {
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/menu-items", deniedToken),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/admin/categories", deniedToken, catDto),
                HttpStatusCode.Forbidden);
        }

        // Admin creates category, menu item, updates item, toggles availability, creates tasting menu, and deletes item
        var catRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/admin/categories", data.AdminToken, catDto);
        Assert.Equal(HttpStatusCode.Created, catRes.StatusCode);
        var catJson = await RbacWebApplicationFactory.ReadJsonAsync(catRes);
        var catId = catJson.GetProperty("id").GetGuid();
        Assert.True(catJson.GetProperty("success").GetBoolean());

        var createDishRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/manager/menu-items",
            data.AdminToken,
            new CreateMenuItemDto("Gan ngỗng Pháp áp chảo", 750_000m, "Phục vụ kèm sốt quả mọng", null, true, CourseType.Appetizer, catId, 14));
        Assert.Equal(HttpStatusCode.Created, createDishRes.StatusCode);
        var dishJson = await RbacWebApplicationFactory.ReadJsonAsync(createDishRes);
        var dishId = dishJson.GetProperty("id").GetGuid();
        Assert.Equal("Gan ngỗng Pháp áp chảo", dishJson.GetProperty("name").GetString());
        Assert.Equal(750_000m, dishJson.GetProperty("price").GetDecimal());
        Assert.True(dishJson.GetProperty("isAvailable").GetBoolean());

        var updateDishRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/admin/menu-items/{dishId}",
            data.AdminToken,
            new UpdateMenuItemDto("Gan ngỗng Pháp thượng hạng", 820_000m, "Phiên bản đặc biệt", null, true, CourseType.Appetizer, catId, 16));
        Assert.Equal(HttpStatusCode.OK, updateDishRes.StatusCode);
        var updatedDishJson = await RbacWebApplicationFactory.ReadJsonAsync(updateDishRes);
        Assert.Equal(820_000m, updatedDishJson.GetProperty("price").GetDecimal());

        var toggleRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/admin/menu-items/{dishId}/availability",
            data.AdminToken,
            new ToggleAvailabilityDto(false, "Hết nguyên liệu"));
        Assert.Equal(HttpStatusCode.OK, toggleRes.StatusCode);
        var toggleJson = await RbacWebApplicationFactory.ReadJsonAsync(toggleRes);
        Assert.False(toggleJson.GetProperty("isAvailable").GetBoolean());
        Assert.Equal("SoldOut", toggleJson.GetProperty("status").GetString());

        var tmRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/admin/tasting-menus",
            data.AdminToken,
            new CreateTastingMenuDto(
                "Set Menu Mùa Đông",
                1_950_000m,
                "Thực đơn 3 món",
                new List<CreateTastingMenuItemDto>
                {
                    new(data.AppetizerItem.Id, CourseType.Appetizer, 1),
                    new(data.MainCourseItem.Id, CourseType.MainCourse, 2),
                    new(data.DessertItem.Id, CourseType.Dessert, 3)
                }));
        Assert.Equal(HttpStatusCode.Created, tmRes.StatusCode);
        var tmJson = await RbacWebApplicationFactory.ReadJsonAsync(tmRes);
        Assert.Equal("Set Menu Mùa Đông", tmJson.GetProperty("name").GetString());
        Assert.Equal(3, tmJson.GetProperty("items").GetArrayLength());

        var deleteRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/admin/menu-items/{dishId}", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);
        Assert.True((await RbacWebApplicationFactory.ReadJsonAsync(deleteRes)).GetProperty("deleted").GetBoolean());
    }

    [Fact]
    public async Task AdminStaffManagement_EnforcesStaffManagePermissionAndVerifiesJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var createStaffDto = new CreateStaffDto(
            "Nguyễn Bảo Ngọc",
            "ngoc.nb",
            "Staff@2026",
            "ngoc.nb@vindining.vn",
            StaffRole.Waitstaff,
            "0909111222");

        foreach (var deniedToken in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken })
        {
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/staff", deniedToken),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/admin/staff", deniedToken, createStaffDto),
                HttpStatusCode.Forbidden);
        }

        var createRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/admin/staff", data.AdminToken, createStaffDto);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createdJson = await RbacWebApplicationFactory.ReadJsonAsync(createRes);
        var staffId = createdJson.GetProperty("id").GetGuid();
        Assert.True(createdJson.GetProperty("success").GetBoolean());
        Assert.Equal("ngoc.nb", createdJson.GetProperty("username").GetString());
        Assert.Equal("Waitstaff", createdJson.GetProperty("role").GetString());
        Assert.True(createdJson.GetProperty("isActive").GetBoolean());

        var detailRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/manager/staff/{staffId}", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        Assert.Equal("ngoc.nb@vindining.vn", (await RbacWebApplicationFactory.ReadJsonAsync(detailRes)).GetProperty("email").GetString());

        var updateRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/admin/staff/{staffId}",
            data.AdminToken,
            new UpdateStaffDto("Nguyễn Bảo Ngọc", "ngoc.nb@vindining.vn", StaffRole.Cashier, "0909111333"));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        Assert.Equal("Cashier", (await RbacWebApplicationFactory.ReadJsonAsync(updateRes)).GetProperty("role").GetString());

        var resetRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/admin/staff/{staffId}/reset-password",
            data.AdminToken,
            new ResetPasswordDto("NewPass@2026"));
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
        Assert.Equal("NewPass@2026", (await RbacWebApplicationFactory.ReadJsonAsync(resetRes)).GetProperty("temporaryPassword").GetString());

        var lockRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/admin/staff/{staffId}/status",
            data.AdminToken,
            new ToggleStatusDto(false));
        Assert.Equal(HttpStatusCode.OK, lockRes.StatusCode);
        Assert.False((await RbacWebApplicationFactory.ReadJsonAsync(lockRes)).GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task AdminTableConfiguration_EnforcesTableConfigurePermissionAndVerifiesJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var createTableDto = new CreateTableDto("V99", 6, TableZone.VIP, 120, 180);
        foreach (var deniedToken in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken })
        {
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/admin/tables", deniedToken, createTableDto),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(
                    client, HttpMethod.Put, "/api/admin/tables/layout", deniedToken,
                    new UpdateFloorPlanDto(new List<TablePositionDto> { new(data.TableB01.Id, 100, 120) })),
                HttpStatusCode.Forbidden);
        }

        var createRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/admin/tables", data.AdminToken, createTableDto);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createJson = await RbacWebApplicationFactory.ReadJsonAsync(createRes);
        var tableId = createJson.GetProperty("tableId").GetGuid();
        Assert.Equal("V99", createJson.GetProperty("tableNumber").GetString());
        Assert.Equal(6, createJson.GetProperty("capacity").GetInt32());

        var updateRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/admin/tables/{tableId}",
            data.AdminToken,
            new UpdateTableDto("V99", 8, TableZone.VIP, 160, 220, true));
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updateJson = await RbacWebApplicationFactory.ReadJsonAsync(updateRes);
        Assert.Equal(8, updateJson.GetProperty("capacity").GetInt32());

        var layoutRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Put,
            "/api/admin/tables/layout",
            data.AdminToken,
            new UpdateFloorPlanDto(new List<TablePositionDto> { new(tableId, 320, 400) }));
        Assert.Equal(HttpStatusCode.OK, layoutRes.StatusCode);
        var layoutJson = await RbacWebApplicationFactory.ReadJsonAsync(layoutRes);
        Assert.Equal(1, layoutJson.GetProperty("updatedCount").GetInt32());

        var deleteRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/admin/tables/{tableId}", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);
        Assert.True((await RbacWebApplicationFactory.ReadJsonAsync(deleteRes)).GetProperty("deleted").GetBoolean());
    }

    [Fact]
    public async Task AdminRefundManagement_EnforcesRefundManagePermissionAndVerifiesJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var cancelledResv = await factory.SeedReservationAsync(
            data.TableV01.Id,
            "BOOK-REFUND-01",
            "Hoàng Lan Chi",
            "0907778899",
            ReservationStatus.Cancelled,
            DateTime.UtcNow.AddHours(2),
            partySize: 4,
            depositStatus: DepositStatus.Forfeited,
            depositAmount: 1_500_000m,
            cancelledAt: DateTime.UtcNow.AddMinutes(-15),
            cancelledReason: "Khách hủy dưới 4 tiếng do sự cố");

        var manualRefundDto = new ManualRefundDto("Phê duyệt hoàn tiền ngoại lệ do lý do y tế", 1_500_000m, IsApproved: true, Approved: true);

        foreach (var deniedToken in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken })
        {
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/refunds", deniedToken),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(
                    client, HttpMethod.Post, $"/api/admin/reservations/{cancelledResv.Id}/manual-refund", deniedToken, manualRefundDto),
                HttpStatusCode.Forbidden);
        }

        var listRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/refunds", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var listJson = await RbacWebApplicationFactory.ReadJsonAsync(listRes);
        Assert.Contains(listJson.EnumerateArray(), r => r.GetProperty("bookingCode").GetString() == "BOOK-REFUND-01");

        var approveRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/admin/reservations/{cancelledResv.Id}/manual-refund",
            data.AdminToken,
            manualRefundDto);
        Assert.Equal(HttpStatusCode.OK, approveRes.StatusCode);
        var approveJson = await RbacWebApplicationFactory.ReadJsonAsync(approveRes);
        Assert.True(approveJson.GetProperty("success").GetBoolean());
        Assert.Equal("BOOK-REFUND-01", approveJson.GetProperty("bookingCode").GetString());
        Assert.Equal("Cancelled_Refunded", approveJson.GetProperty("status").GetString());
        Assert.Equal("Refunded", approveJson.GetProperty("deposit").GetProperty("status").GetString());
    }

    [Fact]
    public async Task AdminReportsAndFeedbacks_EnforceReportAndFeedbackPermissionsAndVerifyJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        // Seed a completed dining session + invoice + guest feedback
        var (order, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableB03.Id,
            data.Waitstaff.Id,
            data.AppetizerItem,
            quantity: 2);

        var settleRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/invoices/settle", data.CashierToken,
            new SettleInvoiceDto(order.Id, PaymentMethod.Cash));
        Assert.Equal(HttpStatusCode.OK, settleRes.StatusCode);
        var invoiceId = (await RbacWebApplicationFactory.ReadJsonAsync(settleRes)).GetProperty("invoiceId").GetGuid();

        var fbCreate = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/feedbacks",
            jsonBody: new SubmitFeedbackDto(invoiceId, 5, "Phục vụ rất chu đáo"));
        Assert.Equal(HttpStatusCode.Created, fbCreate.StatusCode);

        // report.read & feedback.read: Waitstaff, Expediter, Cashier -> 403; Admin -> 200
        foreach (var deniedToken in new[] { data.WaitstaffToken, data.ExpediterToken, data.CashierToken })
        {
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/reports/dashboard", deniedToken),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/admin/reports/export", deniedToken),
                HttpStatusCode.Forbidden);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
                await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/feedbacks", deniedToken),
                HttpStatusCode.Forbidden);
        }

        var dashRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/dashboard", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, dashRes.StatusCode);
        var dashJson = await RbacWebApplicationFactory.ReadJsonAsync(dashRes);
        Assert.True(dashJson.GetProperty("hasData").GetBoolean());
        Assert.True(dashJson.GetProperty("totalRevenue").GetDecimal() > 0m);
        Assert.Equal(1, dashJson.GetProperty("totalOrders").GetInt32());
        Assert.Equal(5.0, dashJson.GetProperty("averageRating").GetDouble());

        var exportExcelRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/manager/reports/export?format=excel", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, exportExcelRes.StatusCode);
        var exportJson = await RbacWebApplicationFactory.ReadJsonAsync(exportExcelRes);
        Assert.Equal("excel", exportJson.GetProperty("format").GetString());
        Assert.EndsWith(".xlsx", exportJson.GetProperty("fileName").GetString());

        var exportCsvRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/export", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, exportCsvRes.StatusCode);
        Assert.Equal("text/csv", exportCsvRes.Content.Headers.ContentType?.MediaType);
        Assert.True((await exportCsvRes.Content.ReadAsByteArrayAsync()).Length > 0);

        var fbListRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/feedbacks", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, fbListRes.StatusCode);
        var fbListJson = await RbacWebApplicationFactory.ReadJsonAsync(fbListRes);
        Assert.Single(fbListJson.EnumerateArray());
        Assert.Equal(5, fbListJson[0].GetProperty("rating").GetInt32());
        Assert.Equal("Phục vụ rất chu đáo", fbListJson[0].GetProperty("comment").GetString());
    }
}
