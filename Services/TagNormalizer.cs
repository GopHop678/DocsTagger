using System;
using System.Text;

namespace DocsTagger.Services
{
    /// <summary>
    /// Единые правила нормализации тегов: нижний регистр, пробелы заменяются на «_».
    /// Применяется и в интерфейсе, и перед записью в базу.
    /// </summary>
    public static class TagNormalizer
    {
        public const int MaxLength = 64;

        public static string Normalize(string? rawTag)
        {
            if (string.IsNullOrWhiteSpace(rawTag)) return string.Empty;

            var source = rawTag.Trim().Trim('"', '\'', '#', ',').Trim();
            if (source.Length == 0) return string.Empty;

            var builder = new StringBuilder(source.Length);
            var previousUnderscore = false;

            foreach (var c in source)
            {
                if (c is '#' or ',' or ';') continue;

                if (char.IsWhiteSpace(c))
                {
                    if (!previousUnderscore)
                    {
                        builder.Append('_');
                        previousUnderscore = true;
                    }

                    continue;
                }

                var ch = char.ToLowerInvariant(c);

                if (ch == '_')
                {
                    if (previousUnderscore) continue;
                    previousUnderscore = true;
                }
                else
                {
                    previousUnderscore = false;
                }

                builder.Append(ch);
            }

            var result = builder.ToString().Trim('_');

            if (result.Length > MaxLength)
            {
                result = result.Substring(0, MaxLength).Trim('_');
            }

            return result;
        }

        /// <summary>Разбивает строку на отдельные теги по запятой и точке с запятой.</summary>
        public static string[] Split(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();

            return text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}