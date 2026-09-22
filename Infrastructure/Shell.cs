using DocsTagger.Services;
using Microsoft.UI.Xaml;

namespace DocsTagger.Infrastructure
{
    /// <summary>Доступ к навигации и главному окну из страниц.</summary>
    public static class Shell
    {
        public static MainWindow? Window { get; internal set; }

        /// <summary>тложенное сообщение для показа на следующей странице.</summary>
        public static string? PendingMessage { get; private set; }
        public static bool PendingIsError { get; private set; }

        public static void SetStatus(string message, bool isError)
        {
            PendingMessage = message;
            PendingIsError = isError;
        }

        public static void ClearStatus()
        {
            PendingMessage = null;
        }

        public static void Navigate(string tag, object? parameter = null)
        {
            Window?.NavigateTo(tag, parameter);
        }
    }

    /// <summary>Преобразование строки темы из настроек в ElementTheme.</summary>
    public static class ThemeHelper
    {
        public static ElementTheme FromString(string? theme)
        {
            return theme switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
        }

        public static string ToSettingsValue(ElementTheme theme)
        {
            return theme switch
            {
                ElementTheme.Light => "Light",
                ElementTheme.Dark => "Dark",
                _ => "System"
            };
        }
    }
}
