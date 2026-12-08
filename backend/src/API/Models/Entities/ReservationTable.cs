namespace API.Models.Entities;

public class ReservationTable
{
    public Guid ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;

    public Guid TableId { get; set; }
    public Table Table { get; set; } = null!;

    public bool IsPrimary { get; set; }
}
