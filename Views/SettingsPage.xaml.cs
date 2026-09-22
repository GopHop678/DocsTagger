using System;
using System.Collections.Generic;
using DocsTagger.Infrastructure;
using DocsTagger.Services;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DocsTagger.Views
{
    /// <summary>Страница настроек приложения.</summary>
    public sealed partial class SettingsPage : Page
    {
        private bool _initializing;

        public SettingsPage()
        {
            ViewModel = App.Services.GetRequiredService<SettingsViewModel>();

            InitializeComponent();

            DataContext = ViewModel;

            // Все всплывающие уведомления скрываются автоматически через 5 секунд.
            InfoBarAutoClose.Enable(SharedStatusBar);
            InfoBarAutoClose.Enable(StatusBar);

            Loaded += OnLoaded;
        }

        public SettingsViewModel ViewModel { get; }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            _initializing = true;

            ThemeBox.ItemsSource = ViewModel.ThemeOptions;
            ThemeBox.SelectedIndex = ViewModel.ThemeIndex;
            SharedPathBox.Text = ViewModel.SharedDatabasePath;
            UseSharedToggle.IsOn = ViewModel.UseSharedDatabase;
            MaxDistanceBox.Value = ViewModel.MaxDistance;
            LogOpenCheck.IsChecked = ViewModel.LogOpenInExplorer;
            SharedPathBox.IsEnabled = ViewModel.UseSharedDatabase;

            _initializing = false;

            await ViewModel.RefreshStatisticsAsync();
        }

        private void UseSharedToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            SharedPathBox.IsEnabled = UseSharedToggle.IsOn;
        }

        private void MaxDistanceBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (_initializing) return;
            ViewModel.MaxDistance = args.NewValue;
        }

        private void SyncFromControls()
        {
            ViewModel.SharedDatabasePath = SharedPathBox.Text ?? string.Empty;
            ViewModel.UseSharedDatabase = UseSharedToggle.IsOn;
            ViewModel.MaxDistance = double.IsNaN(MaxDistanceBox.Value) ? 1 : MaxDistanceBox.Value;
            ViewModel.LogOpenInExplorer = LogOpenCheck.IsChecked == true;
            ViewModel.ThemeIndex = ThemeBox.SelectedIndex >= 0 ? ThemeBox.SelectedIndex : 0;
        }

        private async void CheckSharedButton_Click(object sender, RoutedEventArgs e)
        {
            SyncFromControls();
            BusyRing.IsActive = true;

            try
            {
                await ViewModel.CheckSharedAsync();

                InfoBarAutoClose.Show(SharedStatusBar, ViewModel.SharedStatus,
                    ViewModel.SharedStatusIsError ? InfoBarSeverity.Error : InfoBarSeverity.Success);
            }
            finally
            {
                BusyRing.IsActive = false;
            }
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            SyncFromControls();
            BusyRing.IsActive = true;

            try
            {
                await ViewModel.SaveAsync();

                InfoBarAutoClose.Show(StatusBar, ViewModel.StatusMessage,
                    ViewModel.StatusIsError ? InfoBarSeverity.Error : InfoBarSeverity.Success);
            }
            finally
            {
                BusyRing.IsActive = false;
            }
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => ViewModel.OpenDataFolder();

        private void OpenLogFolder_Click(object sender, RoutedEventArgs e) => ViewModel.OpenLogFolder();

        private async void RefreshStatistics_Click(object sender, RoutedEventArgs e)
        {
            await ViewModel.RefreshStatisticsAsync();
        }
    }
}
