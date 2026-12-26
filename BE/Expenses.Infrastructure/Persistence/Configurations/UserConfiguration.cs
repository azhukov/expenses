using Expenses.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Expenses.Infrastructure.Persistence.Configurations;

/// <summary>
/// Who the ledger admits (add-users D1). The address is held lower-cased by the entity, so a plain
/// unique index is the whole of the uniqueness rule, as for unit aliases: no functional index, no
/// citext. The first row is not declared here: the migration that creates the table inserts the
/// placeholder administrator, and startup claims it (D2).
/// </summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            // Belt and braces behind User.Create: an address written by hand in psql must not become
            // a second spelling of an existing user.
            table.HasCheckConstraint("ck_users_email_lower_case", "email = lower(email)");
        });

        builder.HasKey(user => user.Id);

        builder.Property(user => user.Id).HasColumnName("id").UseIdentityAlwaysColumn();

        builder.Property(user => user.Email)
            .HasColumnName("email")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(user => user.IsAdmin).HasColumnName("is_admin");

        // Hex text of a SHA-256, never the key (D9).
        builder.Property(user => user.McpKeyHash)
            .HasColumnName("mcp_key_hash")
            .HasColumnType("text");

        builder.Property(user => user.FamilyId).HasColumnName("family_id");

        // Restrict: a family with members cannot be deleted, whatever got past the use case.
        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(user => user.FamilyId)
            .HasConstraintName("FK_users_families_family_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(user => user.FamilyId).HasDatabaseName("ix_users_family_id");

        builder.HasIndex(user => user.Email)
            .HasDatabaseName("ix_users_email")
            .IsUnique();

        // A key is found by its hash on every MCP call, and two users can never share one.
        builder.HasIndex(user => user.McpKeyHash)
            .HasDatabaseName("ix_users_mcp_key_hash")
            .IsUnique()
            .HasFilter("mcp_key_hash IS NOT NULL");
    }
}
