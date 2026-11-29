using System;
using System.IO;
using DocsTagger.Infrastructure;
using DocsTagger.Services;
using DocsTagger.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;

namespace DocsTagger
{
    /// <summary>An empty window that can be used on its own or navigated to within a Frame.</summary>
    public sealed partial class MainWindow : Window
    {
        private bool _suppressSelectionChanged;
        private bool _handledInCurrentInput;

        public MainWindow()
        {
            InitializeComponent();

            Title = "DocsTagger — тегирование документов";
            Shell.Window = this;

            ApplyIcon();
            ApplyWindowSize();
            ApplyTheme();
            Closed += OnWindowClosed;

            NavigateTo("documents");
        }

        /// <summary>Переход по тегу: documents, form, edit, settings, audit.</summary>
        public void NavigateTo(string tag, object? parameter = null)
        {
            var (pageType, navTag) = MapTag(tag);

            ContentFrame.Navigate(pageType, parameter, new SuppressNavigationTransitionInfo());
            SyncNavigationSelection(navTag);
        }

        /// <summary>Повторный щелчок по выбранному пункту: страница пересоздаётся (форма — новая запись).</summary>
        private void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (_handledInCurrentInput) return;

            if (args.IsSettingsInvoked)
            {
                NavigateTo("settings");
                return;
            }

            if (args.InvokedItemContainer is NavigationViewItem item && item.Tag is string tag)
            {
                NavigateTo(tag);
            }
        }

        /// <summary>Применяет тему из настроек (вызывается со страницы настроек).</summary>
        public void ApplyThemeFromSettings()
        {
            ApplyTheme();
        }

        private static (Type PageType, string NavTag) MapTag(string tag)
        {
            return tag switch
            {
                "form" => (typeof(DocumentFormPage), "form"),
                "edit" => (typeof(DocumentFormPage), "documents"),
                "settings" => (typeof(SettingsPage), "settings"),
                "audit" => (typeof(AuditLogPage), "audit"),
                _ => (typeof(DocumentsPage), "documents")
            };
        }

        private void SyncNavigationSelection(string navTag)
        {
            _suppressSelectionChanged = true;
            Nav.SelectedItem = navTag switch
            {
                "form" => FormItem,
                "audit" => AuditItem,
                "settings" => Nav.SettingsItem,
                _ => (object)DocumentsItem
            };
            _suppressSelectionChanged = false;
        }

        private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (_suppressSelectionChanged) return;

            _handledInCurrentInput = true;
            DispatcherQueue.TryEnqueue(() => _handledInCurrentInput = false);

            if (args.IsSettingsSelected)
            {
                NavigateTo("settings");
                return;
            }

            if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
            {
                NavigateTo(tag);
            }
        }

        private void ApplyIcon()
        {
            try
            {
                var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "DocsTagger.ico");
                if (File.Exists(icoPath))
                {
                    AppWindow.SetIcon(icoPath);
                }
            }
            catch (Exception)
            {
                // иконка не критична
            }
        }

        private void ApplyWindowSize()
        {
            try
            {
                var settings = App.Services.GetRequiredService<ISettingsService>();
                AppWindow.Resize(new SizeInt32(settings.Current.WindowWidth, settings.Current.WindowHeight));
            }
            catch (Exception)
            {
                // размер по умолчанию
            }
        }

        private void ApplyTheme()
        {
            try
            {
                if (Content is FrameworkElement root)
                {
                    var settings = App.Services.GetRequiredService<ISettingsService>();
                    root.RequestedTheme = ThemeHelper.FromString(settings.Current.Theme);
                }
            }
            catch (Exception)
            {
                // тема системы по умолчанию
            }
        }

        private void OnWindowClosed(object sender, WindowEventArgs args)
        {
            try
            {
                var settings = App.Services.GetRequiredService<ISettingsService>();
                var size = AppWindow.Size;
                settings.Update(s =>
                {
                    s.WindowWidth = size.Width;
                    s.WindowHeight = size.Height;
                });
            }
            catch (Exception)
            {
                // сохранение размера не критично
            }
        }
    }
}
