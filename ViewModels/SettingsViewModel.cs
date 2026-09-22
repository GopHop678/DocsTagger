using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DocsTagger.Infrastructure;
using DocsTagger.Models;
using DocsTagger.Services;

namespace DocsTagger.ViewModels
{
    /// <summary>Страница настроек: путь к общей базе, порог Левенштейна, тема, журнал.</summary>
    public sealed partial class SettingsViewModel : ObservableObject
    {
        private readonly ISettingsService _settings;
        private readonly DocumentStore _store;
        private readonly IAppPaths _appPaths;
        private readonly ITargetOpener _opener;
        private readonly ILog _log;

        public SettingsViewModel(
            ISettingsService settings,
            DocumentStore store,
            IAppPaths appPaths,
            ITargetOpener opener,
            ILog log)
        {
            _settings = settings;
            _store = store;
            _appPaths = appPaths;
            _opener = opener;
            _log = log;

            Load();
        }

        public IReadOnlyList<string> ThemeOptions { get; } = new[]
        {
            "Как в системе", "Светлая", "Тёмная"
        };

        [ObservableProperty]
        private string _sharedDatabasePath = string.Empty;

        [ObservableProperty]
        private bool _useSharedDatabase;

        [ObservableProperty]
        private string _sharedStatus = "Общая база не проверялась.";

        [ObservableProperty]
        private bool _sharedStatusIsError;

        [ObservableProperty]
        private double _maxDistance = 1;

        [ObservableProperty]
        private bool _logOpenInExplorer;

        [ObservableProperty]
        private int _themeIndex;

        [ObservableProperty]
        private string _userDatabasePath = string.Empty;

        [ObservableProperty]
        private string _dataDirectory = string.Empty;

        [ObservableProperty]
        private string _logFilePath = string.Empty;

        [ObservableProperty]
        private string _userName = string.Empty;

        [ObservableProperty]
        private string _localStatistics = string.Empty;

        [ObservableProperty]
        private string _statusMessage = string.Empty;

        [ObservableProperty]
        private bool _statusIsError;

        [ObservableProperty]
        private bool _isBusy;

        /// <summary>Загружает настройки в поля страницы.</summary>
        public void Load()
        {
            var current = _settings.Current;

            SharedDatabasePath = current.SharedDatabasePath;
            UseSharedDatabase = current.UseSharedDatabase;
            MaxDistance = current.LevenshteinDistance;
            LogOpenInExplorer = current.LogOpenInExplorer;
            ThemeIndex = current.Theme switch
            {
                "Light" => 1,
                "Dark" => 2,
                _ => 0
            };

            UserDatabasePath = _appPaths.DatabasePath;
            DataDirectory = _appPaths.DataDirectory;
            LogFilePath = _log.LogFilePath;
            UserName = $"{Environment.UserDomainName}\\{Environment.UserName}";
            StatusMessage = string.Empty;
            StatusIsError = false;
        }

        /// <summary>Обновляет статистику по базам (количество записей, доступность).</summary>
        public async Task RefreshStatisticsAsync()
        {
            try
            {
                var snapshot = await Task.Run(() => _store.Load());

                var parts = new List<string>
                {
                    $"записей в объединённом списке: {snapshot.Records.Count}",
                    snapshot.LocalAvailable ? "локальная база доступна" : "локальная база недоступна"
                };

                if (snapshot.SharedEnabled)
                {
                    parts.Add(snapshot.SharedAvailable ? "общая база доступна" : "общая база недоступна");
                }

                LocalStatistics = string.Join(", ", parts);
            }
            catch (Exception ex)
            {
                LocalStatistics = $"Не удалось получить статистику: {ex.Message}";
            }
        }

        /// <summary>Сохраняет настройки и пишет изменение в журнал аудита.</summary>
        public async Task SaveAsync()
        {
            IsBusy = true;

            try
            {
                var current = _settings.Current;
                var theme = ThemeIndex switch
                {
                    1 => "Light",
                    2 => "Dark",
                    _ => "System"
                };

                var changes = new Dictionary<string, string[]>();
                AddChange(changes, "общая база включена", current.UseSharedDatabase.ToString(), UseSharedDatabase.ToString());
                AddChange(changes, "путь к общей базе", current.SharedDatabasePath, SharedDatabasePath.Trim());
                AddChange(changes, "расстояние Левенштейна", current.LevenshteinDistance.ToString(), ((int)MaxDistance).ToString());
                AddChange(changes, "тема", current.Theme, theme);
                AddChange(changes, "журналировать открытие в Проводнике", current.LogOpenInExplorer.ToString(), LogOpenInExplorer.ToString());

                var databasePath = SharedDatabasePath.Trim();
                var useShared = UseSharedDatabase;
                var distance = (int)MaxDistance;
                var logOpen = LogOpenInExplorer;

                await Task.Run(() => _settings.Update(s =>
                {
                    s.SharedDatabasePath = databasePath;
                    s.UseSharedDatabase = useShared;
                    s.LevenshteinDistance = distance;
                    s.Theme = theme;
                    s.LogOpenInExplorer = logOpen;
                }));

                if (changes.Count > 0)
                {
                    var details = JsonSerializer.Serialize(changes, AuditEntry.JsonOptions);
                    await Task.Run(() => _store.WriteAudit(AuditEntry.ActionSettings, string.Empty, details));
                }

                Shell.Window?.ApplyThemeFromSettings();

                StatusMessage = changes.Count == 0
                    ? "Изменений нет — настройки уже сохранены."
                    : $"Настройки сохранены (изменений: {changes.Count}).";
                StatusIsError = false;

                await RefreshStatisticsAsync();
            }
            catch (Exception ex)
            {
                _log.Error("Не удалось сохранить настройки", ex);
                StatusMessage = $"Ошибка сохранения настроек: {ex.Message}";
                StatusIsError = true;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Проверяет доступность общей базы по указанному пути (с созданием схемы).</summary>
        public async Task CheckSharedAsync()
        {
            IsBusy = true;

            try
            {
                var path = SharedDatabasePath.Trim();
                var (ok, error) = await Task.Run(() =>
                {
                    var result = _store.CheckSharedAvailability(path, out var message);
                    return (Ok: result, Error: message);
                });

                SharedStatus = ok
                    ? $"Общая база доступна: {path}"
                    : $"Не удалось подключиться: {error}";
                SharedStatusIsError = !ok;
            }
            catch (Exception ex)
            {
                SharedStatus = $"Не удалось подключиться: {ex.Message}";
                SharedStatusIsError = true;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Открывает папку данных приложения в Проводнике.</summary>
        public void OpenDataFolder()
        {
            _opener.Open(_appPaths.DataDirectory, TargetKind.Folder);
        }

        /// <summary>Открывает папку журналов приложения.</summary>
        public void OpenLogFolder()
        {
            _opener.Open(_appPaths.LogDirectory, TargetKind.Folder);
        }

        private static void AddChange(Dictionary<string, string[]> changes, string field, string? oldValue, string? newValue)
        {
            oldValue ??= string.Empty;
            newValue ??= string.Empty;

            if (string.Equals(oldValue, newValue, StringComparison.Ordinal)) return;

            changes[field] = new[] { oldValue, newValue };
        }
    }
}
