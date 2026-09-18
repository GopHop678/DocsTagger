using System;
using System.Collections.Generic;
using System.IO;
using DocsTagger.Models;
using DocsTagger.Services;

namespace DocsTagger.Tests
{
    /// <summary>Заглушка файлового журнала.</summary>
    internal sealed class FakeLog : ILog
    {
        public List<string> Messages { get; } = new();

        public string LogFilePath => "fake.log";

        public void Info(string message) => Messages.Add("INFO " + message);

        public void Warn(string message) => Messages.Add("WARN " + message);

        public void Error(string message, Exception? exception = null) => Messages.Add("ERROR " + message);
    }

    /// <summary>Заглушка путей приложения во временной папке.</summary>
    internal sealed class FakeAppPaths : IAppPaths, IDisposable
    {
        public FakeAppPaths()
        {
            DataDirectory = Path.Combine(Path.GetTempPath(), "DocsTaggerTests", Guid.NewGuid().ToString("N"));
            DatabasePath = Path.Combine(DataDirectory, "docs.db");
            SettingsPath = Path.Combine(DataDirectory, "settings.json");
            LogDirectory = Path.Combine(DataDirectory, "logs");
            EnsureCreated();
        }

        public string DataDirectory { get; }

        public string DatabasePath { get; }

        public string SettingsPath { get; }

        public string LogDirectory { get; }

        public void EnsureCreated()
        {
            Directory.CreateDirectory(DataDirectory);
            Directory.CreateDirectory(LogDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(DataDirectory))
                {
                    Directory.Delete(DataDirectory, true);
                }
            }
            catch (IOException)
            {
                // временная папка останется — это не влияет на тесты
            }
        }
    }

    /// <summary>Заглушка пользователя.</summary>
    internal sealed class FakeUserContext : IUserContext
    {
        public string UserName { get; set; } = "TEST\\user";

        public string MachineName { get; set; } = "TEST-PC";
    }

    /// <summary>Заглушка настроек.</summary>
    internal sealed class FakeSettingsService : ISettingsService
    {
        public AppSettings Current { get; } = new AppSettings();

        public event EventHandler? Changed;

        public void Load()
        {
        }

        public void Save()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Update(Action<AppSettings> mutate)
        {
            mutate(Current);
            Current.Normalize();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
