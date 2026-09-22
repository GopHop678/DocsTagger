using System;
using System.IO;
using System.Linq;
using DocsTagger.Models;
using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    /// <summary>Проверки объединения пользовательской и общей баз (чтение merged, запись по выбору).</summary>
    public sealed class DocumentStoreTests : IDisposable
    {
        private readonly FakeAppPaths _paths = new();
        private readonly FakeLog _log = new();
        private readonly FakeUserContext _user = new();
        private readonly FakeSettingsService _settings = new();
        private readonly PathService _pathService = new();
        private readonly string _sharedDatabasePath;

        public DocumentStoreTests()
        {
            var sharedDirectory = Path.Combine(_paths.DataDirectory, "shared");
            Directory.CreateDirectory(sharedDirectory);
            _sharedDatabasePath = Path.Combine(sharedDirectory, "docs.db");

            _settings.Current.UseSharedDatabase = true;
            _settings.Current.SharedDatabasePath = _sharedDatabasePath;
        }

        private DocumentStore CreateStore() => new(_settings, _pathService, _log, _user, _paths);

        private static DocumentRecord NewRecord(string name, string path, params string[] tags)
        {
            var record = new DocumentRecord
            {
                Name = name,
                UncPath = path,
                PathKey = path.ToUpperInvariant()
            };

            record.Tags.AddRange(tags);
            return record;
        }

        [Fact]
        public void Save_LocalOnly_KeepsRecordInUserDatabase()
        {
            var store = CreateStore();

            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), DocumentSource.Local);

            var snapshot = store.Load();
            var record = Assert.Single(snapshot.Records);
            Assert.Equal(DocumentSource.Local, record.Source);
            Assert.Equal(0, CountSharedRecords());
        }

        [Fact]
        public void Save_BothBases_MergesIntoOneRowWithBothIds()
        {
            var store = CreateStore();

            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), DocumentSource.Both);

            var snapshot = store.Load();
            var record = Assert.Single(snapshot.Records);
            Assert.Equal(DocumentSource.Both, record.Source);
            Assert.False(string.IsNullOrEmpty(record.LocalId));
            Assert.False(string.IsNullOrEmpty(record.SharedId));
            Assert.True(snapshot.SharedAvailable);
            Assert.Equal(1, CountSharedRecords());
        }

        [Fact]
        public void Save_SharedOnly_MarksRecordAsShared()
        {
            var store = CreateStore();

            store.Save(NewRecord("Смета.xlsx", @"C:\Docs\Смета.xlsx", "финансы"), DocumentSource.Shared);

            var record = Assert.Single(store.Load().Records);
            Assert.Equal(DocumentSource.Shared, record.Source);
            Assert.Null(record.LocalId);
            Assert.NotNull(record.SharedId);
        }

        [Fact]
        public void Load_MergesTagsFromBothBases()
        {
            var store = CreateStore();

            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), DocumentSource.Local);
            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "важное"), DocumentSource.Shared);

            var record = Assert.Single(store.Load().Records);
            Assert.Equal(DocumentSource.Both, record.Source);
            Assert.Equal(new[] { "важное", "отчёты" }, record.Tags.ToArray());
        }

        [Fact]
        public void Delete_FromBothBases_RemovesRecordEverywhere()
        {
            var store = CreateStore();
            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), DocumentSource.Both);

            var record = Assert.Single(store.Load().Records);
            store.Delete(record, DocumentSource.Both);

            Assert.Empty(store.Load().Records);
            Assert.Equal(0, CountSharedRecords());
        }

        private int CountSharedRecords()
        {
            var repository = new SqliteDocumentRepository(_sharedDatabasePath, DocumentSource.Shared, _log, _user, _pathService);
            return repository.GetAll().Count;
        }

        [Fact]
        public void FindByPath_FindsRecordInAnyDatabase()
        {
            var store = CreateStore();
            store.Save(NewRecord("Договор.pdf", @"C:\Docs\Договор.pdf", "юристы"), DocumentSource.Shared);

            var found = store.FindByPath(@"C:\DOCS\ДОГОВОР.PDF");

            Assert.NotNull(found);
            Assert.Equal(DocumentSource.Shared, found!.Source);
            Assert.Null(store.FindByPath(@"C:\Docs\НетТакого.pdf"));
        }

        [Fact]
        public void LoadAllTags_UnionsTagsFromBothBases()
        {
            var store = CreateStore();
            store.Save(NewRecord("A.docx", @"C:\Docs\A.docx", "альфа"), DocumentSource.Local);
            store.Save(NewRecord("B.docx", @"C:\Docs\B.docx", "бета"), DocumentSource.Shared);

            var tags = store.LoadAllTags();

            Assert.Equal(new[] { "альфа", "бета" }, tags.ToArray());
        }

        [Fact]
        public void CheckSharedAvailability_CreatesDatabaseAndReportsInvalidPaths()
        {
            var store = CreateStore();

            Assert.True(store.CheckSharedAvailability(_sharedDatabasePath, out var error));
            Assert.Null(error);
            Assert.True(File.Exists(_sharedDatabasePath));

            Assert.False(store.CheckSharedAvailability("неверный путь", out var invalidError));
            Assert.NotNull(invalidError);
        }

        [Fact]
        public void Load_WithoutSharedDatabase_ReportsItAsDisabled()
        {
            _settings.Current.UseSharedDatabase = false;
            var store = CreateStore();

            var snapshot = store.Load();

            Assert.False(snapshot.SharedEnabled);
            Assert.False(snapshot.SharedAvailable);
        }

        [Fact]
        public void Load_WhenSharedDatabaseUnavailable_KeepsWorkingLocally()
        {
            _settings.Current.SharedDatabasePath = @"\\nonexistent-server-xyz\share\docs.db";
            var store = CreateStore();
            store.Save(NewRecord("Локальный.docx", @"C:\Docs\Локальный.docx"), DocumentSource.Local);

            var snapshot = store.Load();

            Assert.Single(snapshot.Records);
            Assert.False(snapshot.SharedAvailable);
            Assert.False(string.IsNullOrWhiteSpace(snapshot.SharedError));
        }

        public void Dispose() => _paths.Dispose();
    }
}