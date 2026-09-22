using System;
using System.Collections.Generic;
using System.Linq;
using DocsTagger.Models;
using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    /// <summary>Проверки доступа к одной базе SQLite: схема, запись, теги, журнал аудита.</summary>
    public sealed class SqliteRepositoryTests : IDisposable
    {
        private readonly FakeAppPaths _paths = new();
        private readonly FakeLog _log = new();
        private readonly FakeUserContext _user = new();

        private SqliteDocumentRepository CreateRepository() =>
            new(_paths.DatabasePath, DocumentSource.Local, _log, _user, new PathService());

        private static DocumentRecord NewRecord(string name, string path, params string[] tags)
        {
            var record = new DocumentRecord
            {
                Name = name,
                UncPath = path,
                PathKey = path.ToUpperInvariant(),
                Description = "тестовое описание"
            };

            record.Tags.AddRange(tags);
            return record;
        }

        [Fact]
        public void Initialize_IsIdempotent_AndCreatesDatabaseFile()
        {
            var repository = CreateRepository();

            repository.Initialize();
            repository.Initialize();

            Assert.True(System.IO.File.Exists(_paths.DatabasePath));
            Assert.True(repository.TryCheckAvailability(out var error));
            Assert.Null(error);
        }

        [Fact]
        public void Upsert_And_GetAll_RoundTripsRecordWithSortedTags()
        {
            var repository = CreateRepository();
            var record = NewRecord("Отчёт 2026.docx", @"C:\Docs\Отчёт 2026.docx", "проекты", "важно", "отчёты");

            repository.Upsert(record, true);

            var loaded = Assert.Single(repository.GetAll());
            Assert.Equal("Отчёт 2026.docx", loaded.Name);
            Assert.Equal("тестовое описание", loaded.Description);
            Assert.Equal(new[] { "важно", "отчёты", "проекты" }, loaded.Tags.ToArray());
            Assert.Equal(DocumentSource.Local, loaded.Source);
            Assert.Equal("TEST\\user", loaded.CreatedBy);
        }

        [Fact]
        public void Upsert_Update_KeepsCreatedAtAndWritesUpdateAudit()
        {
            var repository = CreateRepository();
            var record = NewRecord("Договор.pdf", @"C:\Docs\Договор.pdf", "юристы");
            record.CreatedAt = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
            repository.Upsert(record, true);

            var loaded = Assert.Single(repository.GetAll());
            loaded.Description = "изменённое описание";
            loaded.Tags.Add("важное");
            repository.Upsert(loaded, false);

            var updated = Assert.Single(repository.GetAll());
            Assert.Equal(new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero), updated.CreatedAt);
            Assert.Equal("изменённое описание", updated.Description);
            Assert.Contains("важное", updated.Tags);

            var audit = repository.GetAudit(10);
            Assert.Contains(audit, e => e.Action == AuditEntry.ActionCreate);
            var update = Assert.Single(audit.Where(e => e.Action == AuditEntry.ActionUpdate));
            Assert.Contains("описание", update.DetailsJson);
            Assert.Equal("TEST\\user", update.UserName);
            Assert.Equal(DocumentSource.Local, update.Source);
        }

        [Fact]
        public void Delete_RemovesRecordAndWritesAuditEntry()
        {
            var repository = CreateRepository();
            var record = NewRecord("Смета.xlsx", @"C:\Docs\Смета.xlsx", "финансы");
            repository.Upsert(record, true);

            var loaded = Assert.Single(repository.GetAll());
            repository.Delete(loaded);

            Assert.Empty(repository.GetAll());
            var audit = repository.GetAudit(10);
            Assert.Contains(audit, e => e.Action == AuditEntry.ActionDelete);
        }

        [Fact]
        public void Upsert_DuplicatePath_Throws()
        {
            var repository = CreateRepository();
            repository.Upsert(NewRecord("Первый.docx", @"C:\Docs\Первый.docx"), true);

            var duplicate = NewRecord("Второй.docx", @"C:\Docs\Первый.docx", "дубль");

            var exception = Assert.Throws<InvalidOperationException>(() => repository.Upsert(duplicate, true));
            Assert.Contains("уже есть запись", exception.Message);
        }

        [Fact]
        public void GetAllTagNames_ReturnsDistinctTagsAlphabetically()
        {
            var repository = CreateRepository();
            repository.Upsert(NewRecord("A.docx", @"C:\Docs\A.docx", "бета", "альфа"), true);
            repository.Upsert(NewRecord("B.docx", @"C:\Docs\B.docx", "Альфа"), true);

            var tags = repository.GetAllTagNames();

            Assert.Equal(new[] { "альфа", "бета" }, tags.ToArray());
        }

        [Fact]
        public void FindByPathKey_IsCaseInsensitive()
        {
            var repository = CreateRepository();
            repository.Upsert(NewRecord("Отчёт.docx", @"C:\Docs\Отчёт.docx", "отчёты"), true);

            var found = repository.FindByPathKey(@"C:\DOCS\ОТЧЁТ.DOCX");

            Assert.NotNull(found);
            Assert.Equal("Отчёт.docx", found!.Name);
            Assert.Equal(new[] { "отчёты" }, found.Tags.ToArray());
        }

        public void Dispose() => _paths.Dispose();
    }
}