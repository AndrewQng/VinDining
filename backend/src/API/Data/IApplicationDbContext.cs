using API.Models.Entities;
using API.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace API.Services.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Staff> Staffs { get; }
    DbSet<Guest> Guests { get; }
    DbSet<Table> Tables { get; }
    DbSet<Category> Categories { get; }
    DbSet<MenuItem> MenuItems { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<ReservationTable> ReservationTables { get; }
    DbSet<Deposit> Deposits { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<Feedback> Feedbacks { get; }
    DbSet<TastingMenu> TastingMenus { get; }
    DbSet<TastingMenuItem> TastingMenuItems { get; }
    DbSet<Permission> Permissions { get; }
    DbSet<RolePermission> RolePermissions { get; }

    int SaveChanges();
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
