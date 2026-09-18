using System;
using Microsoft.UI.Xaml.Data;

namespace DocsTagger.Infrastructure
{
    /// <summary>Значок «папка»/«файл» (Segoe MDL2 Assets) для таблицы документов.</summary>
    public sealed class FolderGlyphConverter : IValueConverter
    {
        private const string FolderGlyph = "\uE8B7";
        private const string FileGlyph = "\uE7C3";

        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return value is bool isFolder && isFolder ? FolderGlyph : FileGlyph;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotSupportedException();
        }
    }
}
