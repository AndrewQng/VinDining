using API.Models.Common;
using API.Models.Enums;

namespace API.Models.Entities;

public class Table : BaseEntity, IHasCreatedAt
{
    public string TableNumber { get; set; } = string.Empty;
    public int Capacity { get; set; }
    public TableZone Zone { get; set; } = TableZone.MainHall;
    public TableStatus Status { get; set; } = TableStatus.Available;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int PosX { get; set; } = 0;
    public int PosY { get; set; } = 0;
    public DateTime? CheckoutRequestedAt { get; set; }
    public int? CurrentGuestCount { get; set; }

    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
    public ICollection<ReservationTable> ReservationTables { get; set; } = new List<ReservationTable>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
