using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Expenses.Infrastructure.Persistence.Migrations;

/// <summary>
/// Search by meaning (add-semantic-expense-search): the <c>vector</c> extension, the table holding
/// one vector per normalised text and model (D1), and the synonyms column that seeding fills (D6).
///
/// <c>text_embeddings</c> is written by hand rather than generated because it is not in the EF
/// model. Npgsql maps a <c>vector</c> column only through a plugin that every context would then
/// need, and the table is only ever reached through SQL. A later <c>migrations add</c> leaves it
/// alone, since the snapshot never knew it. No foreign keys, because one text comes from four
/// tables (D1). The key is text and model together, so a new model's vectors sit beside the old
/// ones until the sweep replaces them (D5).
/// </summary>
public partial class AddSemanticSearch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .Annotation("Npgsql:PostgresExtension:unaccent", ",,")
            .Annotation("Npgsql:PostgresExtension:vector", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");

        migrationBuilder.AddColumn<string>(
            name: "synonyms",
            table: "categories",
            type: "text",
            nullable: true);

        migrationBuilder.Sql("""
            create table text_embeddings (
                text_key    text                     not null,
                model       varchar(64)              not null,
                embedding   vector(384)              not null,
                embedded_at timestamp with time zone not null,
                constraint pk_text_embeddings primary key (text_key, model)
            );

            create index ix_text_embeddings_embedding_hnsw
                on text_embeddings using hnsw (embedding vector_cosine_ops);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("drop table text_embeddings;");

        migrationBuilder.DropColumn(
            name: "synonyms",
            table: "categories");

        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .Annotation("Npgsql:PostgresExtension:unaccent", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:vector", ",,");
    }
}
