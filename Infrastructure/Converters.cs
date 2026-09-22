using System;
using DocsTagger.Models;
using Microsoft.UI.Xaml.Data;

namespace DocsTagger.Infrastructure
{
    /// <summary>Значок вида значения: файл, папка, ссылка или текст.</summary>
    public sealed class TargetKindGlyphConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            var kind = value is TargetKind k ? k : TargetKind.File;

            switch (kind)
            {
                case TargetKind.Folder: return "\uE8B7";
                case TargetKind.Link: return "\uE774";
                case TargetKind.Text: return "\uE70B";
                default: return "\uE7C3";
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotSupportedException();
        }
    }
}