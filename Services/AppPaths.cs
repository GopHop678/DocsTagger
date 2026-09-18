using System;
using System.IO;

namespace DocsTagger.Services
{
    /// <summary>
    /// Пути данных приложения. Приложение unpackaged, поэтому всё лежит в %LOCALAPPDATA%\DocsTagger.
    /// </summary>
    public sealed class AppPaths : IAppPaths
    {
        public AppPaths()
        {
            DataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DocsTagger");

            DatabasePath = Path.Combine(DataDirectory, "docs.db");
            SettingsPath = Path.Combine(DataDirectory, "settings.json");
            LogDirectory = Path.Combine(DataDirectory, "logs");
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
    }
}
