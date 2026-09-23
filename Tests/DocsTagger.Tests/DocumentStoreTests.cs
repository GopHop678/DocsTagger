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

        [Fact]
        public void MergeIntoExisting_UpdatesFieldsAndUnionsTags()
        {
            var store = CreateStore();
            store.Save(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), DocumentSource.Local);

            var existing = store.FindByPath(@"C:\Docs\Отчёт.docx")!;
            var incoming = NewRecord("Годовой отчёт.docx", @"C:\Docs\Отчёт.docx", "важное", "ОТЧЁТЫ");
            incoming.Description = "Обновлённое описание";

            var merged = store.MergeIntoExisting(existing, incoming, DocumentSource.Local);

            Assert.Equal("Годовой отчёт.docx", merged.Name);
            Assert.Equal(new[] { "важное", "отчёты" }, merged.Tags.ToArray());

            var reloaded = Assert.Single(store.Load().Records);
            Assert.Equal("Годовой отчёт.docx", reloaded.Name);
            Assert.Equal("Обновлённое описание", reloaded.Description);
            Assert.Equal(new[] { "важное", "отчёты" }, reloaded.Tags.ToArray());
            Assert.Equal(DocumentSource.Local, reloaded.Source);
            Assert.Equal(0, CountSharedRecords());
        }

        [Fact]
        public void MergeIntoExisting_KeepsExistingIdentifiersAndCreationDate()
        {
            var store = CreateStore();
            store.Save(NewRecord("Смета.xlsx", @"C:\Docs\Смета.xlsx", "финансы"), DocumentSource.Local);

            var existing = store.FindByPath(@"C:\Docs\Смета.xlsx")!;
            var incoming = NewRecord("Смета 2026.xlsx", @"C:\Docs\Смета.xlsx", "план");
            incoming.CreatedAt = existing.CreatedAt.AddDays(5);

            var merged = store.MergeIntoExisting(existing, incoming, DocumentSource.Local);

            Assert.Equal(existing.Id, merged.Id);
            Assert.Equal(existing.Id, merged.LocalId);
            Assert.Equal(existing.CreatedAt, merged.CreatedAt);

            // Повторного INSERT нет: запись по этому пути в базе остаётся одна.
            Assert.Single(store.Load().Records);
        }

        [Fact]
        public void MergeIntoExisting_UpdatesOnlySelectedDatabase()
        {
            var store = CreateStore();
            store.Save(NewRecord("Договор.pdf", @"C:\Docs\Договор.pdf", "юристы"), DocumentSource.Both);

            var existing = store.FindByPath(@"C:\Docs\Договор.pdf")!;
            Assert.Equal(DocumentSource.Both, existing.Source);

            var merged = store.MergeIntoExisting(
                existing,
                NewRecord("Договор.pdf", @"C:\Docs\Договор.pdf", "срочно"),
                DocumentSource.Local);

            Assert.Equal(new[] { "срочно", "юристы" }, merged.Tags.ToArray());

            var key = _pathService.MakeKey(@"C:\Docs\Договор.pdf");
            var localRecord = store.Local.FindByPathKey(key)!;
            Assert.Equal(new[] { "срочно", "юристы" }, localRecord.Tags.ToArray());

            var shared = new SqliteDocumentRepository(_sharedDatabasePath, DocumentSource.Shared, _log, _user, _pathService);
            var sharedRecord = shared.FindByPathKey(key)!;
            Assert.Equal(new[] { "юристы" }, sharedRecord.Tags.ToArray());
        }

        [Fact]
        public void MergeIntoExisting_DoesNotDuplicateTagsOnRepeatedMerge()
        {
            var store = CreateStore();
            store.Save(NewRecord("План.docx", @"C:\Docs\План.docx", "планы"), DocumentSource.Local);

            var existing = store.FindByPath(@"C:\Docs\План.docx")!;
            var first = store.MergeIntoExisting(
                existing,
                NewRecord("План.docx", @"C:\Docs\План.docx", "Планы "),
                DocumentSource.Local);
            var second = store.MergeIntoExisting(
                first,
                NewRecord("План.docx", @"C:\Docs\План.docx", "важное"),
                DocumentSource.Local);

            Assert.Equal(new[] { "важное", "планы" }, second.Tags.ToArray());
            Assert.Single(store.Load().Records);
        }

        [Fact]
        public void MergeIntoExisting_WithoutIncomingTags_KeepsExistingTags()
        {
            var store = CreateStore();
            store.Save(NewRecord("Заметка о сотруднике", "Иванов Иван Иванович", "люди"), DocumentSource.Local);

            var existing = store.FindByPath("Иванов Иван Иванович")!;
            var merged = store.MergeIntoExisting(
                existing,
                NewRecord("Иванов И. И.", "Иванов Иван Иванович"),
                DocumentSource.Local);

            Assert.Equal(new[] { "люди" }, merged.Tags.ToArray());
            Assert.Equal("Иванов И. И.", merged.Name);
        }

        public void Dispose() => _paths.Dispose();
    }
}