using System;
using System.Collections.Generic;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>Простой файловый журнал работы приложения.</summary>
    public interface ILog
    {
        void Info(string message);

        void Warn(string message);

        void Error(string message, Exception? exception = null);

        string LogFilePath { get; }
    }

    /// <summary>Пути приложения (в unpackaged-режиме — %LOCALAPPDATA%\DocsTagger).</summary>
    public interface IAppPaths
    {
        string DataDirectory { get; }

        string DatabasePath { get; }

        string SettingsPath { get; }

        string LogDirectory { get; }

        void EnsureCreated();
    }

    /// <summary>Текущий пользователь и машина (для аудита).</summary>
    public interface IUserContext
    {
        string UserName { get; }

        string MachineName { get; }
    }

    /// <summary>Пользовательские настройки (JSON в AppData).</summary>
    public interface ISettingsService
    {
        AppSettings Current { get; }

        event EventHandler? Changed;

        void Load();

        void Save();

        void Update(Action<AppSettings> mutate);
    }

    /// <summary>Нормализация и анализ путей.</summary>
    public interface IPathService
    {
        string Normalize(string path);

        /// <summary>Нормализация значения: ссылки не меняются, пути приводятся к каноническому виду.</summary>
        string NormalizeTarget(string value);

        /// <summary>Значение похоже на веб-ссылку или адрес сайта.</summary>
        bool IsLink(string value);

        /// <summary>Вид значения: файл, папка, ссылка или произвольный текст.</summary>
        TargetKind Classify(string value);

        string MakeKey(string value);

        bool IsAbsolutePath(string path);

        /// <summary>Наименование по умолчанию: последний сегмент пути или хост и путь ссылки.</summary>
        string GetSuggestedName(string value);

        string GetName(string path);

        bool Exists(string path);

        bool IsDirectory(string path);
    }

    /// <summary>Результат попытки открыть значение записи.</summary>
    public enum OpenOutcome
    {
        /// <summary>Открыто в Проводнике или браузере.</summary>
        Opened,

        /// <summary>Произвольный текст скопирован в буфер обмена.</summary>
        CopiedText,

        /// <summary>Открывать нечего (значение не задано).</summary>
        NothingToOpen,

        /// <summary>Не удалось открыть (нет доступа, битая ссылка и т. п.).</summary>
        Failed
    }

    /// <summary>Результат операции открытия.</summary>
    public readonly record struct OpenResult(OpenOutcome Outcome, string? Error = null);

    /// <summary>Открытие значения: файл и папка — Проводник, ссылка — браузер, текст — буфер обмена.</summary>
    public interface ITargetOpener
    {
        OpenResult Open(string value, TargetKind kind);
    }

    /// <summary>Буфер обмена Windows.</summary>
    public interface IClipboardService
    {
        bool TrySetText(string text);
    }

    /// <summary>Нечёткий/точный поиск по загруженным записям.</summary>
    public interface ISearchService
    {
        /// <summary>Расстояние Левенштейна с отсечением по <paramref name="maxDistance"/>.</summary>
        int Distance(string left, string right, int maxDistance);

        IReadOnlyList<DocumentRecord> Search(
            IEnumerable<DocumentRecord> records,
            string query,
            int maxDistance,
            SearchMode mode);

        /// <summary>Подбор похожих тегов для автодополнения.</summary>
        IReadOnlyList<string> Suggest(IEnumerable<string> tags, string query, int maxDistance, int limit);
    }

    /// <summary>Доступ к одной базе SQLite (пользовательской или общей).</summary>
    public interface IDocumentRepository
    {
        DocumentSource Source { get; }

        string DatabasePath { get; }

        /// <summary>Создаёт/обновляет схему базы.</summary>
        void Initialize();

        /// <summary>Проверяет доступность базы, возвращая текст ошибки при неудаче.</summary>
        bool TryCheckAvailability(out string? error);

        IReadOnlyList<DocumentRecord> GetAll();

        DocumentRecord? FindByPathKey(string pathKey);

        IReadOnlyList<string> GetAllTagNames();

        void Upsert(DocumentRecord record, bool isNew);

        void Delete(DocumentRecord record);

        IReadOnlyList<AuditEntry> GetAudit(int limit);

        void WriteSettingsAudit(string detailsJson);
    }
}
