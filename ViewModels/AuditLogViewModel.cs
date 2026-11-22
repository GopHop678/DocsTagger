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
    /// <summary>Страница журнала аудита: загрузка и фильтрация изменений.</summary>
    public sealed partial class AuditLogViewModel : ObservableObject
    {
        private readonly DocumentStore _store;
        private readonly ISettingsService _settings;
        private readonly ILog _log;

        private List<AuditEntry> _all = new();

        public AuditLogViewModel(DocumentStore store, ISettingsService settings, ILog log)
        {
            _store = store;
            _settings = settings;
            _log = log;
            Limit = settings.Current.AuditPageSize;
        }

        public ObservableCollection<AuditEntry> Items { get; } = new();

        public IReadOnlyList<string> ActionOptions { get; } = new[]
        {
            "Все действия", "Создание", "Изменение", "Удаление", "Открытие", "Настройки"
        };

        public IReadOnlyList<string> SourceOptions { get; } = new[]
        {
            "Обе базы", "Локальная", "Общая"
        };

        [ObservableProperty]
        private int _actionIndex;

        [ObservableProperty]
        private int _sourceIndex;

        [ObservableProperty]
        private int _limit = 500;

        [ObservableProperty]
        private string _statusText = "Загрузка…";

        [ObservableProperty]
        private bool _isBusy;

        /// <summary>
        /// Перечитывает журнал из выбранных баз (с учётом <see cref="SourceIndex"/>) и лимита <see cref="Limit"/>.
        /// По завершении применяет фильтр по действию, поэтому выбор действия сохраняется после перечитки.
        /// </summary>
        public async Task LoadAsync()
        {
            IsBusy = true;

            try
            {
                var source = SourceIndex switch
                {
                    1 => DocumentSource.Local,
                    2 => DocumentSource.Shared,
                    _ => DocumentSource.Both
                };

                var entries = await Task.Run(() => _store.LoadAudit(source, Limit));
                _all = entries.ToList();
                ApplyFilter();
            }
            catch (Exception ex)
            {
                _log.Error("Не удалось загрузить журнал аудита", ex);
                StatusText = $"Ошибка загрузки журнала: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Фильтр по действию поверх уже загруженного списка (без обращения к базам).
        /// Источник и «Записей» применяются только при <see cref="LoadAsync"/>.
        /// </summary>
        public void ApplyFilter()
        {
            var actionFilter = ActionOptions.Count > ActionIndex && ActionIndex > 0
                ? ActionOptions[ActionIndex]
                : null;

            var filtered = actionFilter == null
                ? _all
                : _all.Where(e => string.Equals(e.ActionDisplay, actionFilter, StringComparison.CurrentCultureIgnoreCase)).ToList();

            Items.Clear();
            foreach (var entry in filtered)
            {
                Items.Add(entry);
            }

            StatusText = $"Записей в журнале: {Items.Count} (загружено {_all.Count})";
        }
    }
}
