using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DocsTagger.Models;
using DocsTagger.Services;
using DocsTagger.ViewModels;
using Xunit;

namespace DocsTagger.Tests
{
    /// <summary>
    /// Проверки страницы журнала: загрузка записей, фильтр по действию (в памяти)
    /// и применение источника/лимита при перечитке из баз.
    /// </summary>
    public sealed class AuditLogViewModelTests : IDisposable
    {
        private readonly FakeAppPaths _paths = new();
        private readonly FakeLog _log = new();
        private readonly FakeUserContext _user = new();
        private readonly FakeSettingsService _settings = new();
        private readonly PathService _pathService = new();
        private readonly string _sharedDatabasePath;

        public AuditLogViewModelTests()
        {
            var sharedDirectory = Path.Combine(_paths.DataDirectory, "shared");
            Directory.CreateDirectory(sharedDirectory);
            _sharedDatabasePath = Path.Combine(sharedDirectory, "docs.db");

            _settings.Current.UseSharedDatabase = true;
            _settings.Current.SharedDatabasePath = _sharedDatabasePath;
        }

        public void Dispose() => _paths.Dispose();

        private DocumentStore CreateStore() => new(_settings, _pathService, _log, _user, _paths);

        private AuditLogViewModel CreateViewModel(DocumentStore store) => new(store, _settings, _log);

        private static DocumentRecord NewRecord(string name, string path)
        {
            var record = new DocumentRecord
            {
                Name = name,
                UncPath = path,
                PathKey = path.ToUpperInvariant()
            };

            record.Tags.Add("теги");
            return record;
        }

        [Fact]
        public async Task LoadAsync_ReturnsAllAuditEntries()
        {
            var store = CreateStore();
            store.Save(NewRecord("A.docx", @"C:\Docs\A.docx"), DocumentSource.Local);
            store.Save(NewRecord("B.docx", @"C:\Docs\B.docx"), DocumentSource.Local);

            var viewModel = CreateViewModel(store);
            await viewModel.LoadAsync();

            Assert.Equal(2, viewModel.Items.Count);
            Assert.All(viewModel.Items, entry => Assert.Equal(AuditEntry.ActionCreate, entry.Action));
            Assert.False(viewModel.IsBusy);
        }

        [Fact]
        public async Task ApplyFilter_ByAction_FiltersLoadedRows()
        {
            var store = CreateStore();
            store.Save(NewRecord("A.docx", @"C:\Docs\A.docx"), DocumentSource.Local);
            store.Save(NewRecord("B.docx", @"C:\Docs\B.docx"), DocumentSource.Local);

            var saved = store.Load().Records.First(r => r.Name == "B.docx");
            store.Delete(saved, DocumentSource.Local);

            var viewModel = CreateViewModel(store);
            await viewModel.LoadAsync();
            Assert.Equal(3, viewModel.Items.Count);

            // Действие — фильтрация уже загруженного списка, без обращения к базам.
            viewModel.ActionIndex = 1; // «Создание»
            viewModel.ApplyFilter();
            Assert.Equal(2, viewModel.Items.Count);
            Assert.All(viewModel.Items, entry => Assert.Equal("Создание", entry.ActionDisplay));

            viewModel.ActionIndex = 3; // «Удаление»
            viewModel.ApplyFilter();
            var deleted = Assert.Single(viewModel.Items);
            Assert.Equal("Удаление", deleted.ActionDisplay);

            viewModel.ActionIndex = 0; // «Все действия»
            viewModel.ApplyFilter();
            Assert.Equal(3, viewModel.Items.Count);
        }

        [Fact]
        public async Task SourceIndex_ReloadsFromSelectedDatabase()
        {
            var store = CreateStore();
            store.Save(NewRecord("Local.docx", @"C:\Docs\Local.docx"), DocumentSource.Local);
            store.Save(NewRecord(@"\\server\share\Shared.docx", @"\\server\share\Shared.docx"), DocumentSource.Shared);

            var viewModel = CreateViewModel(store);
            await viewModel.LoadAsync();
            Assert.Equal(2, viewModel.Items.Count);

            // Смена источника требует перечитки (это делает страница вызовом LoadAsync).
            viewModel.SourceIndex = 1; // «Локальная»
            await viewModel.LoadAsync();

            var localOnly = Assert.Single(viewModel.Items);
            Assert.Equal("Локальная", localOnly.SourceDisplay);

            viewModel.SourceIndex = 2; // «Общая»
            await viewModel.LoadAsync();

            var sharedOnly = Assert.Single(viewModel.Items);
            Assert.Equal("Общая", sharedOnly.SourceDisplay);
        }

        [Fact]
        public async Task Limit_IsAppliedOnReload()
        {
            var store = CreateStore();
            store.Save(NewRecord("A.docx", @"C:\Docs\A.docx"), DocumentSource.Local);
            store.Save(NewRecord("B.docx", @"C:\Docs\B.docx"), DocumentSource.Local);
            store.Save(NewRecord("C.docx", @"C:\Docs\C.docx"), DocumentSource.Local);

            var viewModel = CreateViewModel(store);

            viewModel.Limit = 1;
            await viewModel.LoadAsync();
            Assert.Single(viewModel.Items);

            viewModel.Limit = 2;
            await viewModel.LoadAsync();
            Assert.Equal(2, viewModel.Items.Count);
        }
    }
}