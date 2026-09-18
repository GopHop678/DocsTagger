using Microsoft.Data.Sqlite;

namespace DocsTagger.Services
{
    /// <summary>Схема базы (одинаковая для пользовательской и общей БД) с forward-only миграциями.</summary>
    internal static class SqliteSchema
    {
        public const int CurrentVersion = 1;

        private const string CreateDocuments = @"
CREATE TABLE IF NOT EXISTS documents (
    id           TEXT PRIMARY KEY,
    name         TEXT NOT NULL,
    unc_path     TEXT NOT NULL,
    path_key     TEXT NOT NULL,
    description  TEXT NOT NULL DEFAULT '',
    is_folder    INTEGER NOT NULL DEFAULT 0,
    created_at   TEXT NOT NULL,
    updated_at   TEXT NOT NULL,
    created_by   TEXT NOT NULL DEFAULT '',
    updated_by   TEXT NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_documents_path_key ON documents(path_key);";

        private const string CreateTags = @"
CREATE TABLE IF NOT EXISTS tags (
    id       TEXT PRIMARY KEY,
    name     TEXT NOT NULL,
    name_key TEXT NOT NULL UNIQUE
);";

        private const string CreateDocumentTags = @"
CREATE TABLE IF NOT EXISTS document_tags (
    document_id TEXT NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    tag_id      TEXT NOT NULL REFERENCES tags(id) ON DELETE CASCADE,
    PRIMARY KEY (document_id, tag_id)
);";

        private const string CreateAudit = @"
CREATE TABLE IF NOT EXISTS audit_log (
    id           INTEGER PRIMARY KEY,
    occurred_at  TEXT NOT NULL,
    user_name    TEXT NOT NULL,
    machine_name TEXT NOT NULL,
    action       TEXT NOT NULL,
    document_id  TEXT NOT NULL DEFAULT '',
    path         TEXT NOT NULL DEFAULT '',
    details_json TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_audit_log_occurred_at ON audit_log(occurred_at DESC);";

        public static void Ensure(SqliteConnection connection)
        {
            var version = SqliteConnectionFactory.ExecuteScalarInt(connection, "PRAGMA user_version;", null);
            if (version >= CurrentVersion)
            {
                return;
            }

            using var transaction = connection.BeginTransaction();

            if (version < 1)
            {
                SqliteConnectionFactory.Execute(connection, CreateDocuments, transaction);
                SqliteConnectionFactory.Execute(connection, CreateTags, transaction);
                SqliteConnectionFactory.Execute(connection, CreateDocumentTags, transaction);
                SqliteConnectionFactory.Execute(connection, CreateAudit, transaction);
            }

            SqliteConnectionFactory.Execute(connection, $"PRAGMA user_version = {CurrentVersion};", transaction);
            transaction.Commit();
        }
    }
}
