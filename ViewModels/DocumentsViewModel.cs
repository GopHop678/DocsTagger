using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DocsTagger.Models;
using DocsTagger.Services;

namespace DocsTagger.ViewModels
{
    /// <summary>Страница со списком всех сохранённых документов: загрузка, поиск, сортировка.</summary>
    public sealed partial class DocumentsViewModel : ObservableObject
    {
        private readonly DocumentStore _store;
        private readonly ISearchService _search;
        private readonly ISettingsService _settings;
        private readonly ITargetOpener _opener;
        private readonly ILog _log;

        private List<DocumentRecord> _all = new();

        public DocumentsViewModel(
            DocumentStore store,
            ISearchService search,
            ISettingsService settings,
            ITargetOpener opener,
            ILog log)
        {
            _store = store;
            _search = search;
            _settings = settings;
            _opener = opener;
            _log = log;

            MaxDistance = settings.Current.LevenshteinDistance;
        }

        public ObservableCollection<DocumentRecord> Items { get; } = new();

        [ObservableProperty]
        private string _searchQuery = string.Empty;

        [ObservableProperty]
        private bool _useFuzzySearch = true;

        [ObservableProperty]
        private string _statusText = "Загрузка…";

        [ObservableProperty]
        private string _connectionStatus = string.Empty;

        [ObservableProperty]
        private bool _hasConnectionWarning;

        [ObservableProperty]
        private bool _isBusy;

        [ObservableProperty]
        private int _maxDistance = 1;

        [ObservableProperty]
        private string _sortColumn = "name";

        [ObservableProperty]
        private bool _sortAscending = true;

        [ObservableProperty]
        private string _emptyStateText = "Записей пока нет. Добавьте первую запись на странице «Добавить».";

        /// <summary>Загружает объединённый список из пользовательской и общей баз.</summary>
        public async Task LoadAsync()
        {
            IsBusy = true;

            try
            {
                var snapshot = await Task.Run(() => _store.Load());

                _all = snapshot.Records.ToList();
                MaxDistance = _settings.Current.LevenshteinDistance;
                ConnectionStatus = BuildStatusText(snapshot);
                HasConnectionWarning = !snapshot.LocalAvailable ||
                                       (snapshot.SharedEnabled && !snapshot.SharedAvailable);

                ApplyFilter();
            }
            catch (Exception ex)
            {
                _log.Error("Не удалось загрузить список документов", ex);
                ConnectionStatus = $"Ошибка загрузки: {ex.Message}";
                HasConnectionWarning = true;
                StatusText = "Не удалось загрузить записи";
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Применяет строку поиска к загруженному списку.</summary>
        public void ApplyFilter()
        {
            var mode = UseFuzzySearch ? SearchMode.Fuzzy : SearchMode.Exact;
            var found = _search.Search(_all, SearchQuery, MaxDistance, mode);

            var ordered = string.IsNullOrWhiteSpace(SearchQuery)
                ? SortForDisplay(found)
                : found;

            Items.Clear();
            foreach (var record in ordered)
            {
                Items.Add(record);
            }

            StatusText = string.IsNullOrWhiteSpace(SearchQuery)
                ? $"Всего записей: {Items.Count}"
                : $"Найдено: {Items.Count} из {_all.Count}";

            EmptyStateText = _all.Count == 0
                ? "Записей пока нет. Добавьте первую запись на странице «Добавить»."
                : "Ничего не найдено. Измените запрос или порог Левенштейна в настройках.";
        }

        /// <summary>Сортировка по клику на заголовок колонки.</summary>
        public void SortBy(string column)
        {
            if (string.Equals(SortColumn, column, StringComparison.Ordinal))
            {
                SortAscending = !SortAscending;
            }
            else
            {
                SortColumn = column;
                SortAscending = true;
            }

            ApplyFilter();
        }

        public string SortIndicator(string column)
        {
            if (!string.Equals(SortColumn, column, StringComparison.Ordinal)) return string.Empty;
            return SortAscending ? " ▲" : " ▼";
        }

        private IEnumerable<DocumentRecord> SortForDisplay(IEnumerable<DocumentRecord> records)
        {
            Func<DocumentRecord, object> key = SortColumn switch
            {
                "description" => r => r.Description,
                "tags" => r => r.TagsDisplay,
                "created" => r => r.CreatedAt,
                "source" => r => r.SourceDisplay,
                _ => r => r.Name
            };

            return SortAscending
                ? records.OrderBy(key).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                : records.OrderByDescending(key).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
        }

        /// <summary>ткрывает значение записи: файл, папка, ссылка или текст.</summary>
        public OpenResult Open(DocumentRecord record)
        {
            var result = _opener.Open(record.UncPath, record.Kind);

            _store.WriteAudit(AuditEntry.ActionOpen, record.UncPath, result.Outcome switch
            {
                OpenOutcome.Opened => "Открыто",
                OpenOutcome.CopiedText => "Скопировано в буфер обмена",
                OpenOutcome.NothingToOpen => "Нечего открывать",
                _ => "Ошибка: " + (result.Error ?? string.Empty)
            });

            return result;
        }

        /// <summary>Удаляет запись из базы (файл на диске не трогаем).</summary>
        public async Task<(bool Ok, string? Error)> DeleteAsync(DocumentRecord record)
        {
            try
            {
                await Task.Run(() => _store.Delete(record, record.Source));
                await LoadAsync();
                return (true, null);
            }
            catch (Exception ex)
            {
                _log.Error($"Не удалось удалить запись {record.UncPath}", ex);
                return (false, ex.Message);
            }
        }

        private static string BuildStatusText(StoreSnapshot snapshot)
        {
            var parts = new List<string>
            {
                snapshot.LocalAvailable ? "Локальная база: доступна" : "Локальная база: ошибка"
            };

            parts.Add(snapshot.SharedEnabled
                ? (snapshot.SharedAvailable ? "Общая база: доступна" : "Общая база: недоступна")
                : "Общая база: выключена");

            return string.Join(" · ", parts);
        }
    }
}
