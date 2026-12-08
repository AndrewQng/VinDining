using System.Net;
using System.Net.Http.Headers;
using API.Data;
using API.Models.Identity;
using API.Services;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests;

public sealed class PermissionAuthorizationTests
{
    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbName = $"PermissionAuth_{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Secret", "IntegrationTestJwtSecretKey_Minimum32CharsLong2026!");
            builder.ConfigureServices(services => services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(_dbName)));
        }
    }

    [Fact]
    public async Task SignedStaffToken_ReflectsGrantChanges_AndReseedPreservesRevocation()
    {
        await using var factory = new ApiFactory();
        using var setupScope = factory.Services.CreateScope();
        var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await DatabaseSeeder.SeedRbacAsync(db);
        using var client = factory.CreateClient();

        var role = await db.Roles.SingleAsync(r => r.NormalizedName == "ADMIN");
        var permission = await db.Permissions.SingleAsync(p => p.Code == "staff.manage");
        var grant = await db.RolePermissions.SingleAsync(x => x.RoleId == role.Id && x.PermissionId == permission.Id);
        db.RolePermissions.Remove(grant);
        await db.SaveChangesAsync();

        // A subsequent seed must not restore an explicitly revoked default grant.
        await DatabaseSeeder.SeedRbacAsync(db);
        Assert.False(await db.RolePermissions.AnyAsync(x => x.RoleId == role.Id && x.PermissionId == permission.Id));

        var tokenService = setupScope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokenService.GenerateAccessToken(Guid.NewGuid(), "admin@test.local", "Admin", new[] { "Admin" }));

        var revokedResponse = await client.GetAsync("/api/admin/staff");
        Assert.Equal(HttpStatusCode.Forbidden, revokedResponse.StatusCode);

        await using (var grantScope = factory.Services.CreateAsyncScope())
        {
            var grantDb = grantScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            grantDb.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
            await grantDb.SaveChangesAsync();
        }
        var grantedResponse = await client.GetAsync("/api/admin/staff");
        Assert.Equal(HttpStatusCode.OK, grantedResponse.StatusCode);

        await using (var revokeScope = factory.Services.CreateAsyncScope())
        {
            var revokeDb = revokeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var current = await revokeDb.RolePermissions.SingleAsync(x => x.RoleId == role.Id && x.PermissionId == permission.Id);
            revokeDb.RolePermissions.Remove(current);
            await revokeDb.SaveChangesAsync();
        }
        var reRevokedResponse = await client.GetAsync("/api/admin/staff");
        Assert.Equal(HttpStatusCode.Forbidden, reRevokedResponse.StatusCode);
    }
}
