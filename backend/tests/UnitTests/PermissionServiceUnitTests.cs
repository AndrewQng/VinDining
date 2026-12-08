using System.Security.Claims;
using API.Authorization;
using API.Data;
using API.Models.Identity;
using API.Services;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace UnitTests;

public sealed class PermissionHandlerUnitTests
{
    [Fact]
    public async Task HandleAsync_AuthenticatedUserWithPermission_SucceedsAndQueriesOnce()
    {
        var permissions = new Mock<IPermissionService>(MockBehavior.Strict);
        permissions.Setup(x => x.HasPermissionAsync(
                It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Admin" })),
                "staff.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var handler = new PermissionHandler(permissions.Object);
        var requirement = new PermissionRequirement("staff.manage");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Role, "Admin") }, "test"));
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
        permissions.Verify(x => x.HasPermissionAsync(
            It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Admin" })),
            "staff.manage", It.IsAny<CancellationToken>()), Times.Once);
        permissions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HandleAsync_AuthenticatedUserWithoutPermission_DoesNotSucceedAndQueriesOnce()
    {
        var permissions = new Mock<IPermissionService>(MockBehavior.Strict);
        permissions.Setup(x => x.HasPermissionAsync(
                It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Waitstaff" })),
                "staff.manage", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var handler = new PermissionHandler(permissions.Object);
        var requirement = new PermissionRequirement("staff.manage");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Role, "Waitstaff") }, "test"));
        var context = new AuthorizationHandlerContext(new[] { requirement }, user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        permissions.Verify(x => x.HasPermissionAsync(
            It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Waitstaff" })),
            "staff.manage", It.IsAny<CancellationToken>()), Times.Once);
        permissions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HandleAsync_UnauthenticatedUser_DoesNotQueryPermissionService()
    {
        var permissions = new Mock<IPermissionService>(MockBehavior.Strict);
        var handler = new PermissionHandler(permissions.Object);
        var requirement = new PermissionRequirement("staff.manage");
        var context = new AuthorizationHandlerContext(
            new[] { requirement }, new ClaimsPrincipal(new ClaimsIdentity()), null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
        permissions.Verify(x => x.HasPermissionAsync(
            It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        permissions.VerifyNoOtherCalls();
    }
}

public sealed class PermissionServiceUnitTests
{
    [Fact]
    public async Task HasPermissionAsync_GrantedRolePermission_ReturnsTrue()
    {
        await using var db = CreateContext();
        var (role, permission) = await SeedGrantAsync(db);

        var result = await new PermissionService(db).HasPermissionAsync(new[] { role.Name! }, permission.Code);

        Assert.True(result);
    }

    [Fact]
    public async Task HasPermissionAsync_MissingRolePermission_ReturnsFalse()
    {
        await using var db = CreateContext();
        var role = new ApplicationRole("Waitstaff") { NormalizedName = "WAITSTAFF" };
        db.Roles.Add(role);
        await db.SaveChangesAsync();

        var result = await new PermissionService(db).HasPermissionAsync(new[] { "Waitstaff" }, "staff.manage");

        Assert.False(result);
    }

    [Fact]
    public async Task HasPermissionAsync_SameScopeCachesMissingGrant_FreshScopeSeesGrant()
    {
        await using var db = CreateContext();
        var role = new ApplicationRole("Waitstaff") { NormalizedName = "WAITSTAFF" };
        var permission = new Permission { Id = Guid.NewGuid(), Code = "staff.manage" };
        db.Roles.Add(role);
        db.Permissions.Add(permission);
        await db.SaveChangesAsync();
        var sameScope = new PermissionService(db);

        Assert.False(await sameScope.HasPermissionAsync(new[] { "Waitstaff" }, permission.Code));
        db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        await db.SaveChangesAsync();

        Assert.False(await sameScope.HasPermissionAsync(new[] { "Waitstaff" }, permission.Code));
        Assert.True(await new PermissionService(db).HasPermissionAsync(new[] { "Waitstaff" }, permission.Code));
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase($"PermissionUnit_{Guid.NewGuid():N}").Options);

    private static async Task<(ApplicationRole Role, Permission Permission)> SeedGrantAsync(ApplicationDbContext db)
    {
        var role = new ApplicationRole("Admin") { NormalizedName = "ADMIN" };
        var permission = new Permission { Id = Guid.NewGuid(), Code = "staff.manage" };
        db.Roles.Add(role);
        db.Permissions.Add(permission);
        db.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        await db.SaveChangesAsync();
        return (role, permission);
    }
}
