using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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

            var tag = Normalize(rawTag);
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

        private static string Normalize(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return string.Empty;

            var value = tag.Trim().TrimStart('#').Trim();

            while (value.Contains("  ", StringComparison.Ordinal))
            {
                value = value.Replace("  ", " ", StringComparison.Ordinal);
            }

            return value;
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
            sender.ItemsSource = null;
            sender.IsSuggestionListOpen = false;
        }

        private void TagInput_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is string tag)
            {
                AddTag(tag);
                sender.Text = string.Empty;
            }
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
                sender.ItemsSource = null;
                return;
            }

            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;

            var suggestions = SuggestionProvider?.Invoke(text) ?? Array.Empty<string>();

            var list = suggestions
                .Where(s => !string.Equals(s, text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                .ToList();

            sender.ItemsSource = list;
            sender.IsSuggestionListOpen = list.Count > 0;
        }
    }
}