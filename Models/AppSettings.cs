using System;

namespace DocsTagger.Models
{
    /// <summary>
    /// Пользовательские настройки. Хранятся в %LOCALAPPDATA%\DocsTagger\settings.json.
    /// </summary>
    public sealed class AppSettings
    {
        /// <summary>Использовать общую базу на шаре.</summary>
        public bool UseSharedDatabase { get; set; }

        /// <summary>UNC-путь к общей базе, например \\server\share\DocsTagger\docs.db.</summary>
        public string SharedDatabasePath { get; set; } = string.Empty;

        /// <summary>Порог расстояния Левенштейна для нечёткого поиска (0..5).</summary>
        public int LevenshteinDistance { get; set; } = 1;

        /// <summary>Тема оформления: System, Light, Dark.</summary>
        public string Theme { get; set; } = "System";

        /// <summary>Писать в журнал открытие записей в Проводнике.</summary>
        public bool LogOpenInExplorer { get; set; }

        /// <summary>Сколько записей журнала показывать на странице аудита.</summary>
        public int AuditPageSize { get; set; } = 500;

        /// <summary>Размер главного окна.</summary>
        public int WindowWidth { get; set; } = 1200;

        public int WindowHeight { get; set; } = 800;

        /// <summary>Приводит значения к допустимым границам.</summary>
        public void Normalize()
        {
            if (LevenshteinDistance < 0) LevenshteinDistance = 0;
            if (LevenshteinDistance > 5) LevenshteinDistance = 5;
            if (AuditPageSize < 50) AuditPageSize = 50;
            if (AuditPageSize > 5000) AuditPageSize = 5000;
            if (WindowWidth < 800) WindowWidth = 1200;
            if (WindowHeight < 600) WindowHeight = 800;
            if (string.IsNullOrWhiteSpace(Theme)) Theme = "System";
            Theme = Theme.Trim();
            if (!string.Equals(Theme, "Light", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Theme, "Dark", StringComparison.OrdinalIgnoreCase))
            {
                Theme = "System";
            }

            SharedDatabasePath = (SharedDatabasePath ?? string.Empty).Trim();
        }
    }
}
