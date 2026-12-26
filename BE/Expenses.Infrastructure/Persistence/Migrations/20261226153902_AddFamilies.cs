using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Expenses.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddFamilies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "family_id",
            table: "users",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "families",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                name = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_families", x => x.id);
            });

        // By hand, because EF cannot declare an index over an expression: "Home" and "home" are one
        // name (add-families D1). Dropping the table drops it.
        migrationBuilder.Sql("create unique index ix_families_name_lower on families (lower(name));");

        migrationBuilder.CreateIndex(
            name: "ix_users_family_id",
            table: "users",
            column: "family_id");

        migrationBuilder.AddForeignKey(
            name: "FK_users_families_family_id",
            table: "users",
            column: "family_id",
            principalTable: "families",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_users_families_family_id",
            table: "users");

        migrationBuilder.DropTable(
            name: "families");

        migrationBuilder.DropIndex(
            name: "ix_users_family_id",
            table: "users");

        migrationBuilder.DropColumn(
            name: "family_id",
            table: "users");
    }
}
