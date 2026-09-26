using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace DocsTagger.Infrastructure
{
    /// <summary>
    /// Layout для <see cref="ItemsRepeater"/>: элементы выкладываются в строку и переносятся
    /// на следующую, когда заканчивается доступная ширина (например, чипы тегов в форме).
    /// В отличие от <see cref="StackLayout"/> не уводит элементы за правый край,
    /// а в отличие от <see cref="UniformGridLayout"/> не выравнивает их по общему размеру.
    /// </summary>
    public sealed class WrapLayout : NonVirtualizingLayout
    {
        /// <summary>Отступ между элементами по горизонтали.</summary>
        public double HorizontalSpacing { get; set; } = 6;

        /// <summary>Отступ между строками.</summary>
        public double VerticalSpacing { get; set; } = 6;

        protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
        {
            var children = context.Children;

            if (children == null || children.Count == 0)
            {
                return new Size(0, 0);
            }

            var maxWidth = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : Math.Max(0, availableSize.Width);

            var rowWidth = 0.0;
            var rowHeight = 0.0;
            var totalWidth = 0.0;
            var totalHeight = 0.0;

            foreach (var child in children)
            {
                // Дочерние элементы измеряются без ограничения по ширине: иначе длинный чип
                // «сплющился» бы вместо переноса на новую строку.
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var size = child.DesiredSize;

                // Перенос на новую строку: место закончилось, но элемент уже не первый в строке.
                if (rowWidth > 0 && rowWidth + HorizontalSpacing + size.Width > maxWidth)
                {
                    totalWidth = Math.Max(totalWidth, rowWidth);
                    totalHeight += rowHeight + VerticalSpacing;
                    rowWidth = 0;
                    rowHeight = 0;
                }

                rowWidth += rowWidth > 0 ? HorizontalSpacing + size.Width : size.Width;
                rowHeight = Math.Max(rowHeight, size.Height);
            }

            totalWidth = Math.Max(totalWidth, rowWidth);
            totalHeight += rowHeight;

            return new Size(Math.Min(totalWidth, maxWidth), totalHeight);
        }

        protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
        {
            var children = context.Children;

            if (children == null || children.Count == 0)
            {
                return finalSize;
            }

            var x = 0.0;
            var y = 0.0;
            var rowHeight = 0.0;

            foreach (var child in children)
            {
                var size = child.DesiredSize;

                if (x > 0 && x + HorizontalSpacing + size.Width > finalSize.Width)
                {
                    x = 0;
                    y += rowHeight + VerticalSpacing;
                    rowHeight = 0;
                }

                x += x > 0 ? HorizontalSpacing : 0;
                child.Arrange(new Rect(x, y, size.Width, size.Height));
                x += size.Width;
                rowHeight = Math.Max(rowHeight, size.Height);
            }

            return finalSize;
        }
    }
}
