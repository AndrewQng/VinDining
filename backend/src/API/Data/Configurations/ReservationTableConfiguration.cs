using API.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace API.Data.Configurations;

public class ReservationTableConfiguration : IEntityTypeConfiguration<ReservationTable>
{
    public void Configure(EntityTypeBuilder<ReservationTable> builder)
    {
        builder.ToTable("ReservationTables");

        builder.HasKey(rt => new { rt.ReservationId, rt.TableId });

        builder.Property(rt => rt.IsPrimary)
            .HasDefaultValue(false)
            .IsRequired();

        builder.HasOne(rt => rt.Reservation)
            .WithMany(r => r.ReservationTables)
            .HasForeignKey(rt => rt.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(rt => rt.Table)
            .WithMany(t => t.ReservationTables)
            .HasForeignKey(rt => rt.TableId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(rt => rt.TableId);
    }
}
