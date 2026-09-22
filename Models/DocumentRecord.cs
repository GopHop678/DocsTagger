using System;
using System.Collections.Generic;
using System.Linq;
using DocsTagger.Services;

namespace DocsTagger.Models
{
    /// <summary>
    /// Запись о документе (или папке): связка «путь + описание + теги + дата создания».
    /// </summary>
    public sealed class DocumentRecord
    {
        /// <summary>Идентификатор «основной» записи (в общей базе, если она есть).</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>Идентификатор записи в пользовательской базе (если запись там есть).</summary>
        public string? LocalId { get; set; }

        /// <summary>Идентификатор записи в общей базе (если запись там есть).</summary>
        public string? SharedId { get; set; }

        /// <summary>Наименование файла или папки.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Путь (UNC или локальный), как его ввёл пользователь.</summary>
        public string UncPath { get; set; } = string.Empty;

        /// <summary>Нормализованный путь для сопоставления (верхний регистр, без хвостового '\').</summary>
        public string PathKey { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public bool IsFolder { get; set; }

        /// <summary>Что хранит запись: файл, папка, ссылка или произвольный текст.</summary>
        public TargetKind Kind { get; set; } = TargetKind.File;

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

        public string CreatedBy { get; set; } = string.Empty;

        public string UpdatedBy { get; set; } = string.Empty;

        /// <summary>Теги, отсортированные по алфавиту (без учёта регистра).</summary>
        public List<string> Tags { get; set; } = new List<string>();

        /// <summary>Где хранится запись (для объединённого списка может быть Both).</summary>
        public DocumentSource Source { get; set; } = DocumentSource.Local;

        public string TagsDisplay => Tags.Count == 0 ? "—" : string.Join(", ", Tags);

        public string SourceDisplay => Source switch
        {
            DocumentSource.Shared => "Общая",
            DocumentSource.Both => "Локальная + Общая",
            _ => "Локальная"
        };

        public string KindDisplay => Kind switch
        {
            TargetKind.Folder => "Папка",
            TargetKind.Link => "Ссылка",
            TargetKind.Text => "Текст",
            _ => "Файл"
        };

        public string CreatedAtDisplay => CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

        public string UpdatedAtDisplay => UpdatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

        /// <summary>Нормализация (нижний регистр, пробелы вместо «_») и сортировка тегов по алфавиту.</summary>
        public void SortTags()
        {
            Tags = Tags.Select(TagNormalizer.Normalize)
                       .Where(t => t.Length > 0)
                       .Distinct(StringComparer.Ordinal)
                       .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)
                       .ToList();
        }

        public DocumentRecord Clone()
        {
            return new DocumentRecord
            {
                Id = Id,
                LocalId = LocalId,
                SharedId = SharedId,
                Name = Name,
                UncPath = UncPath,
                PathKey = PathKey,
                Description = Description,
                IsFolder = IsFolder,
                Kind = Kind,
                CreatedAt = CreatedAt,
                UpdatedAt = UpdatedAt,
                CreatedBy = CreatedBy,
                UpdatedBy = UpdatedBy,
                Tags = new List<string>(Tags),
                Source = Source
            };
        }
    }
}
