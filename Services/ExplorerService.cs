using System;
using System.Diagnostics;
using System.IO;

namespace DocsTagger.Services
{
    /// <summary>Открывает файл (выделяя его) или папку в Проводнике Windows.</summary>
    public sealed class ExplorerService : IExplorerService
    {
        private readonly IPathService _paths;
        private readonly ILog _log;

        public ExplorerService(IPathService paths, ILog log)
        {
            _paths = paths;
            _log = log;
        }

        public bool Open(string path)
        {
            var value = _paths.Normalize(path);
            if (value.Length == 0) return false;

            try
            {
                if (Directory.Exists(value))
                {
                    Start($"/e,\"{value}\"");
                    return true;
                }

                if (File.Exists(value))
                {
                    Start($"/select,\"{value}\"");
                    return true;
                }

                _log.Warn($"Путь недоступен для открытия в Проводнике: {value}");
                return false;
            }
            catch (Exception ex)
            {
                _log.Error($"Не удалось открыть путь в Проводнике: {value}", ex);
                return false;
            }
        }

        private static void Start(string arguments)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", arguments)
            {
                UseShellExecute = true
            };

            Process.Start(startInfo);
        }
    }
}