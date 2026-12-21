using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Expenses.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddUsers : Migration
{
    /// <inheritdoc />
    /// <remarks>
    /// Hand-ordered (add-users D2). A migration cannot read configuration, yet every existing
    /// purchase needs an owner before <c>user_id</c> can be NOT NULL. So the table starts with a
    /// placeholder administrator under an address no Google account can hold (<c>.invalid</c> is
    /// reserved by RFC 2606), every purchase is given to it, and the API's startup later writes
    /// the configured bootstrap address over the placeholder. A fresh database takes the same
    /// path, so there is one way the first administrator comes to exist, not two.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                email = table.Column<string>(type: "text", nullable: false),
                is_admin = table.Column<bool>(type: "boolean", nullable: false),
                mcp_key_hash = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_users", x => x.id);
                table.CheckConstraint("ck_users_email_lower_case", "email = lower(email)");
            });

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "users",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_mcp_key_hash",
            table: "users",
            column: "mcp_key_hash",
            unique: true,
            filter: "mcp_key_hash IS NOT NULL");

        // The literal is BootstrapAdministrator.Placeholder, spelled out because a migration must
        // keep meaning what it meant when it was written, whatever the code later says.
        migrationBuilder.Sql(
            "insert into users (email, is_admin) values ('bootstrap@unclaimed.invalid', true);");

        migrationBuilder.AddColumn<int>(
            name: "user_id",
            table: "purchases",
            type: "integer",
            nullable: true);

        migrationBuilder.Sql(
            "update purchases set user_id = (select id from users where email = 'bootstrap@unclaimed.invalid');");

        migrationBuilder.AlterColumn<int>(
            name: "user_id",
            table: "purchases",
            type: "integer",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.DropIndex(
            name: "ix_purchases_occurred_at_amount",
            table: "purchases");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_user_id_occurred_at_amount",
            table: "purchases",
            columns: new[] { "user_id", "occurred_at", "amount" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_purchases_users_user_id",
            table: "purchases",
            column: "user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Safe only while every purchase belongs to one user: with two, restoring the duplicate
    /// index across users can fail, and the ledgers would merge (add-users, Migration Plan).
    /// </remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_purchases_users_user_id",
            table: "purchases");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropIndex(
            name: "ix_purchases_user_id_occurred_at_amount",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "user_id",
            table: "purchases");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_occurred_at_amount",
            table: "purchases",
            columns: new[] { "occurred_at", "amount" },
            unique: true);
    }
}
