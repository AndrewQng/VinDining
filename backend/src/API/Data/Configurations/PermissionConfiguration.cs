using API.Models.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace API.Data.Configurations;

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_Permissions_Code_Format", "Code COLLATE Latin1_General_100_BIN2 LIKE '[a-z0-9]%.[a-z0-9]%' AND Code COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^a-z0-9.]%' AND Code NOT LIKE '%.%.%' AND DATALENGTH(Code) = DATALENGTH(RTRIM(Code))"));
    }
}
