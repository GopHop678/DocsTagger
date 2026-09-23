using System;
using System.Collections.Generic;
using System.Linq;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>Результат загрузки объединённого списка записей.</summary>
    public sealed class StoreSnapshot
    {
        public IReadOnlyList<DocumentRecord> Records { get; set; } = Array.Empty<DocumentRecord>();

        public bool SharedEnabled { get; set; }

        public bool SharedAvailable { get; set; }

        public string? SharedError { get; set; }

        public bool LocalAvailable { get; set; }

        public string? LocalError { get; set; }
    }

    /// <summary>
    /// Объединяет пользовательскую и общую базы: чтение — merged с колонкой «Источник»,
    /// запись — туда, куда попросил пользователь (локально / общая / в обе).
    /// </summary>
    public sealed class DocumentStore
    {
        private readonly ISettingsService _settings;
        private readonly IPathService _pathService;
        private readonly ILog _log;
        private readonly IUserContext _user;
        private readonly IAppPaths _appPaths;
        private readonly object _gate = new();

        private SqliteDocumentRepository? _local;
        private SqliteDocumentRepository? _shared;
        private string? _sharedPath;

        public DocumentStore(
            ISettingsService settings,
            IPathService pathService,
            ILog log,
            IUserContext user,
            IAppPaths appPaths)
        {
            _settings = settings;
            _pathService = pathService;
            _log = log;
            _user = user;
            _appPaths = appPaths;
        }

        public IDocumentRepository Local =>
            _local ??= new SqliteDocumentRepository(_appPaths.DatabasePath, DocumentSource.Local, _log, _user, _pathService);

        public bool SharedEnabled =>
            _settings.Current.UseSharedDatabase &&
            !string.IsNullOrWhiteSpace(_settings.Current.SharedDatabasePath);

        public IDocumentRepository? Shared
        {
            get
            {
                lock (_gate)
                {
                    if (!SharedEnabled)
                    {
                        _shared = null;
                        _sharedPath = null;
                        return null;
                    }

                    var path = _settings.Current.SharedDatabasePath;
                    if (_shared == null || !string.Equals(_sharedPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        _shared = new SqliteDocumentRepository(path, DocumentSource.Shared, _log, _user, _pathService);
                        _sharedPath = path;
                    }

                    return _shared;
                }
            }
        }

        /// <summary>Загружает объединённый список записей и статус доступности баз.</summary>
        public StoreSnapshot Load()
        {
            var snapshot = new StoreSnapshot { SharedEnabled = SharedEnabled };

            IReadOnlyList<DocumentRecord> localRecords = Array.Empty<DocumentRecord>();
            IReadOnlyList<DocumentRecord> sharedRecords = Array.Empty<DocumentRecord>();

            try
            {
                localRecords = Local.GetAll();
                snapshot.LocalAvailable = true;
            }
            catch (Exception ex)
            {
                snapshot.LocalError = ex.Message;
                _log.Error("Не удалось прочитать пользовательскую базу", ex);
            }

            var shared = Shared;
            if (shared != null)
            {
                try
                {
                    sharedRecords = shared.GetAll();
                    snapshot.SharedAvailable = true;
                }
                catch (Exception ex)
                {
                    snapshot.SharedError = ex.Message;
                    _log.Error($"Не удалось прочитать общую базу {shared.DatabasePath}", ex);
                }
            }

            var map = new Dictionary<string, DocumentRecord>(StringComparer.OrdinalIgnoreCase);

            foreach (var record in localRecords)
            {
                var copy = record.Clone();
                copy.LocalId = record.Id;
                copy.SharedId = null;
                copy.Source = DocumentSource.Local;
                map[Key(copy)] = copy;
            }

            foreach (var record in sharedRecords)
            {
                var key = Key(record);
                if (map.TryGetValue(key, out var existing))
                {
                    map[key] = Merge(existing, record);
                }
                else
                {
                    var copy = record.Clone();
                    copy.LocalId = null;
                    copy.SharedId = record.Id;
                    copy.Source = DocumentSource.Shared;
                    map[key] = copy;
                }
            }

            snapshot.Records = map.Values
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            return snapshot;
        }

        /// <summary>Все теги из обеих баз (для автодополнения).</summary>
        public IReadOnlyList<string> LoadAllTags()
        {
            var tags = new List<string>();

            try
            {
                tags.AddRange(Local.GetAllTagNames());
            }
            catch (Exception ex)
            {
                _log.Warn($"Не удалось получить теги пользовательской базы: {ex.Message}");
            }

            var shared = Shared;
            if (shared != null)
            {
                try
                {
                    tags.AddRange(shared.GetAllTagNames());
                }
                catch (Exception ex)
                {
                    _log.Warn($"Не удалось получить теги общей базы: {ex.Message}");
                }
            }

            return tags.Distinct(StringComparer.CurrentCultureIgnoreCase)
                       .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)
                       .ToList();
        }

        /// <summary>Поиск записи по пути в обеих базах (для проверки дубликатов).</summary>
        public DocumentRecord? FindByPath(string path)
        {
            var key = _pathService.MakeKey(path);
            DocumentRecord? local = null;
            DocumentRecord? sharedRecord = null;

            try
            {
                local = Local.FindByPathKey(key);
            }
            catch (Exception ex)
            {
                _log.Warn($"Не удалось проверить дубликат в пользовательской базе: {ex.Message}");
            }

            var shared = Shared;
            if (shared != null)
            {
                try
                {
                    sharedRecord = shared.FindByPathKey(key);
                }
                catch (Exception ex)
                {
                    _log.Warn($"Не удалось проверить дубликат в общей базе: {ex.Message}");
                }
            }

            if (local == null) return sharedRecord;
            if (sharedRecord == null) return local;

            return Merge(local, sharedRecord);
        }

        /// <summary>Сохраняет запись в выбранные базы.</summary>
        public void Save(DocumentRecord record, DocumentSource target)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            record.PathKey = _pathService.MakeKey(record.UncPath);
            record.SortTags();

            if (target is DocumentSource.Local or DocumentSource.Both)
            {
                SaveTo(Local, record, record.LocalId);
            }

            if (target is DocumentSource.Shared or DocumentSource.Both)
            {
                var shared = Shared ?? throw new InvalidOperationException(
                    "Общая база не настроена. Укажите UNC-путь в настройках.");

                SaveTo(shared, record, record.SharedId);
            }

            _log.Info($"Запись сохранена: {record.UncPath} (источник: {target})");
        }

        /// <summary>
        /// Обновляет существующую запись данными формы и объединяет теги.
        /// Сохраняет строго по выбору пользователя (target); идентификаторы существующей записи
        /// переносятся в новую версию, поэтому UPDATE идёт по своей строке, а не INSERT.
        /// </summary>
        public DocumentRecord MergeIntoExisting(DocumentRecord existing, DocumentRecord incoming, DocumentSource target)
        {
            if (existing == null) throw new ArgumentNullException(nameof(existing));
            if (incoming == null) throw new ArgumentNullException(nameof(incoming));

            var record = incoming.Clone();

            // «Привязка» к существующей строке: иначе INSERT упал бы на уникальном индексе пути.
            // Репозиторий заполняет Id записи своей базы, а LocalId/SharedId — только при объединении чтения.
            record.Id = existing.Id;
            record.LocalId = existing.LocalId ?? (existing.Source == DocumentSource.Local ? existing.Id : null);
            record.SharedId = existing.SharedId ?? (existing.Source == DocumentSource.Shared ? existing.Id : null);

            // Объединение не «омолаживает» запись: дата создания — самая ранняя из известных.
            if (existing.CreatedAt < record.CreatedAt)
            {
                record.CreatedAt = existing.CreatedAt;
            }

            record.CreatedBy = string.IsNullOrWhiteSpace(existing.CreatedBy) ? record.CreatedBy : existing.CreatedBy;

            if (string.IsNullOrWhiteSpace(record.Name))
            {
                record.Name = existing.Name;
            }

            record.Tags = existing.Tags.Concat(incoming.Tags).ToList();
            record.SortTags();
            record.Source = target;

            Save(record, target);
            return record;
        }

        /// <summary>Удаляет запись из выбранных баз.</summary>
        public void Delete(DocumentRecord record, DocumentSource target)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            if (target is DocumentSource.Local or DocumentSource.Both)
            {
                var id = record.LocalId ?? (record.Source == DocumentSource.Local ? record.Id : null);
                if (!string.IsNullOrWhiteSpace(id))
                {
                    var copy = record.Clone();
                    copy.Id = id!;
                    Local.Delete(copy);
                }
            }

            if (target is DocumentSource.Shared or DocumentSource.Both)
            {
                var shared = Shared;
                var id = record.SharedId ?? (record.Source == DocumentSource.Shared ? record.Id : null);
                if (shared != null && !string.IsNullOrWhiteSpace(id))
                {
                    var copy = record.Clone();
                    copy.Id = id!;
                    shared.Delete(copy);
                }
            }

            _log.Info($"Запись удалена: {record.UncPath} (источник: {target})");
        }

        private void SaveTo(IDocumentRepository repository, DocumentRecord record, string? existingId)
        {
            var copy = record.Clone();
            copy.Source = repository.Source;
            copy.Id = string.IsNullOrWhiteSpace(existingId) ? Guid.NewGuid().ToString("N") : existingId!;

            repository.Upsert(copy, string.IsNullOrWhiteSpace(existingId));

            if (repository.Source == DocumentSource.Local)
            {
                record.LocalId = copy.Id;
            }
            else
            {
                record.SharedId = copy.Id;
            }
        }

        /// <summary>Проверяет доступность произвольного пути к общей базе (создаёт файл и схему при необходимости).</summary>
        public bool CheckSharedAvailability(string databasePath, out string? error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(databasePath))
            {
                error = "Путь к общей базе не задан.";
                return false;
            }

            if (!_pathService.IsAbsolutePath(databasePath))
            {
                error = "Укажите абсолютный UNC-путь, например \\\\server\\share\\DocsTagger\\docs.db";
                return false;
            }

            var repository = new SqliteDocumentRepository(databasePath, DocumentSource.Shared, _log, _user, _pathService);
            return repository.TryCheckAvailability(out error);
        }

        /// <summary>Журнал аудита из выбранных баз, объединённый по времени.</summary>
        public IReadOnlyList<AuditEntry> LoadAudit(DocumentSource source, int limit)
        {
            var result = new List<AuditEntry>();

            if (source is DocumentSource.Local or DocumentSource.Both)
            {
                try
                {
                    result.AddRange(Local.GetAudit(limit));
                }
                catch (Exception ex)
                {
                    _log.Warn($"Не удалось прочитать журнал пользовательской базы: {ex.Message}");
                }
            }

            if (source is DocumentSource.Shared or DocumentSource.Both)
            {
                var shared = Shared;
                if (shared != null)
                {
                    try
                    {
                        result.AddRange(shared.GetAudit(limit));
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"Не удалось прочитать журнал общей базы: {ex.Message}");
                    }
                }
            }

            return result
                .OrderByDescending(e => e.OccurredAt)
                .ThenByDescending(e => e.Id)
                .Take(limit)
                .ToList();
        }

        /// <summary>Пишет в журнал изменение настроек и открытие записи в Проводнике.</summary>
        public void WriteAudit(string action, string path, string detailsJson)
        {
            try
            {
                if (action == AuditEntry.ActionOpen && !_settings.Current.LogOpenInExplorer)
                {
                    return;
                }

                var repository = Shared ?? Local;

                if (action == AuditEntry.ActionSettings)
                {
                    Local.WriteSettingsAudit(detailsJson);
                    return;
                }

                SqliteConnectionFactory.WithRetry(
                    () =>
                    {
                        using var connection = SqliteConnectionFactory.Open(repository.DatabasePath);
                        SqliteSchema.Ensure(connection, _pathService, _log);
                        using var transaction = connection.BeginTransaction();

                        SqliteConnectionFactory.Execute(
                            connection,
                            @"INSERT INTO audit_log(occurred_at, user_name, machine_name, action, document_id, path, details_json)
VALUES($at, $user, $machine, $action, $doc, $path, $details);",
                            transaction,
                            ("$at", SqliteDocumentRepository.ToIso(DateTimeOffset.UtcNow)),
                            ("$user", _user.UserName),
                            ("$machine", _user.MachineName),
                            ("$action", action),
                            ("$doc", string.Empty),
                            ("$path", path ?? string.Empty),
                            ("$details", detailsJson ?? string.Empty));

                        transaction.Commit();
                        return true;
                    },
                    _log,
                    "WriteAudit");
            }
            catch (Exception ex)
            {
                _log.Warn($"Не удалось записать в журнал аудита: {ex.Message}");
            }
        }

        private static string Key(DocumentRecord record)
        {
            return string.IsNullOrWhiteSpace(record.PathKey)
                ? record.UncPath.ToUpperInvariant()
                : record.PathKey;
        }

        private static DocumentRecord Merge(DocumentRecord local, DocumentRecord shared)
        {
            var merged = shared.Clone();
            merged.LocalId = local.Id;
            merged.SharedId = shared.Id;
            merged.Source = DocumentSource.Both;

            if (string.IsNullOrWhiteSpace(merged.Description))
            {
                merged.Description = local.Description;
            }

            if (local.CreatedAt < merged.CreatedAt)
            {
                merged.CreatedAt = local.CreatedAt;
            }

            merged.Tags = local.Tags.Concat(shared.Tags).ToList();
            merged.SortTags();
            return merged;
        }
    }
}