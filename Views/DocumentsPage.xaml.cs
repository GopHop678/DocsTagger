using System;
using System.Threading.Tasks;
using DocsTagger.Infrastructure;
using DocsTagger.Models;
using DocsTagger.Services;
using DocsTagger.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace DocsTagger.Views
{
    /// <summary>Страница со списком всех сохранённых документов: таблица, поиск, действия.</summary>
    public sealed partial class DocumentsPage : Page
    {
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _searchTimer;

        public DocumentsPage()
        {
            ViewModel = App.Services.GetRequiredService<DocumentsViewModel>();

            InitializeComponent();
            DataContext = ViewModel;

            _searchTimer = DispatcherQueue.CreateTimer();
            _searchTimer.Interval = TimeSpan.FromMilliseconds(300);
            _searchTimer.IsRepeating = false;
            _searchTimer.Tick += (_, _) => RunSearch();

            // Все всплывающие уведомления скрываются автоматически через 5 секунд.
            InfoBarAutoClose.Enable(ConnectionBar);
            InfoBarAutoClose.Enable(TransientBar);

            FuzzyToggle.IsOn = ViewModel.UseFuzzySearch;

            Loaded += OnLoaded;
        }

        public DocumentsViewModel ViewModel { get; }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            await LoadAsync();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ViewModel.Items.Count == 0)
            {
                await LoadAsync();
            }
        }

        private async Task LoadAsync()
        {
            await ViewModel.LoadAsync();
            UpdateVisualState();

            if (Shell.PendingMessage != null)
            {
                ShowTransient(Shell.PendingMessage, Shell.PendingIsError ? InfoBarSeverity.Error : InfoBarSeverity.Success);
                Shell.ClearStatus();
            }
        }

        private void RunSearch()
        {
            ViewModel.SearchQuery = SearchBox.Text ?? string.Empty;
            ViewModel.ApplyFilter();
            UpdateVisualState();
        }

        private void UpdateVisualState()
        {
            InfoBarAutoClose.Set(ConnectionBar, ViewModel.ConnectionStatus,
                InfoBarSeverity.Warning, ViewModel.HasConnectionWarning);

            // При точном режиме надпись скрывается, но место под неё остаётся (MinWidth у TextBlock),
            // поэтому кнопки «Добавить»/«Обновить» не смещаются.
            DistanceInfo.Text = ViewModel.UseFuzzySearch
                ? $"N = {ViewModel.MaxDistance}"
                : string.Empty;

            EmptyState.Visibility = ViewModel.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            NameHeader.Text = "Наименование файла" + ViewModel.SortIndicator("name");
            DescriptionHeader.Text = "Описание" + ViewModel.SortIndicator("description");
            TagsHeader.Text = "Теги (по алфавиту)" + ViewModel.SortIndicator("tags");
            CreatedHeader.Text = "Дата создания" + ViewModel.SortIndicator("created");
            SourceHeader.Text = "Источник" + ViewModel.SortIndicator("source");
        }

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.SuggestionChosen) return;

            _searchTimer.Stop();
            _searchTimer.Start();
        }

        private void FuzzyToggle_Toggled(object sender, RoutedEventArgs e)
        {
            ViewModel.UseFuzzySearch = FuzzyToggle.IsOn;
            ViewModel.ApplyFilter();
            UpdateVisualState();
        }

        private void SortHeader_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not string column) return;

            ViewModel.SortBy(column);
            UpdateVisualState();
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            Shell.Navigate("form");
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadAsync();
        }

        private void DocumentsList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is DocumentRecord record)
            {
                OpenRecord(record);
            }
        }

        private void OpenRow_Click(object sender, RoutedEventArgs e)
        {
            if (RecordFromSender(sender) is { } record) OpenRecord(record);
        }

        private void EditRow_Click(object sender, RoutedEventArgs e)
        {
            if (RecordFromSender(sender) is { } record)
            {
                Shell.Navigate("edit", record);
            }
        }

        private void CopyPathRow_Click(object sender, RoutedEventArgs e)
        {
            if (RecordFromSender(sender) is not { } record) return;

            try
            {
                var package = new DataPackage();
                package.SetText(record.UncPath);
                Clipboard.SetContent(package);
                ShowTransient($"Путь скопирован: {record.UncPath}", InfoBarSeverity.Success);
            }
            catch (Exception)
            {
                ShowTransient("Не удалось скопировать путь в буфер обмена.", InfoBarSeverity.Warning);
            }
        }

        private async void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (RecordFromSender(sender) is { } record)
            {
                await DeleteWithConfirmationAsync(record);
            }
        }

        private async Task DeleteWithConfirmationAsync(DocumentRecord record)
        {
            var confirmed = await ConfirmAsync(
                "Удалить запись?",
                $"Запись «{record.Name}» будет удалена из базы ({record.SourceDisplay}). Сам файл на диске не удаляется.",
                "Удалить");

            if (!confirmed) return;

            var (ok, error) = await ViewModel.DeleteAsync(record);

            if (ok)
            {
                UpdateVisualState();
                ShowTransient($"Запись «{record.Name}» удалена.", InfoBarSeverity.Success);
            }
            else
            {
                ShowTransient($"Не удалось удалить запись: {error}", InfoBarSeverity.Error);
            }
        }

        private void OpenRecord(DocumentRecord record)
        {
            var result = ViewModel.Open(record);

            if (result.Outcome == OpenOutcome.CopiedText)
            {
                ShowTransient("Значение скопировано в буфер обмена.", InfoBarSeverity.Success);
            }
            else if (result.Outcome == OpenOutcome.NothingToOpen)
            {
                ShowTransient("Нечего открывать: значение пустое.", InfoBarSeverity.Warning);
            }
            else if (result.Outcome == OpenOutcome.Failed)
            {
                ShowTransient(result.Error ?? "Не удалось открыть значение.", InfoBarSeverity.Warning);
            }
        }

        private void ShowTransient(string message, InfoBarSeverity severity)
        {
            InfoBarAutoClose.Show(TransientBar, message, severity);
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

        private static DocumentRecord? RecordFromSender(object sender)
        {
            return (sender as FrameworkElement)?.DataContext as DocumentRecord;
        }

        private void SearchAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            args.Handled = true;
            SearchBox.Focus(FocusState.Programmatic);
        }

        private void AddAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            args.Handled = true;
            Shell.Navigate("form");
        }

        private async void RefreshAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            args.Handled = true;
            await LoadAsync();
        }

        private async void DeleteAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            args.Handled = true;

            if (DocumentsList.SelectedItem is DocumentRecord record)
            {
                await DeleteWithConfirmationAsync(record);
            }
        }
    }
}
