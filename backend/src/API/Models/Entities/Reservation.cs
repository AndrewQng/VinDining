using API.Models.Common;
using API.Models.Enums;

namespace API.Models.Entities;

public class Reservation : BaseEntity, IHasCreatedAt
{
    public string BookingCode { get; set; } = string.Empty;

    public Guid GuestId { get; set; }
    public Guest Guest { get; set; } = null!;

    public Guid TableId { get; set; }
    public Table Table { get; set; } = null!;

    public Guid? PreOrderedTastingMenuId { get; set; }
    public TastingMenu? PreOrderedTastingMenu { get; set; }

    public DateTime ReservationTime { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Pending;
    public string? Note { get; set; }
    public int PartySize { get; set; }
    public int DurationMinutes { get; set; } = 120;
    public DateTime? CancelledAt { get; set; }
    public string? CancelledReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Deposit? Deposit { get; set; }
    public ICollection<ReservationTable> ReservationTables { get; set; } = new List<ReservationTable>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
    public ICollection<Feedback> Feedbacks { get; set; } = new List<Feedback>();

    public IReadOnlyList<Guid> GetAssignedTableIds()
    {
        if (ReservationTables.Count == 0)
            return TableId == Guid.Empty ? Array.Empty<Guid>() : new[] { TableId };

        return ReservationTables
            .OrderByDescending(rt => rt.IsPrimary)
            .ThenBy(rt => rt.Table?.TableNumber ?? string.Empty, StringComparer.Ordinal)
            .Select(rt => rt.TableId)
            .Distinct()
            .ToList();
    }

    public IReadOnlyList<Table> GetAssignedTables()
    {
        var tables = ReservationTables
            .OrderByDescending(rt => rt.IsPrimary)
            .ThenBy(rt => rt.Table?.TableNumber ?? string.Empty, StringComparer.Ordinal)
            .Select(rt => rt.Table)
            .Where(t => t != null)
            .DistinctBy(t => t.Id)
            .ToList();

        if (tables.Count == 0 && Table != null)
            tables.Add(Table);

        return tables;
    }
}
