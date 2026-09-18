using System;
using System.IO;
using System.Text;
using System.Text.Json;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>Настройки пользователя в JSON рядом с базой (атомарная запись).</summary>
    public sealed class JsonSettingsService : ISettingsService
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private readonly IAppPaths _paths;
        private readonly ILog _log;
        private AppSettings _current = new AppSettings();

        public JsonSettingsService(IAppPaths paths, ILog log)
        {
            _paths = paths;
            _log = log;
        }

        public AppSettings Current => _current;

        public event EventHandler? Changed;

        public void Load()
        {
            _paths.EnsureCreated();

            try
            {
                if (File.Exists(_paths.SettingsPath))
                {
                    var json = File.ReadAllText(_paths.SettingsPath, Encoding.UTF8);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json, Options);
                    if (loaded != null)
                    {
                        _current = loaded;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                _log.Error("Не удалось прочитать settings.json, применяются настройки по умолчанию", ex);
                _current = new AppSettings();
            }

            _current.Normalize();
        }

        public void Save()
        {
            _paths.EnsureCreated();

            try
            {
                var json = JsonSerializer.Serialize(_current, Options);
                var tempPath = _paths.SettingsPath + ".tmp";
                File.WriteAllText(tempPath, json, Encoding.UTF8);

                if (File.Exists(_paths.SettingsPath))
                {
                    File.Replace(tempPath, _paths.SettingsPath, null);
                }
                else
                {
                    File.Move(tempPath, _paths.SettingsPath);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _log.Error("Не удалось сохранить settings.json", ex);
            }
        }

        public void Update(Action<AppSettings> mutate)
        {
            mutate(_current);
            _current.Normalize();
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
