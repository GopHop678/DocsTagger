using System;
using Windows.ApplicationModel.DataTransfer;

namespace DocsTagger.Services
{
    /// <summary>Запись текста в буфер обмена Windows.</summary>
    public sealed class ClipboardService : IClipboardService
    {
        private readonly ILog _log;

        public ClipboardService(ILog log)
        {
            _log = log;
        }

        public bool TrySetText(string text)
        {
            try
            {
                var package = new DataPackage();
                package.SetText(text ?? string.Empty);
                Clipboard.SetContent(package);
                return true;
            }
            catch (Exception ex)
            {
                _log.Warn($"Не удалось записать в буфер обмена: {ex.Message}");
                return false;
            }
        }
    }
}