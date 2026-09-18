using System;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DocsTagger.Views
{
    /// <summary>Страница журнала аудита.</summary>
    public sealed partial class AuditLogPage : Page
    {
        private bool _initializing;

        public AuditLogPage()
        {
            ViewModel = App.Services.GetRequiredService<AuditLogViewModel>();

            InitializeComponent();

            DataContext = ViewModel;
            Loaded += OnLoaded;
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

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing) return;

            ViewModel.ActionIndex = ActionBox.SelectedIndex >= 0 ? ActionBox.SelectedIndex : 0;
            ViewModel.SourceIndex = SourceBox.SelectedIndex >= 0 ? SourceBox.SelectedIndex : 0;
            ViewModel.ApplyFilter();
        }

        private void LimitBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (_initializing) return;

            ViewModel.Limit = double.IsNaN(args.NewValue) ? 500 : (int)args.NewValue;
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            BusyRing.IsActive = true;

            try
            {
                await ViewModel.LoadAsync();
            }
            finally
            {
                BusyRing.IsActive = false;
            }
        }
    }
}