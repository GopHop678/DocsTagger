using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using DocsTagger.Models;
using Microsoft.Data.Sqlite;

namespace DocsTagger.Services
{
    /// <summary>Операции записи: сохранение, удаление и журнал аудита (в одной транзакции).</summary>
    public sealed partial class SqliteDocumentRepository
    {
        private const string InsertDocument = @"
INSERT INTO documents(id, name, unc_path, path_key, description, is_folder, target_kind, created_at, updated_at, created_by, updated_by)
VALUES($id, $name, $path, $key, $desc, $folder, $kind, $created, $updated, $cby, $uby);";

        private const string UpdateDocument = @"
UPDATE documents
SET name = $name, unc_path = $path, path_key = $key, description = $desc,
    is_folder = $folder, target_kind = $kind, updated_at = $updated, updated_by = $uby
WHERE id = $id;";

        public void Upsert(DocumentRecord record, bool isNew)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            record.SortTags();
            var pathKey = string.IsNullOrWhiteSpace(record.PathKey)
                ? record.UncPath.ToUpperInvariant()
                : record.PathKey;

            SqliteConnectionFactory.WithRetry(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);
                    using var transaction = connection.BeginTransaction();

                    var snapshot = ReadSnapshot(connection, transaction, record.Id);
                    var now = DateTimeOffset.UtcNow;

                    try
                    {
                        if (snapshot == null)
                        {
                            SqliteConnectionFactory.Execute(
                                connection,
                                InsertDocument,
                                transaction,
                                ("$id", record.Id),
                                ("$name", record.Name),
                                ("$path", record.UncPath),
                                ("$key", pathKey),
                                ("$desc", record.Description ?? string.Empty),
                                ("$folder", record.IsFolder ? 1 : 0),
                                ("$kind", ToStorageValue(record.Kind)),
                                ("$created", ToIso(record.CreatedAt)),
                                ("$updated", ToIso(now)),
                                ("$cby", string.IsNullOrWhiteSpace(record.CreatedBy) ? _user.UserName : record.CreatedBy),
                                ("$uby", _user.UserName));
                        }
                        else
                        {
                            SqliteConnectionFactory.Execute(
                                connection,
                                UpdateDocument,
                                transaction,
                                ("$id", record.Id),
                                ("$name", record.Name),
                                ("$path", record.UncPath),
                                ("$key", pathKey),
                                ("$desc", record.Description ?? string.Empty),
                                ("$folder", record.IsFolder ? 1 : 0),
                                ("$kind", ToStorageValue(record.Kind)),
                                ("$updated", ToIso(now)),
                                ("$uby", _user.UserName));
                        }
                    }
                    catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
                    {
                        throw new InvalidOperationException("В этой базе уже есть запись с таким путём.", ex);
                    }

                    SqliteConnectionFactory.Execute(
                        connection,
                        "DELETE FROM document_tags WHERE document_id = $id;",
                        transaction,
                        ("$id", record.Id));

                    foreach (var tag in record.Tags)
                    {
                        var tagKey = tag.ToLowerInvariant();
                        SqliteConnectionFactory.Execute(
                            connection,
                            "INSERT INTO tags(id, name, name_key) VALUES($id, $name, $key) ON CONFLICT(name_key) DO NOTHING;",
                            transaction,
                            ("$id", Guid.NewGuid().ToString("N")),
                            ("$name", tag),
                            ("$key", tagKey));

                        var tagId = SqliteConnectionFactory.ExecuteScalar(
                            connection,
                            "SELECT id FROM tags WHERE name_key = $key;",
                            transaction,
                            ("$key", tagKey));

                        if (tagId != null)
                        {
                            SqliteConnectionFactory.Execute(
                                connection,
                                "INSERT INTO document_tags(document_id, tag_id) VALUES($did, $tid) ON CONFLICT DO NOTHING;",
                                transaction,
                                ("$did", record.Id),
                                ("$tid", Convert.ToString(tagId, CultureInfo.InvariantCulture)));
                        }
                    }

                    var detailsJson = BuildDetails(snapshot, record);
                    InsertAudit(
                        connection,
                        transaction,
                        snapshot == null ? AuditEntry.ActionCreate : AuditEntry.ActionUpdate,
                        record.Id,
                        record.UncPath,
                        detailsJson);

                    transaction.Commit();
                    return true;
                },
                _log,
                "Upsert");
        }

        public void Delete(DocumentRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            SqliteConnectionFactory.WithRetry(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);
                    using var transaction = connection.BeginTransaction();

                    var snapshot = ReadSnapshot(connection, transaction, record.Id);

                    SqliteConnectionFactory.Execute(
                        connection,
                        "DELETE FROM documents WHERE id = $id;",
                        transaction,
                        ("$id", record.Id));

                    var details = snapshot == null
                        ? string.Empty
                        : JsonSerializer.Serialize(new Dictionary<string, object?>
                        {
                            ["наименование"] = snapshot.Name,
                            ["путь"] = snapshot.UncPath,
                            ["описание"] = snapshot.Description,
                            ["теги"] = string.Join(", ", snapshot.Tags)
                        }, AuditEntry.JsonOptions);

                    InsertAudit(connection, transaction, AuditEntry.ActionDelete, record.Id, record.UncPath, details);
                    transaction.Commit();
                    return true;
                },
                _log,
                "Delete");
        }

        public IReadOnlyList<AuditEntry> GetAudit(int limit)
        {
            if (limit <= 0) limit = 500;

            return SqliteConnectionFactory.WithRetry<IReadOnlyList<AuditEntry>>(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);

                    var entries = new List<AuditEntry>();
                    using var command = connection.CreateCommand();
                    command.CommandText = @"
SELECT id, occurred_at, user_name, machine_name, action, document_id, path, details_json
FROM audit_log
ORDER BY occurred_at DESC, id DESC
LIMIT $limit;";
                    command.Parameters.AddWithValue("$limit", limit);

                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        entries.Add(new AuditEntry
                        {
                            Id = reader.GetInt64(0),
                            OccurredAt = ParseDate(reader.GetString(1)),
                            UserName = reader.GetString(2),
                            MachineName = reader.GetString(3),
                            Action = reader.GetString(4),
                            DocumentId = reader.GetString(5),
                            Path = reader.GetString(6),
                            DetailsJson = reader.GetString(7),
                            Source = Source
                        });
                    }

                    return entries;
                },
                _log,
                "GetAudit");
        }

        public void WriteSettingsAudit(string detailsJson)
        {
            SqliteConnectionFactory.WithRetry(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);
                    using var transaction = connection.BeginTransaction();
                    InsertAudit(connection, transaction, AuditEntry.ActionSettings, string.Empty, string.Empty, detailsJson);
                    transaction.Commit();
                    return true;
                },
                _log,
                "WriteSettingsAudit");
        }

        private void InsertAudit(
            SqliteConnection connection,
            SqliteTransaction transaction,
            string action,
            string documentId,
            string path,
            string detailsJson)
        {
            SqliteConnectionFactory.Execute(
                connection,
                @"INSERT INTO audit_log(occurred_at, user_name, machine_name, action, document_id, path, details_json)
VALUES($at, $user, $machine, $action, $doc, $path, $details);",
                transaction,
                ("$at", ToIso(DateTimeOffset.UtcNow)),
                ("$user", _user.UserName),
                ("$machine", _user.MachineName),
                ("$action", action),
                ("$doc", documentId ?? string.Empty),
                ("$path", path ?? string.Empty),
                ("$details", detailsJson ?? string.Empty));
        }

        private static DocumentSnapshot? ReadSnapshot(SqliteConnection connection, SqliteTransaction transaction, string id)
        {
            string name;
            string path;
            string description;
            bool isFolder;

            using (var command = connection.CreateCommand())
            {
                command.CommandText = SelectDocumentById;
                command.Transaction = transaction;
                command.Parameters.AddWithValue("$id", id);
                using var reader = command.ExecuteReader();
                if (!reader.Read()) return null;

                name = reader.GetString(1);
                path = reader.GetString(2);
                description = reader.GetString(4);
                isFolder = reader.GetInt64(5) != 0;
            }

            var tags = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = SelectTagsByDocument;
                command.Transaction = transaction;
                command.Parameters.AddWithValue("$id", id);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    tags.Add(reader.GetString(0));
                }
            }

            return new DocumentSnapshot(name, path, description, isFolder, tags);
        }

        private static string BuildDetails(DocumentSnapshot? snapshot, DocumentRecord record)
        {
            if (snapshot == null)
            {
                return JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["наименование"] = record.Name,
                    ["путь"] = record.UncPath,
                    ["описание"] = record.Description,
                    ["тип"] = record.IsFolder ? "Папка" : "Файл",
                    ["теги"] = string.Join(", ", record.Tags)
                }, AuditEntry.JsonOptions);
            }

            var changes = new Dictionary<string, string[]>();
            AddChange(changes, "наименование", snapshot.Name, record.Name);
            AddChange(changes, "путь", snapshot.UncPath, record.UncPath);
            AddChange(changes, "описание", snapshot.Description, record.Description ?? string.Empty);
            AddChange(changes, "тип", snapshot.IsFolder ? "Папка" : "Файл", record.IsFolder ? "Папка" : "Файл");
            AddChange(changes, "теги", string.Join(", ", snapshot.Tags), string.Join(", ", record.Tags));

            return JsonSerializer.Serialize(changes, AuditEntry.JsonOptions);
        }

        private static void AddChange(Dictionary<string, string[]> changes, string field, string? oldValue, string? newValue)
        {
            oldValue ??= string.Empty;
            newValue ??= string.Empty;

            if (string.Equals(oldValue, newValue, StringComparison.Ordinal)) return;

            changes[field] = new[] { oldValue, newValue };
        }

        private sealed record DocumentSnapshot(string Name, string UncPath, string Description, bool IsFolder, List<string> Tags);
    }
}
