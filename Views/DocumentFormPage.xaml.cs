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

namespace DocsTagger.Views
{
    /// <summary>Страница-форма создания и редактирования записи.</summary>
    public sealed partial class DocumentFormPage : Page
    {
        private readonly ITargetOpener _opener;
        private bool _syncing;

        public DocumentFormPage()
        {
            ViewModel = App.Services.GetRequiredService<DocumentFormViewModel>();
            _opener = App.Services.GetRequiredService<ITargetOpener>();

            InitializeComponent();
            DataContext = ViewModel;

            PathField.HeaderText = "Ссылка, путь или текст";
            PathField.PathChanged += OnPathFieldChanged;

            TagsControl.TagsSource = ViewModel.Tags;
            TagsControl.SuggestionProvider = query => ViewModel.SuggestTags(query);

            // Клик в любом месте страницы мимо редактора тегов закрывает список подсказок:
            // подписка с handledEventsToo=true, чтобы срабатывало и когда клик уже обработан
            // другим элементом (например, полем ввода).
            AddHandler(PointerPressedEvent, new PointerEventHandler(Page_PointerPressed), true);

            // Все всплывающие уведомления скрываются автоматически через 5 секунд.
            InfoBarAutoClose.Enable(PathWarningBar);
            InfoBarAutoClose.Enable(StatusBar);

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

            await SyncFromViewModelAsync();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await SyncFromViewModelAsync();
        }

        /// <summary>Переносит данные из ViewModel в поля формы.</summary>
        private async Task SyncFromViewModelAsync()
        {
            _syncing = true;

            try
            {
                HeaderText.Text = ViewModel.HeaderText;
                PathField.Path = ViewModel.Path;

                NameBox.Text = ViewModel.Name;
                DescriptionBox.Text = ViewModel.Description;
                CreatedAtText.Text = ViewModel.CreatedAtText;
                TypeText.Text = ViewModel.TypeText;

                TargetBox.ItemsSource = ViewModel.TargetOptions;
                TargetBox.SelectedIndex = ViewModel.TargetIndex;
            }
            finally
            {
                _syncing = false;
            }

            await RefreshPathStatusAsync();
        }

        /// <summary>Пересчитывает вид значения и обновляет лейбл, тип объекта и предупреждение.</summary>
        private async Task RefreshPathStatusAsync()
        {
            await ViewModel.UpdatePathInfoAsync();
            ApplyPathStatus();
        }

        private void ApplyPathStatus()
        {
            PathField.StatusText = ViewModel.PathStatusText;
            TypeText.Text = ViewModel.TypeText;
            InfoBarAutoClose.Set(PathWarningBar, ViewModel.PathWarning, InfoBarSeverity.Warning, ViewModel.HasPathWarning);
        }

        /// <summary>Переносит данные из полей формы в ViewModel.</summary>
        private void SyncToViewModel()
        {
            ViewModel.Path = PathField.Path ?? string.Empty;
            ViewModel.Name = NameBox.Text ?? string.Empty;
            ViewModel.Description = DescriptionBox.Text ?? string.Empty;
            ViewModel.TargetIndex = TargetBox.SelectedIndex >= 0 ? TargetBox.SelectedIndex : 0;

            // Тип «файл/папка/ссылка/текст» определяет ViewModel по содержимому поля
            // (PathDropField.StatusText — только подпись о выбранном объекте), поэтому здесь значение не перезаписываем.
        }

        private async void OnPathFieldChanged(object? sender, EventArgs e)
        {
            if (_syncing) return;

            ViewModel.Path = PathField.Path ?? string.Empty;

            await RefreshPathStatusAsync();

            _syncing = true;

            try
            {
                NameBox.Text = ViewModel.Name;
            }
            finally
            {
                _syncing = false;
            }
        }

        /// <summary>Клик на странице мимо списка тегов закрывает выпадающий список подсказок.</summary>
        private void Page_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (TagsControl.ContainsElement(e.OriginalSource)) return;

            TagsControl.CloseSuggestions();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!await SaveAsync()) return;

            Shell.SetStatus("Запись сохранена.", false);
            Shell.Navigate("documents");
        }

        private async void SaveAndNew_Click(object sender, RoutedEventArgs e)
        {
            if (!await SaveAsync()) return;

            await ViewModel.StartNewAsync();
            await SyncFromViewModelAsync();
            ShowStatus("Запись сохранена.", false);
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            SyncToViewModel();

            if (string.IsNullOrWhiteSpace(ViewModel.Path))
            {
                ShowStatus("Значение не указано.", true);
                return;
            }

            var result = _opener.Open(ViewModel.Path, ViewModel.Kind);

            if (result.Outcome == OpenOutcome.CopiedText)
            {
                ShowStatus("Значение скопировано в буфер обмена.", false);
            }
            else if (result.Outcome == OpenOutcome.Failed)
            {
                ShowStatus(result.Error ?? "Не удалось открыть значение.", true);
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
            InfoBarAutoClose.Show(StatusBar, message, isError ? InfoBarSeverity.Error : InfoBarSeverity.Success);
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