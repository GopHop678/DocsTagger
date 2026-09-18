using System;
using System.IO;
using System.Text;

namespace DocsTagger.Services
{
    /// <summary>Нормализация путей, в том числе UNC.</summary>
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

        public string MakeKey(string path)
        {
            return Normalize(path).ToUpperInvariant();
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
            var value = Normalize(path);
            if (value.Length == 0) return false;

            try
            {
                return Directory.Exists(value) || File.Exists(value);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public bool IsDirectory(string path)
        {
            var value = Normalize(path);
            if (value.Length == 0) return false;

            try
            {
                return Directory.Exists(value);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}