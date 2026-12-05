using ClientLedger.Data;
using ClientLedger.Data.Audit;
using ClientLedger.Foundation.Contracts;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Notes.Domain;
using ClientLedger.Security;
using Microsoft.Data.Sqlite;

namespace ClientLedger.Modules.Notes.Data;

public sealed class NoteStore(
    IUnitOfWork unitOfWork,
    IDbConnectionFactory factory,
    IPermissionService permissions,
    IUserContext userContext,
    IAuditWriter audit,
    IClock clock)
{
    private const string SelectSql = """
        SELECT id, title, body, owner, created_utc, updated_utc
        FROM notes_note
        """;

    public async Task<IReadOnlyList<Note>> ListAsync(string? search = null, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.NotesRead);

        await using var connection = await factory.OpenAsync(cancellationToken).ConfigureAwait(false);

        var conditions = new List<string> { "is_deleted = 0" };
        var parameters = new List<(string, object?)>();

        if (!string.IsNullOrWhiteSpace(search))
        {
            conditions.Add("(title LIKE $kw ESCAPE '\\' OR body LIKE $kw ESCAPE '\\')");
            parameters.Add(("$kw", $"%{EscapeLike(search)}%"));
        }

        if (userContext.Current.Scope == DataScope.Owned)
        {
            conditions.Add("owner = $actor");
            parameters.Add(("$actor", userContext.Current.Actor));
        }

        var sql = $"{SelectSql} WHERE {string.Join(" AND ", conditions)} ORDER BY updated_utc DESC;";
        return await connection.QueryAsync(null, sql, Map, cancellationToken, parameters.ToArray()).ConfigureAwait(false);
    }

    public async Task<Note?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.NotesRead);

        await using var connection = await factory.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleAsync(
            null,
            $"{SelectSql} WHERE id = $id AND is_deleted = 0;",
            Map,
            cancellationToken,
            ("$id", id)).ConfigureAwait(false);
    }

    public async Task<string> SaveAsync(Note note, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.NotesWrite);

        return await unitOfWork.ExecuteAsync(async (connection, transaction) =>
        {
            var existing = await connection.QuerySingleAsync(
                transaction,
                $"{SelectSql} WHERE id = $id;",
                Map,
                cancellationToken,
                ("$id", note.Id)).ConfigureAwait(false);

            var now = clock.UtcNow;
            var record = note with
            {
                Owner = string.IsNullOrWhiteSpace(note.Owner) ? userContext.Current.Actor : note.Owner,
                CreatedUtc = existing?.CreatedUtc ?? (note.CreatedUtc == default ? now : note.CreatedUtc),
                UpdatedUtc = now
            };

            await connection.ExecuteAsync(
                transaction,
                """
                INSERT INTO notes_note (id, title, body, owner, created_utc, updated_utc, is_deleted)
                VALUES ($id, $title, $body, $owner, $created, $updated, 0)
                ON CONFLICT(id) DO UPDATE SET
                    title = excluded.title,
                    body = excluded.body,
                    owner = excluded.owner,
                    updated_utc = excluded.updated_utc,
                    is_deleted = 0;
                """,
                cancellationToken,
                ("$id", record.Id),
                ("$title", record.Title),
                ("$body", record.Body),
                ("$owner", record.Owner),
                ("$created", SqliteValue.Db(record.CreatedUtc)),
                ("$updated", SqliteValue.Db(record.UpdatedUtc))).ConfigureAwait(false);

            await audit.WriteAsync(
                transaction,
                new AuditEntry
                {
                    ModuleId = NotesMigrationSource.ModuleId,
                    Action = existing is null ? "notes.note.create" : "notes.note.update",
                    EntityType = "note",
                    EntityId = record.Id,
                    Summary = record.Title,
                    BeforeJson = AuditJson.Of(existing),
                    AfterJson = AuditJson.Of(record)
                },
                cancellationToken).ConfigureAwait(false);

            return record.Id;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        permissions.Demand(Permissions.NotesWrite);

        await unitOfWork.ExecuteAsync(async (connection, transaction) =>
        {
            var existing = await connection.QuerySingleAsync(
                transaction,
                $"{SelectSql} WHERE id = $id;",
                Map,
                cancellationToken,
                ("$id", id)).ConfigureAwait(false);

            if (existing is null)
            {
                return;
            }

            await connection.ExecuteAsync(
                transaction,
                "UPDATE notes_note SET is_deleted = 1, updated_utc = $now WHERE id = $id;",
                cancellationToken,
                ("$id", id),
                ("$now", SqliteValue.Db(clock.UtcNow))).ConfigureAwait(false);

            await audit.WriteAsync(
                transaction,
                new AuditEntry
                {
                    ModuleId = NotesMigrationSource.ModuleId,
                    Action = "notes.note.delete",
                    EntityType = "note",
                    EntityId = id,
                    Summary = existing.Title,
                    BeforeJson = AuditJson.Of(existing)
                },
                cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static Note Map(SqliteDataReader reader) => new()
    {
        Id = reader.Str(0),
        Title = reader.Str(1),
        Body = reader.Str(2),
        Owner = reader.Str(3),
        CreatedUtc = reader.Dto(4),
        UpdatedUtc = reader.Dto(5)
    };

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}