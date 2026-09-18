using System;
using System.Threading.Tasks;
using DocsTagger.Infrastructure;
using DocsTagger.Models;
using DocsTagger.Services;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DocsTagger.Views
{
    /// <summary>Страница-форма создания и редактирования записи.</summary>
    public sealed partial class DocumentFormPage : Page
    {
        private readonly IExplorerService _explorer;
        private bool _syncing;

        public DocumentFormPage()
        {
            ViewModel = App.Services.GetRequiredService<DocumentFormViewModel>();
            _explorer = App.Services.GetRequiredService<IExplorerService>();

            InitializeComponent();
            DataContext = ViewModel;

            PathField.HeaderText = "Путь к файлу или папке (UNC)";
            PathField.PathChanged += OnPathFieldChanged;

            TagsControl.TagsSource = ViewModel.Tags;
            TagsControl.SuggestionProvider = query => ViewModel.SuggestTags(query);

            Loaded += OnLoaded;
        }

        public DocumentFormViewModel ViewModel { get; }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is DocumentRecord record)
            {
                await ViewModel.StartEditAsync(record);
            }
            else
            {
                await ViewModel.StartNewAsync();
            }

            SyncFromViewModel();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SyncFromViewModel();
        }

        /// <summary>Переносит данные из ViewModel в поля формы.</summary>
        private void SyncFromViewModel()
        {
            _syncing = true;

            try
            {
                HeaderText.Text = ViewModel.HeaderText;
                PathField.Path = ViewModel.Path;
                PathField.IsFolder = ViewModel.IsFolder;
                NameBox.Text = ViewModel.Name;
                DescriptionBox.Text = ViewModel.Description;
                CreatedAtText.Text = ViewModel.CreatedAtText;
                TypeText.Text = ViewModel.TypeText;

                TargetBox.ItemsSource = ViewModel.TargetOptions;
                TargetBox.SelectedIndex = ViewModel.TargetIndex;

                PathWarningBar.Message = ViewModel.PathWarning;
                PathWarningBar.IsOpen = ViewModel.HasPathWarning;
            }
            finally
            {
                _syncing = false;
            }
        }

        /// <summary>Переносит данные из полей формы в ViewModel.</summary>
        private void SyncToViewModel()
        {
            ViewModel.Path = PathField.Path ?? string.Empty;
            ViewModel.Name = NameBox.Text ?? string.Empty;
            ViewModel.Description = DescriptionBox.Text ?? string.Empty;
            ViewModel.TargetIndex = TargetBox.SelectedIndex >= 0 ? TargetBox.SelectedIndex : 0;

            // Тип «файл/папка» определяет ViewModel по файловой системе (PathDropField.IsFolder —
            // только подсказка перетаскивания), поэтому здесь значение не перезаписываем.
        }

        private async void OnPathFieldChanged(object? sender, EventArgs e)
        {
            if (_syncing) return;

            ViewModel.Path = PathField.Path ?? string.Empty;

            await ViewModel.UpdatePathInfoAsync();

            _syncing = true;

            try
            {
                NameBox.Text = ViewModel.Name;
                TypeText.Text = ViewModel.TypeText;
                PathWarningBar.Message = ViewModel.PathWarning;
                PathWarningBar.IsOpen = ViewModel.HasPathWarning;
            }
            finally
            {
                _syncing = false;
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!await SaveAsync()) return;

            SyncFromViewModel();
            ShowStatus(ViewModel.StatusMessage, false);
        }

        private async void SaveAndNew_Click(object sender, RoutedEventArgs e)
        {
            if (!await SaveAsync()) return;

            await ViewModel.StartNewAsync();
            SyncFromViewModel();
            ShowStatus("Запись сохранена. Форма очищена для новой записи.", false);
        }

        private void OpenInExplorer_Click(object sender, RoutedEventArgs e)
        {
            SyncToViewModel();

            if (string.IsNullOrWhiteSpace(ViewModel.Path))
            {
                ShowStatus("Путь не указан.", true);
                return;
            }

            if (!_explorer.Open(ViewModel.Path))
            {
                ShowStatus($"Путь недоступен: {ViewModel.Path}", true);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Shell.Navigate("documents");
        }

        private async Task<bool> SaveAsync()
        {
            SyncToViewModel();

            if (!ViewModel.Validate(out var validationMessage))
            {
                ShowStatus(validationMessage, true);
                return false;
            }

            var duplicate = await ViewModel.FindDuplicateAsync();
            if (duplicate != null)
            {
                var proceed = await ConfirmAsync(
                    "Запись с таким путём уже есть",
                    $"Путь «{duplicate.UncPath}» уже сохранён ({duplicate.SourceDisplay}). " +
                    "Продолжить и создать запись только там, где её ещё нет?",
                    "Продолжить");

                if (!proceed) return false;
            }

            var (ok, error) = await ViewModel.SaveAsync();

            if (!ok)
            {
                ShowStatus(error ?? "Не удалось сохранить запись.", true);
                return false;
            }

            return true;
        }

        private void ShowStatus(string? message, bool isError)
        {
            StatusBar.Message = message ?? string.Empty;
            StatusBar.Severity = isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;
            StatusBar.IsOpen = true;
        }

        private async Task<bool> ConfirmAsync(string title, string message, string primaryText)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = message,
                PrimaryButtonText = primaryText,
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };

            var result = await dialog.ShowAsync();
            return result == ContentDialogResult.Primary;
        }
    }
}