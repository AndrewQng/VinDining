using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using API.Data;
using API.Models.Entities;
using API.Models.Enums;
using API.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UnitTests.Rbac;

public sealed class RbacWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string TestJwtSecret = "RbacIntegrationTestJwtSecretKey_Minimum32Chars2026!";

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _dbName = $"VinDiningRbacIt_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Secret", TestJwtSecret);
        builder.UseSetting("Jwt:Issuer", "VinDining");
        builder.UseSetting("Jwt:Audience", "VinDiningClient");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();

            var efConfigs = services
                .Where(d => d.ServiceType.IsGenericType &&
                            d.ServiceType.GetGenericTypeDefinition().FullName ==
                            "Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration`1" &&
                            d.ServiceType.GetGenericArguments()[0] == typeof(ApplicationDbContext))
                .ToList();
            foreach (var descriptor in efConfigs)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                       .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        });
    }

    public async Task<SeededRbacContext> SeedAsync()
    {
        await DatabaseSeeder.SeedAsync(Services);

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();

        var waitstaff = await db.Staffs.AsNoTracking().SingleAsync(s => s.Username == "mai.tt");
        var expediter = await db.Staffs.AsNoTracking().SingleAsync(s => s.Username == "quan.lm");
        var cashier = await db.Staffs.AsNoTracking().SingleAsync(s => s.Username == "ha.pt");
        var admin = await db.Staffs.AsNoTracking().SingleAsync(s => s.Username == "long.dh");

        var tables = await db.Tables.AsNoTracking().ToListAsync();
        var categories = await db.Categories.AsNoTracking().ToListAsync();
        var menuItems = await db.MenuItems.AsNoTracking().ToListAsync();
        var tastingMenus = await db.TastingMenus.AsNoTracking().ToListAsync();

        var waitstaffToken = jwt.GenerateAccessToken(waitstaff.Id, waitstaff.Email, waitstaff.FullName, new[] { "Waitstaff" });
        var expediterToken = jwt.GenerateAccessToken(expediter.Id, expediter.Email, expediter.FullName, new[] { "Expediter" });
        var cashierToken = jwt.GenerateAccessToken(cashier.Id, cashier.Email, cashier.FullName, new[] { "Cashier" });
        var adminToken = jwt.GenerateAccessToken(admin.Id, admin.Email, admin.FullName, new[] { "Admin" });
        var managerAliasToken = jwt.GenerateAccessToken(admin.Id, admin.Email, admin.FullName, new[] { "Manager" });
        var guestRoleToken = jwt.GenerateAccessToken(Guid.NewGuid(), "guest.token@vindining.vn", "Guest Token", new[] { "Guest" });

        return new SeededRbacContext(
            Waitstaff: waitstaff,
            Expediter: expediter,
            Cashier: cashier,
            Admin: admin,
            WaitstaffToken: waitstaffToken,
            ExpediterToken: expediterToken,
            CashierToken: cashierToken,
            AdminToken: adminToken,
            ManagerAliasToken: managerAliasToken,
            GuestRoleToken: guestRoleToken,
            TableB01: tables.Single(t => t.TableNumber == "B01"),
            TableB02: tables.Single(t => t.TableNumber == "B02"),
            TableB03: tables.Single(t => t.TableNumber == "B03"),
            TableB04: tables.Single(t => t.TableNumber == "B04"),
            TableB05: tables.Single(t => t.TableNumber == "B05"),
            TableB06: tables.Single(t => t.TableNumber == "B06"),
            TableV01: tables.Single(t => t.TableNumber == "V01"),
            TableV02: tables.Single(t => t.TableNumber == "V02"),
            AppetizerCategory: categories.Single(c => c.Name == "Khai vị"),
            AppetizerItem: menuItems.Single(m => m.Name == "Súp bào ngư thượng hạng"),
            MainCourseItem: menuItems.Single(m => m.Name == "Bò Wagyu A5 sốt nấm Truffle"),
            DessertItem: menuItems.Single(m => m.Name == "Bánh Soufflé sô-cô-la"),
            BeverageItem: menuItems.Single(m => m.Name == "Nước khoáng có ga"),
            TastingMenu: tastingMenus.Single(tm => tm.Name == "Set Menu Thượng Hạng"));
    }

    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        string? bearerToken = null,
        object? jsonBody = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        if (jsonBody != null)
        {
            request.Content = JsonContent.Create(jsonBody, options: JsonOpts);
        }

        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.False(string.IsNullOrWhiteSpace(body), $"Expected JSON body for {(int)response.StatusCode}, got empty.");
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    public static async Task<JsonElement> AssertErrorEnvelopeAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var json = await ReadJsonAsync(response);
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal((int)expectedStatus, json.GetProperty("statusCode").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("message").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("traceId").GetString()));
        Assert.True(json.TryGetProperty("timestamp", out var ts));
        Assert.True(DateTime.TryParse(ts.GetString(), out _));
        return json;
    }

    public async Task<Reservation> SeedReservationAsync(
        Guid tableId,
        string bookingCode,
        string guestName,
        string phoneNumber,
        ReservationStatus status,
        DateTime reservationTime,
        int partySize = 4,
        DepositStatus? depositStatus = DepositStatus.Paid,
        decimal depositAmount = 1_000_000m,
        DateTime? cancelledAt = null,
        string? cancelledReason = null,
        TableStatus? tableStatus = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var guest = await db.Guests.FirstOrDefaultAsync(g => g.PhoneNumber == phoneNumber);
        if (guest == null)
        {
            guest = new Guest
            {
                Id = Guid.NewGuid(),
                FullName = guestName,
                PhoneNumber = phoneNumber,
                Email = $"{bookingCode.ToLowerInvariant()}@guest.test"
            };
            db.Guests.Add(guest);
        }

        var table = await db.Tables.FirstAsync(t => t.Id == tableId);
        if (tableStatus.HasValue)
        {
            table.Status = tableStatus.Value;
        }

        var reservation = new Reservation
        {
            Id = Guid.NewGuid(),
            BookingCode = bookingCode,
            GuestId = guest.Id,
            TableId = tableId,
            ReservationTime = reservationTime,
            PartySize = partySize,
            DurationMinutes = 120,
            Status = status,
            CancelledAt = cancelledAt,
            CancelledReason = cancelledReason,
            CreatedAt = DateTime.UtcNow.AddHours(-2)
        };

        db.Reservations.Add(reservation);
        db.ReservationTables.Add(new ReservationTable
        {
            ReservationId = reservation.Id,
            TableId = tableId,
            IsPrimary = true
        });

        if (depositStatus.HasValue)
        {
            db.Deposits.Add(new Deposit
            {
                Id = Guid.NewGuid(),
                ReservationId = reservation.Id,
                Amount = depositAmount,
                TransactionId = depositStatus == DepositStatus.Pending ? string.Empty : $"VNP-{bookingCode}",
                PaymentMethod = PaymentMethod.BankTransfer,
                Status = depositStatus.Value,
                PaidAt = depositStatus == DepositStatus.Pending ? null : DateTime.UtcNow.AddHours(-2),
                RefundAmount = depositStatus == DepositStatus.Refunded ? depositAmount : null
            });
        }

        await db.SaveChangesAsync();
        return reservation;
    }

    public async Task<(Order Order, OrderItem ServedItem)> SeedOccupiedTableWithServedOrderAsync(
        Guid tableId,
        Guid staffId,
        MenuItem menuItem,
        int quantity = 2,
        Guid? reservationId = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var table = await db.Tables.FirstAsync(t => t.Id == tableId);
        table.Status = TableStatus.Occupied;
        table.CurrentGuestCount = 2;

        var now = DateTime.UtcNow;
        var order = new Order
        {
            Id = Guid.NewGuid(),
            TableId = tableId,
            ReservationId = reservationId,
            CreateById = staffId,
            Status = OrderStatus.Processing,
            OpenedAt = now.AddMinutes(-20)
        };

        var orderItem = new OrderItem
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            MenuItemId = menuItem.Id,
            Quantity = quantity,
            UnitPrice = menuItem.Price,
            Status = OrderItemStatus.Served,
            FiredAt = now.AddMinutes(-15),
            ServedAt = now.AddMinutes(-5),
            ServedById = staffId
        };

        order.OrderItems.Add(orderItem);
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        return (order, orderItem);
    }
}

public sealed record SeededRbacContext(
    Staff Waitstaff,
    Staff Expediter,
    Staff Cashier,
    Staff Admin,
    string WaitstaffToken,
    string ExpediterToken,
    string CashierToken,
    string AdminToken,
    string ManagerAliasToken,
    string GuestRoleToken,
    Table TableB01,
    Table TableB02,
    Table TableB03,
    Table TableB04,
    Table TableB05,
    Table TableB06,
    Table TableV01,
    Table TableV02,
    Category AppetizerCategory,
    MenuItem AppetizerItem,
    MenuItem MainCourseItem,
    MenuItem DessertItem,
    MenuItem BeverageItem,
    TastingMenu TastingMenu
);
