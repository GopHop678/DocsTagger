using System;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DocsTagger.Infrastructure
{
    /// <summary>
    /// Автоматическое скрытие всплывающих уведомлений (InfoBar) через заданный интервал.
    /// Постоянные предупреждения о состоянии (например, недоступность общей базы) не закрываются.
    /// </summary>
    public static class InfoBarAutoClose
    {
        /// <summary>Интервал автоскрытия по умолчанию: 5 секунд.</summary>
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

        private static readonly ConditionalWeakTable<InfoBar, DispatcherQueueTimer> Timers = new();

        /// <summary>Включает автоскрытие уведомления (вызывается один раз из конструктора страницы).</summary>
        public static void Enable(InfoBar bar, TimeSpan? timeout = null)
        {
            var interval = timeout ?? DefaultTimeout;

            if (!Timers.TryGetValue(bar, out var timer))
            {
                timer = CreateTimer(bar, interval);
                if (timer == null) return;

                Timers.Add(bar, timer);
                bar.Unloaded += (_, _) => timer.Stop();

                bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (sender, _) =>
                {
                    if (sender is InfoBar { IsOpen: true })
                    {
                        Restart(timer, interval);
                    }
                    else
                    {
                        timer.Stop();
                    }
                });
            }

            timer.Interval = interval;
        }

        /// <summary>Показывает уведомление и перезапускает отсчёт автоскрытия.</summary>
        public static void Show(InfoBar bar, string? message, InfoBarSeverity severity, TimeSpan? timeout = null)
        {
            bar.Message = message ?? string.Empty;
            bar.Severity = severity;
            bar.IsOpen = true;

            RestartTimer(bar, timeout);
        }

        /// <summary>
        /// Управляет уведомлением о состоянии: показ/скрытие без перезапуска отсчёта,
        /// если то же сообщение уже показано (чтобы фоновое обновление не «продлевало» его).
        /// </summary>
        public static void Set(InfoBar bar, string? message, InfoBarSeverity severity, bool show, TimeSpan? timeout = null)
        {
            var text = message ?? string.Empty;

            if (!show)
            {
                bar.Message = text;
                bar.IsOpen = false;
                return;
            }

            if (bar.IsOpen &&
                string.Equals(bar.Message, text, StringComparison.Ordinal) &&
                bar.Severity == severity)
            {
                return;
            }

            bar.Message = text;
            bar.Severity = severity;
            bar.IsOpen = true;

            RestartTimer(bar, timeout);
        }

        private static void RestartTimer(InfoBar bar, TimeSpan? timeout)
        {
            if (!Timers.TryGetValue(bar, out var timer) || timer == null) return;

            Restart(timer, timeout ?? DefaultTimeout);
        }

        private static DispatcherQueueTimer? CreateTimer(InfoBar bar, TimeSpan interval)
        {
            var queue = bar.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
            if (queue == null) return null;

            var timer = queue.CreateTimer();
            timer.Interval = interval;
            timer.IsRepeating = false;
            timer.Tick += (_, _) => bar.IsOpen = false;

            return timer;
        }

        private static void Restart(DispatcherQueueTimer timer, TimeSpan interval)
        {
            timer.Interval = interval;
            timer.Stop();
            timer.Start();
        }
    }
}
