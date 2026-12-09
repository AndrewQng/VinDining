using System.Net;
using API.Data;
using API.DTOs;
using API.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests.Rbac;

public class RbacAuthAndPolicyIntegrationTests
{
    [Fact]
    public async Task AuthEndpoints_WithoutToken_Return401WithStandardErrorEnvelope()
    {
        await using var factory = new RbacWebApplicationFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();

        var meRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/auth/me");
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(meRes, HttpStatusCode.Unauthorized);

        var logoutRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/auth/logout");
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(logoutRes, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("mai.tt", "Waitstaff", "Waitstaff")]
    [InlineData("quan.lm", "Expediter", "Expediter")]
    [InlineData("ha.pt", "Cashier", "Cashier")]
    [InlineData("long.dh", "Admin", "Manager")]
    public async Task AuthLoginAndMeAndLogout_ForEachSeededRole_Return200AndExpectedProfile(
        string username,
        string expectedRole,
        string expectedUserProfileRole)
    {
        await using var factory = new RbacWebApplicationFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();

        var loginRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            jsonBody: new LoginDto(username, "VinDining@2026"));

        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var loginJson = await RbacWebApplicationFactory.ReadJsonAsync(loginRes);

        var token = loginJson.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.False(string.IsNullOrWhiteSpace(loginJson.GetProperty("refreshToken").GetString()));
        Assert.Equal(username, loginJson.GetProperty("username").GetString());
        Assert.Equal(expectedRole, loginJson.GetProperty("role").GetString());

        var userProfile = loginJson.GetProperty("user");
        Assert.Equal(username, userProfile.GetProperty("username").GetString());
        Assert.Equal(expectedUserProfileRole, userProfile.GetProperty("role").GetString());

        var meRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/auth/me", token);
        Assert.Equal(HttpStatusCode.OK, meRes.StatusCode);
        var meJson = await RbacWebApplicationFactory.ReadJsonAsync(meRes);
        Assert.Equal(username, meJson.GetProperty("username").GetString());
        Assert.Equal(expectedRole, meJson.GetProperty("role").GetString());
        Assert.True(meJson.GetProperty("isActive").GetBoolean());

        var logoutRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/auth/logout", token);
        Assert.Equal(HttpStatusCode.OK, logoutRes.StatusCode);
        var logoutJson = await RbacWebApplicationFactory.ReadJsonAsync(logoutRes);
        Assert.False(string.IsNullOrWhiteSpace(logoutJson.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task AuthLogin_InvalidPasswordOrInactiveStaffOrTamperedJwt_Return401()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var wrongPassRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            jsonBody: new LoginDto("mai.tt", "WrongPassword123"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(wrongPassRes, HttpStatusCode.Unauthorized);

        var tamperedRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Get,
            "/api/auth/me",
            bearerToken: data.AdminToken + "tampered");
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(tamperedRes, HttpStatusCode.Unauthorized);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var staff = await db.Staffs.SingleAsync(s => s.Id == data.Waitstaff.Id);
            staff.IsActive = false;
            await db.SaveChangesAsync();
        }

        var inactiveLoginRes = await RbacWebApplicationFactory.SendAsync(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            jsonBody: new LoginDto("mai.tt", "VinDining@2026"));
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(inactiveLoginRes, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UnprivilegedGuestRole_Gets403_WhileManagerAliasMapsToAdminPermissions()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var (order, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableB03.Id,
            data.Waitstaff.Id,
            data.AppetizerItem);

        // Guest role has no seeded RolePermissions -> 403 across protected policies
        var guestOrderRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/orders/{order.Id}", data.GuestRoleToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(guestOrderRes, HttpStatusCode.Forbidden);

        var guestResvRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/reservations", data.GuestRoleToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(guestResvRes, HttpStatusCode.Forbidden);

        var guestStaffRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/staff", data.GuestRoleToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(guestStaffRes, HttpStatusCode.Forbidden);

        // Manager role claim normalizes to Admin in PermissionService
        var managerStaffRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/staff", data.ManagerAliasToken);
        Assert.Equal(HttpStatusCode.OK, managerStaffRes.StatusCode);
        var staffList = await RbacWebApplicationFactory.ReadJsonAsync(managerStaffRes);
        Assert.True(staffList.GetArrayLength() >= 4);

        var managerReportRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/manager/reports/dashboard", data.ManagerAliasToken);
        Assert.Equal(HttpStatusCode.OK, managerReportRes.StatusCode);
        var reportJson = await RbacWebApplicationFactory.ReadJsonAsync(managerReportRes);
        Assert.True(reportJson.TryGetProperty("totalRevenue", out _));
        Assert.True(reportJson.TryGetProperty("revenueByZone", out _));
    }

    [Fact]
    public async Task DynamicDatabaseRolePermissionChange_IsEnforcedOnNextHttpRequest()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        // Initially Admin is allowed (200) and Cashier is denied (403) for report.read
        var initialAdmin = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/dashboard", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, initialAdmin.StatusCode);

        var initialCashier = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/dashboard", data.CashierToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(initialCashier, HttpStatusCode.Forbidden);

        // Revoke report.read from Admin and grant it to Cashier
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adminRole = await db.Roles.SingleAsync(r => r.NormalizedName == "ADMIN");
            var cashierRole = await db.Roles.SingleAsync(r => r.NormalizedName == "CASHIER");
            var reportPerm = await db.Permissions.SingleAsync(p => p.Code == "report.read");

            var adminGrant = await db.RolePermissions
                .SingleAsync(rp => rp.RoleId == adminRole.Id && rp.PermissionId == reportPerm.Id);
            db.RolePermissions.Remove(adminGrant);
            db.RolePermissions.Add(new RolePermission { RoleId = cashierRole.Id, PermissionId = reportPerm.Id });
            await db.SaveChangesAsync();
        }

        var revokedAdmin = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/dashboard", data.AdminToken);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(revokedAdmin, HttpStatusCode.Forbidden);

        var grantedCashier = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, "/api/admin/reports/dashboard", data.CashierToken);
        Assert.Equal(HttpStatusCode.OK, grantedCashier.StatusCode);
        var reportJson = await RbacWebApplicationFactory.ReadJsonAsync(grantedCashier);
        Assert.True(reportJson.TryGetProperty("totalOrders", out _));
        Assert.True(reportJson.TryGetProperty("totalReservations", out _));
    }
}
