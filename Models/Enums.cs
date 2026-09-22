namespace DocsTagger.Models
{
    /// <summary>Где хранится запись.</summary>
    public enum DocumentSource
    {
        /// <summary>Пользовательская база в %LOCALAPPDATA%.</summary>
        Local,

        /// <summary>Общая база на шаре.</summary>
        Shared,

        /// <summary>Запись есть в обеих базах (только для отображения объединённого списка).</summary>
        Both
    }

    /// <summary>Режим сопоставления строки поиска.</summary>
    public enum SearchMode
    {
        /// <summary>Нечёткий поиск по расстоянию Левенштейна.</summary>
        Fuzzy,

        /// <summary>Точное вхождение подстроки (без опечаток).</summary>
        Exact
    }

    /// <summary>Что хранит запись: файл, папка, веб-ссылка или произвольный текст.</summary>
    public enum TargetKind
    {
        File,
        Folder,
        Link,
        Text
    }
}