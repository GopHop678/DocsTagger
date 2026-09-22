using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DocsTagger.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace DocsTagger.Controls
{
    /// <summary>
    /// Редактор тегов: чипы с удалением, добавление по Enter и через запятую,
    /// автодополнение (в том числе нечёткое) через внешний провайдер подсказок.
    /// </summary>
    public sealed partial class TagEditor : UserControl
    {
        public TagEditor()
        {
            InitializeComponent();

            // Клик по текстовому полю открывает список подсказок (в том числе когда поле уже в фокусе).
            TagInput.AddHandler(PointerPressedEvent, new PointerEventHandler(TagInput_PointerPressed), true);
        }

        /// <summary>Провайдер подсказок: строка запроса → список тегов.</summary>
        public Func<string, IReadOnlyList<string>>? SuggestionProvider { get; set; }

        public static readonly DependencyProperty TagsSourceProperty = DependencyProperty.Register(
            nameof(TagsSource),
            typeof(ObservableCollection<string>),
            typeof(TagEditor),
            new PropertyMetadata(null));

        /// <summary>Коллекция тегов записи (изменяется «на месте»).</summary>
        public ObservableCollection<string>? TagsSource
        {
            get => (ObservableCollection<string>?)GetValue(TagsSourceProperty);
            set => SetValue(TagsSourceProperty, value);
        }

        /// <summary>Добавляет теги из строки (разделители: запятая, точка с запятой).</summary>
        public void AddTagsFromText(string? text)
        {
            if (TagsSource == null || string.IsNullOrWhiteSpace(text)) return;

            foreach (var part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                AddTag(part);
            }
        }

        public void AddTag(string? rawTag)
        {
            if (TagsSource == null) return;

            var tag = TagNormalizer.Normalize(rawTag ?? string.Empty);
            if (tag.Length == 0) return;

            if (TagsSource.Any(t => string.Equals(t.Trim(), tag, StringComparison.CurrentCultureIgnoreCase)))
            {
                return;
            }

            TagsSource.Add(tag);
            SortTags();
        }

        private void SortTags()
        {
            if (TagsSource == null || TagsSource.Count < 2) return;

            var sorted = TagsSource.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();

            for (var i = 0; i < sorted.Count; i++)
            {
                if (!string.Equals(TagsSource[i], sorted[i], StringComparison.Ordinal))
                {
                    TagsSource.Move(TagsSource.IndexOf(sorted[i]), i);
                }
            }
        }


        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            AddTagsFromText(TagInput.Text);
            TagInput.Text = string.Empty;
            CloseSuggestions();
        }

        private void RemoveTag_Click(object sender, RoutedEventArgs e)
        {
            if (TagsSource == null) return;

            if ((sender as FrameworkElement)?.DataContext is string tag)
            {
                TagsSource.Remove(tag);
            }
        }

        private void TagInput_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            var text = string.IsNullOrWhiteSpace(args.QueryText) ? sender.Text : args.QueryText;

            AddTagsFromText(text);
            sender.Text = string.Empty;
            CloseSuggestions();
        }

        private void TagInput_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            // Выбор коммитится в QuerySubmitted, чтобы поле не подменяло текст до коммита.
        }

        private void TagInput_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.SuggestionChosen) return;

            var text = sender.Text ?? string.Empty;

            // Автоматическое добавление при вводе разделителя.
            if (text.EndsWith(",", StringComparison.Ordinal) || text.EndsWith(";", StringComparison.Ordinal))
            {
                AddTagsFromText(text);
                sender.Text = string.Empty;
                CloseSuggestions();
                return;
            }

            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;

            ShowSuggestions(text);
        }

        /// <summary>Открывает список подсказок для указанного запроса (пустой запрос — все известные теги).</summary>
        public void ShowSuggestions(string? query)
        {
            var text = query ?? string.Empty;
            var suggestions = SuggestionProvider?.Invoke(text) ?? Array.Empty<string>();

            var list = suggestions
                .Where(s => !string.Equals(s, text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                .ToList();

            TagInput.ItemsSource = list;
            TagInput.IsSuggestionListOpen = list.Count > 0;
        }

        /// <summary>Закрывает список подсказок, не трогая введённый текст.</summary>
        public void CloseSuggestions()
        {
            TagInput.IsSuggestionListOpen = false;
        }

        /// <summary>
        /// true, если элемент находится внутри этого контрола (клик по полю или чипу)
        /// либо внутри открытого выпадающего списка подсказок (его содержимое лежит в Popup
        /// вне дерева страницы, поэтому такие клики нельзя считать «мимо списка»).
        /// </summary>
        public bool ContainsElement(object? element)
        {
            if (element is not DependencyObject source) return false;

            return IsWithin(source, RootGrid) || IsWithinPopup(source);
        }

        private static bool IsWithinPopup(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is Popup) return true;

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        private static bool IsWithin(DependencyObject? source, DependencyObject ancestor)
        {
            while (source != null)
            {
                if (ReferenceEquals(source, ancestor)) return true;

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        private void TagInput_GotFocus(object sender, RoutedEventArgs e)
        {
            // Клик по полю открывает список подсказок (при пустом запросе — все известные теги).
            ShowSuggestions(TagInput.Text);
        }

        private void TagInput_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            ShowSuggestions(TagInput.Text);
        }

        private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Клик внутри редактора мимо поля ввода (по чипам, по пустому месту) закрывает список.
            if (IsWithin(e.OriginalSource as DependencyObject, TagInput)) return;

            CloseSuggestions();
        }
    }
}