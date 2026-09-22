using System;
using System.IO;
using System.Linq;
using System.Text;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>Нормализация и классификация значений: пути, ссылки, произвольный текст.</summary>
    public sealed class PathService : IPathService
    {
        public string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;

            var value = path.Trim().Trim('"').Trim().Replace('/', '\\');

            // сворачиваем повторные разделители, сохраняя ведущие "\\" у UNC-пути
            var prefixLength = value.StartsWith("\\\\", StringComparison.Ordinal) ? 2 : 0;
            var builder = new StringBuilder(value.Length);
            builder.Append(value, 0, prefixLength);

            var previousSeparator = false;
            for (var i = prefixLength; i < value.Length; i++)
            {
                var c = value[i];
                if (c == '\\')
                {
                    if (previousSeparator) continue;
                    previousSeparator = true;
                }
                else
                {
                    previousSeparator = false;
                }

                builder.Append(c);
            }

            var result = builder.ToString();
            if (result.Length > prefixLength + 1 &&
                result.EndsWith("\\", StringComparison.Ordinal) &&
                !result.EndsWith(":\\", StringComparison.Ordinal))
            {
                result = result.Substring(0, result.Length - 1);
            }

            return result;
        }

        public string MakeKey(string value)
        {
            return NormalizeTarget(value).ToUpperInvariant();
        }


        private static readonly string[] LinkSchemes = { "http://", "https://", "ftp://", "file://" };

        /// <summary>Нормализация значения: ссылки не меняются, пути приводятся к каноническому виду.</summary>
        public string NormalizeTarget(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;

            var trimmed = value.Trim().Trim('"').Trim();
            return IsLink(trimmed) ? trimmed : Normalize(trimmed);
        }

        /// <summary>Значение похоже на веб-ссылку или адрес сайта.</summary>
        public bool IsLink(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;

            var trimmed = value.Trim();

            if (trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return true;

            return LinkSchemes.Any(scheme => trimmed.StartsWith(scheme, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Вид значения: файл, папка, ссылка или произвольный текст.</summary>
        public TargetKind Classify(string value)
        {
            var candidate = NormalizeTarget(value);
            if (candidate.Length == 0) return TargetKind.Text;
            if (IsLink(candidate)) return TargetKind.Link;

            var isDirectory = DirectoryExists(candidate);
            var isFile = FileExists(candidate);

            if (IsAbsolutePath(candidate))
            {
                if (isDirectory) return TargetKind.Folder;
                if (isFile) return TargetKind.File;

                return Path.EndsInDirectorySeparator(candidate) ? TargetKind.Folder : TargetKind.File;
            }

            if (isDirectory) return TargetKind.Folder;
            if (isFile) return TargetKind.File;

            return TargetKind.Text;
        }

        /// <summary>Наименование по умолчанию: последний сегмент пути или хост и путь ссылки.</summary>
        public string GetSuggestedName(string value)
        {
            var candidate = NormalizeTarget(value);
            if (candidate.Length == 0) return string.Empty;
            if (!IsLink(candidate)) return GetName(candidate);

            var uriText = candidate.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + candidate : candidate;

            if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri)) return candidate;

            var path = uri.AbsolutePath.Trim('/');
            return path.Length == 0 ? uri.Host : uri.Host + "/" + path;
        }

        private static bool DirectoryExists(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                return Directory.Exists(path);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool FileExists(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                return File.Exists(path);
            }
            catch (Exception)
            {
                return false;
            }
        }
        public bool IsAbsolutePath(string path)
        {
            var value = Normalize(path);
            if (value.Length < 3) return false;

            if (value.StartsWith("\\\\", StringComparison.Ordinal)) return true;

            return char.IsLetter(value[0]) && value[1] == ':' && value[2] == '\\';
        }

        public string GetName(string path)
        {
            var value = Normalize(path);
            if (value.Length == 0) return string.Empty;

            var index = value.LastIndexOf('\\');
            return index >= 0 && index < value.Length - 1 ? value.Substring(index + 1) : value;
        }

        public bool Exists(string path)
        {
            var value = NormalizeTarget(path);
            if (value.Length == 0) return false;

            try
            {
                return DirectoryExists(value) || FileExists(value);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public bool IsDirectory(string path)
        {
            var value = NormalizeTarget(path);
            if (value.Length == 0) return false;

            try
            {
                return DirectoryExists(value);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}