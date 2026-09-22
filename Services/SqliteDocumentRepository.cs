using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DocsTagger.Models;
using Microsoft.Data.Sqlite;

namespace DocsTagger.Services
{
    /// <summary>Одна база SQLite (пользовательская или общая): документы, теги и журнал аудита.</summary>
    public sealed partial class SqliteDocumentRepository : IDocumentRepository
    {
        private const string SelectDocuments = @"
SELECT id, name, unc_path, path_key, description, is_folder, target_kind, created_at, updated_at, created_by, updated_by
FROM documents;";

        private const string SelectDocumentByKey = @"
SELECT id, name, unc_path, path_key, description, is_folder, target_kind, created_at, updated_at, created_by, updated_by
FROM documents WHERE path_key = $key;";

        private const string SelectDocumentById = @"
SELECT id, name, unc_path, path_key, description, is_folder, target_kind, created_at, updated_at, created_by, updated_by
FROM documents WHERE id = $id;";

        private const string SelectAllTagLinks = @"
SELECT dt.document_id, t.name
FROM document_tags dt
JOIN tags t ON t.id = dt.tag_id
ORDER BY t.name COLLATE NOCASE;";

        private const string SelectTagsByDocument = @"
SELECT t.name
FROM document_tags dt
JOIN tags t ON t.id = dt.tag_id
WHERE dt.document_id = $id
ORDER BY t.name COLLATE NOCASE;";

        private readonly ILog _log;
        private readonly IUserContext _user;
        private readonly IPathService _paths;

        public SqliteDocumentRepository(string databasePath, DocumentSource source, ILog log, IUserContext user, IPathService paths)
        {
            DatabasePath = databasePath;
            Source = source;
            _log = log;
            _user = user;
            _paths = paths;
        }

        public DocumentSource Source { get; }

        public string DatabasePath { get; }

        public void Initialize()
        {
            EnsureDirectory();

            SqliteConnectionFactory.WithRetry(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);
                    return true;
                },
                _log,
                "Initialize");
        }

        public bool TryCheckAvailability(out string? error)
        {
            error = null;

            try
            {
                Initialize();

                var count = SqliteConnectionFactory.WithRetry(
                    () =>
                    {
                        using var connection = SqliteConnectionFactory.Open(DatabasePath);
                        return SqliteConnectionFactory.ExecuteScalarInt(connection, "SELECT COUNT(1) FROM documents;", null);
                    },
                    _log,
                    "CheckAvailability");

                _log.Info($"База доступна: {DatabasePath} (записей: {count}, источник: {Source})");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _log.Error($"База недоступна: {DatabasePath}", ex);
                return false;
            }
        }

        public IReadOnlyList<DocumentRecord> GetAll()
        {
            return SqliteConnectionFactory.WithRetry<IReadOnlyList<DocumentRecord>>(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);

                    var records = new List<DocumentRecord>();
                    var index = new Dictionary<string, DocumentRecord>(StringComparer.Ordinal);

                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = SelectDocuments;
                        using var reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            var record = ReadRecord(reader);
                            records.Add(record);
                            index[record.Id] = record;
                        }
                    }

                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = SelectAllTagLinks;
                        using var reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            if (index.TryGetValue(reader.GetString(0), out var record))
                            {
                                record.Tags.Add(reader.GetString(1));
                            }
                        }
                    }

                    foreach (var record in records)
                    {
                        record.Source = Source;
                        record.LocalId = Source == DocumentSource.Local ? record.Id : null;
                        record.SharedId = Source == DocumentSource.Shared ? record.Id : null;
                        record.SortTags();
                    }

                    return records;
                },
                _log,
                "GetAll");
        }

        public DocumentRecord? FindByPathKey(string pathKey)
        {
            return SqliteConnectionFactory.WithRetry<DocumentRecord?>(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);

                    DocumentRecord? record = null;

                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = SelectDocumentByKey;
                        command.Parameters.AddWithValue("$key", pathKey);
                        using var reader = command.ExecuteReader();
                        if (reader.Read())
                        {
                            record = ReadRecord(reader);
                        }
                    }

                    if (record == null) return null;

                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = SelectTagsByDocument;
                        command.Parameters.AddWithValue("$id", record.Id);
                        using var reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            record.Tags.Add(reader.GetString(0));
                        }
                    }

                    record.Source = Source;
                    record.SortTags();
                    return record;
                },
                _log,
                "FindByPathKey");
        }

        public IReadOnlyList<string> GetAllTagNames()
        {
            return SqliteConnectionFactory.WithRetry<IReadOnlyList<string>>(
                () =>
                {
                    using var connection = SqliteConnectionFactory.Open(DatabasePath);
                    SqliteSchema.Ensure(connection, _paths, _log);

                    var tags = new List<string>();
                    using var command = connection.CreateCommand();
                    command.CommandText = "SELECT name FROM tags ORDER BY name COLLATE NOCASE;";
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        tags.Add(reader.GetString(0));
                    }

                    return tags;
                },
                _log,
                "GetAllTagNames");
        }

        private void EnsureDirectory()
        {
            try
            {
                var directory = Path.GetDirectoryName(DatabasePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Не удалось создать папку для базы {DatabasePath}: {ex.Message}");
            }
        }

        private static DocumentRecord ReadRecord(SqliteDataReader reader)
        {
            return new DocumentRecord
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                UncPath = reader.GetString(2),
                PathKey = reader.GetString(3),
                Description = reader.GetString(4),
                IsFolder = reader.GetInt64(5) != 0,
                Kind = ParseKind(reader.GetString(6), reader.GetInt64(5) != 0),
                CreatedAt = ParseDate(reader.GetString(7)),
                UpdatedAt = ParseDate(reader.GetString(8)),
                CreatedBy = reader.GetString(9),
                UpdatedBy = reader.GetString(10)
            };
        }

        internal static string ToIso(DateTimeOffset value)
        {
            return value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }

        internal static DateTimeOffset ParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return DateTimeOffset.UtcNow;

            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed
                : DateTimeOffset.UtcNow;
        }
        internal static TargetKind ParseKind(string? value, bool isFolder)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return isFolder ? TargetKind.Folder : TargetKind.File;
            }

            return value.ToLowerInvariant() switch
            {
                "folder" => TargetKind.Folder,
                "link" => TargetKind.Link,
                "text" => TargetKind.Text,
                _ => TargetKind.File
            };
        }

        internal static string ToStorageValue(TargetKind kind)
        {
            return kind.ToString().ToLowerInvariant();
        }
    }
}
