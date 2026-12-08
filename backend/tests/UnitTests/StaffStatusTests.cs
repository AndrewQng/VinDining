using API.Data;
using API.DTOs;
using API.Models.Entities;
using API.Models.Enums;
using API.Services;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace UnitTests;

public class StaffStatusTests
{
    [Fact]
    public async Task UpdateStatusAsync_ManagerDisablesAnotherStaff_RevokesSessionAndSavesOnce()
    {
        // Arrange
        await using var db = CreateContext();
        var staff = await AddActiveStaffAsync(db, StaffRole.Waitstaff);
        var context = MockContext(db);
        var service = CreateService(context, Guid.NewGuid());

        // Act
        var updated = await service.UpdateStatusAsync(staff.Id, new ToggleStatusDto(false));

        // Assert
        Assert.True(updated);
        context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        db.ChangeTracker.Clear();
        var saved = await db.Staffs.SingleAsync();
        Assert.False(saved.IsActive);
        Assert.Null(saved.RefreshToken);
        Assert.Null(saved.RefreshTokenExpiryTime);
    }

    [Fact]
    public async Task UpdateStatusAsync_ManagerDisablesOwnAccount_RejectsWithoutSaving()
    {
        // Arrange
        await using var db = CreateContext();
        var manager = await AddActiveStaffAsync(db, StaffRole.Admin);
        await AddActiveStaffAsync(db, StaffRole.Admin);
        var context = MockContext(db);
        var service = CreateService(context, manager.Id);

        // Act
        var attempt = () => service.UpdateStatusAsync(manager.Id, new ToggleStatusDto(false));

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(attempt);
        context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(manager.IsActive);
        Assert.Equal("existing-session", manager.RefreshToken);
    }

    private static ApplicationDbContext CreateContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<Staff> AddActiveStaffAsync(ApplicationDbContext db, StaffRole role)
    {
        var staff = new Staff
        {
            Role = role,
            IsActive = true,
            RefreshToken = "existing-session",
            RefreshTokenExpiryTime = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };
        db.Staffs.Add(staff);
        await db.SaveChangesAsync();
        return staff;
    }

    private static Mock<IApplicationDbContext> MockContext(ApplicationDbContext db)
    {
        var context = new Mock<IApplicationDbContext>(MockBehavior.Strict);
        context.SetupGet(c => c.Staffs).Returns(db.Staffs);
        context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) => db.SaveChangesAsync(ct));
        return context;
    }

    private static StaffService CreateService(Mock<IApplicationDbContext> context, Guid managerId)
    {
        var caller = Mock.Of<ICurrentUserService>(user => user.UserId == managerId);
        return new StaffService(context.Object, Mock.Of<IPasswordHasher<Staff>>(), caller);
    }
}
