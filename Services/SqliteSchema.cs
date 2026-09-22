using System;
using System.Collections.Generic;
using System.Globalization;
using DocsTagger.Models;
using Microsoft.Data.Sqlite;

namespace DocsTagger.Services
{
    /// <summary>Схема базы (одинаковая для пользовательской и общей БД) с forward-only миграциями.</summary>
    internal static class SqliteSchema
    {
        public const int CurrentVersion = 2;

        private const string CreateDocuments = @"
CREATE TABLE IF NOT EXISTS documents (
    id           TEXT PRIMARY KEY,
    name         TEXT NOT NULL,
    unc_path     TEXT NOT NULL,
    path_key     TEXT NOT NULL,
    description  TEXT NOT NULL DEFAULT '',
    is_folder    INTEGER NOT NULL DEFAULT 0,
    target_kind  TEXT NOT NULL DEFAULT 'file','',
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

        public static void Ensure(SqliteConnection connection, IPathService paths, ILog log)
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

            if (version < 2)
            {
                MigrateToV2(connection, transaction, paths, log);
            }

            SqliteConnectionFactory.Execute(connection, $"PRAGMA user_version = {CurrentVersion};", transaction);
            transaction.Commit();
        }
        private static void MigrateToV2(SqliteConnection connection, SqliteTransaction transaction, IPathService paths, ILog log)
        {
            if (!HasColumn(connection, transaction, "documents", "target_kind"))
            {
                SqliteConnectionFactory.Execute(connection, "ALTER TABLE documents ADD COLUMN target_kind TEXT NOT NULL DEFAULT 'file';", transaction);
            }

            NormalizeTags(connection, transaction, log);
            NormalizeDocuments(connection, transaction, paths, log);
        }

        private static bool HasColumn(SqliteConnection connection, SqliteTransaction transaction, string table, string column)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info({table});";
            command.Transaction = transaction;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }
        private static void NormalizeTags(SqliteConnection connection, SqliteTransaction transaction, ILog log)
        {
            var tags = new List<(string Id, string Name)>();

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT id, name FROM tags;";
                command.Transaction = transaction;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    tags.Add((reader.GetString(0), reader.GetString(1)));
                }
            }

            var canonical = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var (id, name) in tags)
            {
                var normalized = TagNormalizer.Normalize(name);

                if (normalized.Length == 0)
                {
                    SqliteConnectionFactory.Execute(connection, "DELETE FROM tags WHERE id = $id;", transaction, ("$id", id));
                    continue;
                }

                if (canonical.TryGetValue(normalized, out var keepId))
                {
                    SqliteConnectionFactory.Execute(connection, "INSERT OR IGNORE INTO document_tags(document_id, tag_id) SELECT document_id, $keep FROM document_tags WHERE tag_id = $old;", transaction, ("$keep", keepId), ("$old", id));
                    SqliteConnectionFactory.Execute(connection, "DELETE FROM document_tags WHERE tag_id = $id;", transaction, ("$id", id));
                    SqliteConnectionFactory.Execute(connection, "DELETE FROM tags WHERE id = $id;", transaction, ("$id", id));
                    continue;
                }

                canonical[normalized] = id;

                SqliteConnectionFactory.Execute(connection, "UPDATE tags SET name = $name, name_key = $key WHERE id = $id;", transaction, ("$name", normalized), ("$key", normalized), ("$id", id));
            }

            log?.Info($"Миграция схемы v2: нормализовано тегов — {tags.Count}");
        }
        private static void NormalizeDocuments(SqliteConnection connection, SqliteTransaction transaction, IPathService paths, ILog log)
        {
            var documents = new List<(string Id, string Value)>();

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT id, unc_path FROM documents;";
                command.Transaction = transaction;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    documents.Add((reader.GetString(0), reader.GetString(1)));
                }
            }

            foreach (var (id, value) in documents)
            {
                var normalized = paths.NormalizeTarget(value);
                var key = paths.MakeKey(normalized);
                var kind = paths.Classify(normalized);

                var conflictId = SqliteConnectionFactory.ExecuteScalar(connection, "SELECT id FROM documents WHERE path_key = $key AND id <> $id LIMIT 1;", transaction, ("$key", key), ("$id", id));

                if (conflictId != null)
                {
                    var keepId = Convert.ToString(conflictId, CultureInfo.InvariantCulture) ?? string.Empty;
                    SqliteConnectionFactory.Execute(connection, "INSERT OR IGNORE INTO document_tags(document_id, tag_id) SELECT $keep, tag_id FROM document_tags WHERE document_id = $old;", transaction, ("$keep", keepId), ("$old", id));
                    SqliteConnectionFactory.Execute(connection, "DELETE FROM documents WHERE id = $id;", transaction, ("$id", id));
                    log?.Warn($"Миграция схемы v2: дубликат пути «{normalized}» слит с записью {keepId}");
                    continue;
                }

                SqliteConnectionFactory.Execute(connection, "UPDATE documents SET unc_path = $value, path_key = $key, target_kind = $kind, is_folder = $folder WHERE id = $id;", transaction, ("$value", normalized), ("$key", key), ("$kind", kind.ToString().ToLowerInvariant()), ("$folder", kind == TargetKind.Folder ? 1 : 0), ("$id", id));
            }

            log?.Info($"Миграция схемы v2: обработано записей — {documents.Count}");
        }
    }
}
