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
    /// <summary>Форма создания и редактирования записи «путь + теги».</summary>
    public sealed partial class DocumentFormViewModel : ObservableObject
    {
        private readonly DocumentStore _store;
        private readonly ISettingsService _settings;
        private readonly IPathService _paths;
        private readonly ISearchService _search;
        private readonly ILog _log;

        private DocumentRecord? _editing;
        private DateTimeOffset _createdAt = DateTimeOffset.UtcNow;

        public DocumentFormViewModel(
            DocumentStore store,
            ISettingsService settings,
            IPathService paths,
            ISearchService search,
            ILog log)
        {
            _store = store;
            _settings = settings;
            _paths = paths;
            _search = search;
            _log = log;

            SharedEnabled = store.SharedEnabled;
        }

        /// <summary>Теги текущей записи (отображаются чипами).</summary>
        public ObservableCollection<string> Tags { get; } = new();

        /// <summary>Все теги из обеих баз для автодополнения.</summary>
        public ObservableCollection<string> AllTags { get; } = new();

        public IReadOnlyList<string> TargetOptions { get; } = new[]
        {
            "Локально", "Общая база", "В обе базы"
        };

        [ObservableProperty]
        private string _path = string.Empty;

        [ObservableProperty]
        private string _name = string.Empty;

        [ObservableProperty]
        private string _description = string.Empty;

        [ObservableProperty]
        private bool _isFolder;

        [ObservableProperty]
        private string _typeText = "Файл";

        [ObservableProperty]
        private string _createdAtText = string.Empty;

        [ObservableProperty]
        private string _headerText = "Новая запись";

        [ObservableProperty]
        private bool _isEditing;

        [ObservableProperty]
        private string _pathWarning = string.Empty;

        [ObservableProperty]
        private bool _hasPathWarning;

        [ObservableProperty]
        private bool _sharedEnabled;

        [ObservableProperty]
        private int _targetIndex;

        [ObservableProperty]
        private string _statusMessage = string.Empty;

        [ObservableProperty]
        private bool _hasStatusError;

        public string UserDatabasePath => _store.Local.DatabasePath;

        private DocumentSource TargetSource => TargetIndex switch
        {
            1 => DocumentSource.Shared,
            2 => DocumentSource.Both,
            _ => DocumentSource.Local
        };

        /// <summary>Подготовка формы для новой записи.</summary>
        public async Task StartNewAsync()
        {
            _editing = null;
            IsEditing = false;
            HeaderText = "Новая запись";
            Path = string.Empty;
            Name = string.Empty;
            Description = string.Empty;
            IsFolder = false;
            TypeText = "Файл";
            Tags.Clear();

            _createdAt = DateTimeOffset.UtcNow;
            CreatedAtText = _createdAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

            SharedEnabled = _store.SharedEnabled;
            TargetIndex = SharedEnabled ? 2 : 0;

            ClearMessages();
            await ReloadTagsAsync();
        }

        /// <summary>Подготовка формы для редактирования существующей записи.</summary>
        public async Task StartEditAsync(DocumentRecord record)
        {
            _editing = record.Clone();
            IsEditing = true;
            HeaderText = $"Редактирование: {record.Name}";

            Path = record.UncPath;
            Name = record.Name;
            Description = record.Description;
            IsFolder = record.IsFolder;
            TypeText = record.IsFolder ? "Папка" : "Файл";
            _createdAt = record.CreatedAt;
            CreatedAtText = record.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

            Tags.Clear();
            foreach (var tag in record.Tags)
            {
                Tags.Add(tag);
            }

            SharedEnabled = _store.SharedEnabled;
            TargetIndex = record.Source switch
            {
                DocumentSource.Shared => 1,
                DocumentSource.Both => 2,
                _ => 0
            };

            ClearMessages();
            await ReloadTagsAsync();
        }

        partial void OnPathChanged(string value)
        {
            if (!IsEditing)
            {
                Name = _paths.GetName(value);
            }

            _ = UpdatePathInfoAsync();
        }

        /// <summary>Проверяет доступность пути (в фоне) и определяет тип «файл/папка».</summary>
        public async Task UpdatePathInfoAsync()
        {
            var value = Path;

            if (string.IsNullOrWhiteSpace(value))
            {
                HasPathWarning = false;
                PathWarning = string.Empty;
                return;
            }

            var exists = await Task.Run(() => _paths.Exists(value));
            var isDirectory = exists && await Task.Run(() => _paths.IsDirectory(value));

            if (!string.Equals(value, Path, StringComparison.Ordinal))
            {
                return;
            }

            IsFolder = isDirectory;
            TypeText = isDirectory ? "Папка" : "Файл";

            if (!exists)
            {
                HasPathWarning = true;
                PathWarning = "Путь недоступен: проверьте доступ к шаре или расположение файла. Сохранить всё равно можно.";
            }
            else
            {
                HasPathWarning = false;
                PathWarning = string.Empty;
            }
        }

        /// <summary>Автодополнение тегов (нечёткое, с текущим порогом N).</summary>
        public IReadOnlyList<string> SuggestTags(string query)
        {
            return _search.Suggest(AllTags, query, _settings.Current.LevenshteinDistance, 8);
        }

        public async Task ReloadTagsAsync()
        {
            var tags = await Task.Run(() => _store.LoadAllTags());

            AllTags.Clear();
            foreach (var tag in tags)
            {
                AllTags.Add(tag);
            }
        }

        /// <summary>Проверка данных формы. Сообщение об ошибке выводится на странице.</summary>
        public bool Validate(out string message)
        {
            if (string.IsNullOrWhiteSpace(Path))
            {
                message = "Укажите путь к файлу или папке (или перетащите его в поле).";
                return false;
            }

            if (!_paths.IsAbsolutePath(Path))
            {
                message = "Путь должен быть абсолютным: \\\\server\\share\\... или C:\\...";
                return false;
            }

            if (string.IsNullOrWhiteSpace(Name))
            {
                message = "Укажите наименование файла.";
                return false;
            }

            if (TargetSource is DocumentSource.Shared or DocumentSource.Both && !_store.SharedEnabled)
            {
                message = "Общая база не настроена. Укажите UNC-путь на странице настроек.";
                return false;
            }

            message = string.Empty;
            return true;
        }

        /// <summary>Находит запись с таким же путём (для предупреждения о дубликате).</summary>
        public async Task<DocumentRecord?> FindDuplicateAsync()
        {
            var path = Path;
            if (string.IsNullOrWhiteSpace(path)) return null;

            var found = await Task.Run(() => _store.FindByPath(path));
            if (found == null) return null;

            // Новая запись: любое совпадение пути — дубликат.
            if (_editing == null) return found;

            var isSameRecord =
                (found.LocalId != null && found.LocalId == _editing.LocalId) ||
                (found.SharedId != null && found.SharedId == _editing.SharedId) ||
                found.Id == _editing.Id;

            return isSameRecord ? null : found;
        }

        /// <summary>Сохраняет запись в выбранные базы.</summary>
        public async Task<(bool Ok, string? Error)> SaveAsync()
        {
            var record = BuildRecord();

            try
            {
                await Task.Run(() => _store.Save(record, TargetSource));

                _editing = record;
                IsEditing = true;
                HeaderText = $"Редактирование: {record.Name}";
                StatusMessage = $"Запись сохранена ({TargetSource switch
                {
                    DocumentSource.Shared => "общая база",
                    DocumentSource.Both => "обе базы",
                    _ => "локальная база"
                }}).";
                HasStatusError = false;

                return (true, null);
            }
            catch (Exception ex)
            {
                _log.Error($"Не удалось сохранить запись {record.UncPath}", ex);
                StatusMessage = ex.Message;
                HasStatusError = true;
                return (false, ex.Message);
            }
        }

        private DocumentRecord BuildRecord()
        {
            var record = _editing?.Clone() ?? new DocumentRecord();

            record.Name = Name.Trim();
            record.UncPath = _paths.Normalize(Path);
            record.PathKey = _paths.MakeKey(record.UncPath);
            record.Description = (Description ?? string.Empty).Trim();
            record.IsFolder = IsFolder;
            record.CreatedAt = _createdAt;
            record.Tags = Tags.ToList();
            record.SortTags();

            return record;
        }

        private void ClearMessages()
        {
            StatusMessage = string.Empty;
            HasStatusError = false;
            HasPathWarning = false;
            PathWarning = string.Empty;
        }
    }
}
