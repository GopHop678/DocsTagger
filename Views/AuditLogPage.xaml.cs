using System;
using System.Threading.Tasks;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DocsTagger.Views
{
    /// <summary>Страница журнала аудита.</summary>
    public sealed partial class AuditLogPage : Page
    {
        private bool _initializing;
        private DispatcherQueueTimer? _limitTimer;

        public AuditLogPage()
        {
            ViewModel = App.Services.GetRequiredService<AuditLogViewModel>();

            InitializeComponent();

            DataContext = ViewModel;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        public AuditLogViewModel ViewModel { get; }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            _initializing = true;

            ActionBox.ItemsSource = ViewModel.ActionOptions;
            ActionBox.SelectedIndex = ViewModel.ActionIndex;
            SourceBox.ItemsSource = ViewModel.SourceOptions;
            SourceBox.SelectedIndex = ViewModel.SourceIndex;
            LimitBox.Value = ViewModel.Limit;

            _initializing = false;

            await ViewModel.LoadAsync();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // Страница удаляется при переходе в другой раздел: останавливаем отложенную перечитку.
            _limitTimer?.Stop();
        }

        /// <summary>Действие — фильтрация уже загруженного списка, база не опрашивается.</summary>
        private void ActionBox_SelectionChanged(object sender, EventArgs e)
        {
            if (_initializing) return;

            ViewModel.ActionIndex = ActionBox.SelectedIndex >= 0 ? ActionBox.SelectedIndex : 0;
            ViewModel.ApplyFilter();
        }

        /// <summary>Источник — смена баз(ы), нужна перечитка журнала.</summary>
        private async void SourceBox_SelectionChanged(object sender, EventArgs e)
        {
            if (_initializing) return;

            ViewModel.SourceIndex = SourceBox.SelectedIndex >= 0 ? SourceBox.SelectedIndex : 0;
            await ReloadAsync();
        }

        /// <summary>Число записей — перечитка с задержкой: NumberBox шлёт событие на каждое нажатие.</summary>
        private void LimitBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (_initializing) return;

            ViewModel.Limit = double.IsNaN(args.NewValue) ? 500 : (int)args.NewValue;
            ScheduleReload();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            _limitTimer?.Stop();
            await ReloadAsync();
        }

        private void ScheduleReload()
        {
            _limitTimer ??= CreateLimitTimer();
            _limitTimer.Stop();
            _limitTimer.Start();
        }

        private DispatcherQueueTimer CreateLimitTimer()
        {
            var timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.IsRepeating = false;
            timer.Tick += async (_, _) => await ReloadAsync();
            return timer;
        }

        private Task ReloadAsync() => ViewModel.LoadAsync();
    }
}