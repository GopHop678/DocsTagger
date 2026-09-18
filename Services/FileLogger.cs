using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace DocsTagger.Services
{
    /// <summary>Пишет журнал в %LOCALAPPDATA%\DocsTagger\logs\app-ГГГГММДД.log и в отладчик.</summary>
    public sealed class FileLogger : ILog
    {
        private readonly object _gate = new object();
        private readonly string _logDirectory;

        public FileLogger(IAppPaths paths)
        {
            _logDirectory = paths.LogDirectory;
            try
            {
                Directory.CreateDirectory(_logDirectory);
            }
            catch (IOException)
            {
                // журнал — вспомогательный механизм: если папка недоступна, просто пишем в отладчик
            }

            LogFilePath = Path.Combine(_logDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");
        }

        public string LogFilePath { get; }

        public void Info(string message) => Write("INFO", message, null);

        public void Warn(string message) => Write("WARN", message, null);

        public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

        private void Write(string level, string message, Exception? exception)
        {
            var line = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append(" [").Append(level).Append("] ")
                .Append(message);

            if (exception != null)
            {
                line.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);

                var inner = exception.InnerException;
                var depth = 1;
                while (inner != null && depth <= 5)
                {
                    line.Append(" --> ").Append(inner.GetType().Name).Append(": ").Append(inner.Message);
                    inner = inner.InnerException;
                    depth++;
                }

                line.AppendLine().Append(exception.StackTrace);
            }

            var text = line.ToString();
            Debug.WriteLine(text);

            try
            {
                lock (_gate)
                {
                    File.AppendAllText(LogFilePath, text + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // журнал не должен ломать приложение
            }
        }
    }
}
