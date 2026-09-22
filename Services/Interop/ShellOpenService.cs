using System;
using System.Diagnostics;
using System.IO;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>
    /// Открывает значение записи: папку — Проводником, файл — Проводником с выделением,
    /// веб-ссылку — браузером по умолчанию, произвольный текст — копированием в буфер обмена.
    /// </summary>
    public sealed class ShellOpenService : ITargetOpener
    {
        private readonly IPathService _paths;
        private readonly IClipboardService _clipboard;
        private readonly ILog _log;

        public ShellOpenService(IPathService paths, IClipboardService clipboard, ILog log)
        {
            _paths = paths;
            _clipboard = clipboard;
            _log = log;
        }

        public OpenResult Open(string value, TargetKind kind)
        {
            var target = (value ?? string.Empty).Trim();
            if (target.Length == 0)
            {
                return new OpenResult(OpenOutcome.NothingToOpen, "Значение не заполнено.");
            }

            try
            {
                switch (kind)
                {
                    case TargetKind.Link:
                        return OpenLink(target);

                    case TargetKind.Text:
                        return _clipboard.TrySetText(target)
                            ? new OpenResult(OpenOutcome.CopiedText)
                            : new OpenResult(OpenOutcome.Failed, "Не удалось скопировать значение в буфер обмена.");

                    default:
                        return OpenPath(_paths.Normalize(target));
                }
            }
            catch (Exception ex)
            {
                _log.Error($"Не удалось открыть значение «{target}»", ex);
                return new OpenResult(OpenOutcome.Failed, ex.Message);
            }
        }

        private OpenResult OpenLink(string target)
        {
            var url = target.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + target : target;

            if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(url, UriKind.Absolute, out var fileUri) &&
                fileUri.IsFile)
            {
                return OpenPath(fileUri.LocalPath);
            }

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            _log.Info($"Ссылка открыта: {url}");
            return new OpenResult(OpenOutcome.Opened);
        }

        private OpenResult OpenPath(string path)
        {
            if (path.Length == 0)
            {
                return new OpenResult(OpenOutcome.NothingToOpen, "Значение не заполнено.");
            }

            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/e,\"{path}\"") { UseShellExecute = true });
                _log.Info($"Папка открыта: {path}");
                return new OpenResult(OpenOutcome.Opened);
            }

            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                _log.Info($"Файл открыт с выделением: {path}");
                return new OpenResult(OpenOutcome.Opened);
            }

            _log.Warn($"Значение недоступно: {path}");
            return new OpenResult(OpenOutcome.Failed, $"Недоступно: {path}");
        }
    }
}