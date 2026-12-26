using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Expenses.Infrastructure.Persistence.Configurations;

/// <summary>
/// Families (add-families D1). The unique index on <c>lower(name)</c> is created by hand in the
/// migration, because EF cannot declare an index over an expression.
/// </summary>
internal sealed class FamilyConfiguration : IEntityTypeConfiguration<Family>
{
    public void Configure(EntityTypeBuilder<Family> builder)
    {
        builder.ToTable("families");

        builder.HasKey(family => family.Id);

        builder.Property(family => family.Id).HasColumnName("id").UseIdentityAlwaysColumn();

        builder.Property(family => family.Name)
            .HasColumnName("name")
            .HasColumnType("text")
            .IsRequired();
    }
}
