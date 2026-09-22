using System;
using System.Threading;
using DocsTagger.Infrastructure;
using DocsTagger.Services;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace DocsTagger
{
    /// <summary>Точка входа приложения: DI-контейнер, настройки, единый экземпляр, главное окно.</summary>
    public partial class App : Application
    {
        private static Mutex? _singleInstanceMutex;
        private Window? _window;

        public App()
        {
            InitializeComponent();

            Services = ConfigureServices();
            UnhandledException += OnUnhandledException;
        }

        /// <summary>Контейнер зависимостей приложения.</summary>
        public static IServiceProvider Services { get; private set; } = null!;

        /// <summary>Главное окно (нужно для диалогов и файловых пикеров).</summary>
        public static Window? RootWindow { get; private set; }

        private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            services.AddSingleton<IAppPaths, AppPaths>();
            services.AddSingleton<ILog, FileLogger>();
            services.AddSingleton<IUserContext, UserContext>();
            services.AddSingleton<ISettingsService, JsonSettingsService>();
            services.AddSingleton<IPathService, PathService>();
            services.AddSingleton<ISearchService, LevenshteinSearchService>();
            services.AddSingleton<IClipboardService, ClipboardService>();
            services.AddSingleton<ITargetOpener, ShellOpenService>();
            services.AddSingleton<DocumentStore>();

            services.AddTransient<DocumentsViewModel>();
            services.AddTransient<DocumentFormViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<AuditLogViewModel>();

            return services.BuildServiceProvider();
        }

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            var paths = Services.GetRequiredService<IAppPaths>();
            paths.EnsureCreated();

            _singleInstanceMutex = new Mutex(true, @"Local\DocsTagger.SingleInstance", out var createdNew);
            if (!createdNew)
            {
                NativeMethods.ShowInfo("DocsTagger уже запущен. Закройте предыдущее окно приложения.");
                Environment.Exit(0);
                return;
            }

            var settings = Services.GetRequiredService<ISettingsService>();
            settings.Load();

            var log = Services.GetRequiredService<ILog>();
            var user = Services.GetRequiredService<IUserContext>();
            log.Info($"Запуск DocsTagger. Пользователь: {user.UserName}, машина: {user.MachineName}, база: {paths.DatabasePath}");

            _window = new MainWindow();
            RootWindow = _window;
            _window.Activate();
        }

        private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            var log = Services.GetService<ILog>();
            log?.Error("Необработанное исключение", e.Exception);
            log?.Info("Полный текст исключения: " + e.Exception);
        }
    }
}
