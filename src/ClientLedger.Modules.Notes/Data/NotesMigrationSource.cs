using ClientLedger.Data;

namespace ClientLedger.Modules.Notes.Data;

public sealed class NotesMigrationSource : IMigrationSource
{
    public const string ModuleId = "notes";

    public IReadOnlyList<MigrationScript> GetMigrations() =>
    [
        new(ModuleId, 1, "独立笔记示例表", """
            CREATE TABLE IF NOT EXISTS notes_note (
                id          TEXT PRIMARY KEY,
                title       TEXT NOT NULL,
                body        TEXT NOT NULL DEFAULT '',
                owner       TEXT NOT NULL,
                created_utc TEXT NOT NULL,
                updated_utc TEXT NOT NULL,
                is_deleted  INTEGER NOT NULL DEFAULT 0
            );

            CREATE INDEX IF NOT EXISTS ix_notes_note_owner ON notes_note(owner, is_deleted);
            CREATE INDEX IF NOT EXISTS ix_notes_note_updated ON notes_note(updated_utc DESC);
            """)
    ];
}