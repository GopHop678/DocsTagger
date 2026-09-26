using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DocsTagger.Services;
using Microsoft.UI.Dispatching;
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

        /// <summary>Сторож очистки поля после добавления тега (см. ScheduleClearGuard).</summary>
        private DispatcherQueueTimer? _clearGuard;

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
            if (tag.Length == 0)
            {
                return;
            }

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
                    var from = TagsSource.IndexOf(sorted[i]);
                    if (from < 0) continue;

                    // Remove/Insert вместо Move: ItemsRepeater переиспользует элемент при Move,
                    // не перепривязывая его содержимое (чип показывал старый текст).
                    TagsSource.RemoveAt(from);
                    TagsSource.Insert(i, sorted[i]);
                }
            }
        }


        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            CommitInput(TagInput, TagInput.Text);
        }

        private void RemoveTag_Click(object sender, RoutedEventArgs e)
        {
            if (TagsSource == null || sender is not FrameworkElement element) return;

            // Тег передаётся через Tag (скомпилированный x:Bind-шаблон),
            // с запасным вариантом через DataContext (классический Binding).
            var tag = element.Tag as string ?? element.DataContext as string;

            if (!string.IsNullOrEmpty(tag))
            {
                TagsSource.Remove(tag);
            }
        }

        private void TagInput_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            // Выбор подсказки уже закоммичен в SuggestionChosen: здесь остаётся Enter с введённым текстом.
            if (args.ChosenSuggestion is string selected && !string.IsNullOrWhiteSpace(selected))
            {
                return;
            }

            var text = string.IsNullOrWhiteSpace(args.QueryText) ? sender.Text : args.QueryText;
            CommitInput(sender, text);
        }

        private void TagInput_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            // Коммитим выбор подсказки уже здесь: при пустом запросе WinUI не вызывает QuerySubmitted,
            // а текст выбранного элемента подставляет в поле после этого обработчика (поэтому нужна
            // отложенная очистка в ClearInput).
            if (args.SelectedItem is string chosen && !string.IsNullOrWhiteSpace(chosen))
            {
                CommitInput(sender, chosen);
            }
        }

        private void TagInput_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.SuggestionChosen) return;

            var text = sender.Text ?? string.Empty;

            // Автоматическое добавление при вводе разделителя.
            if (text.EndsWith(",", StringComparison.Ordinal) || text.EndsWith(";", StringComparison.Ordinal))
            {
                CommitInput(sender, text);
                return;
            }

            // Пустое поле список не открывает: подсказки показываются при наборе текста
            // или по нажатию на поле, но не после очистки поля и не после выбора подсказки.
            if (text.Length == 0)
            {
                CloseSuggestions();
                return;
            }

            ShowSuggestions(text);
        }

        /// <summary>Добавляет теги из строки и очищает поле ввода (в том числе после выбора подсказки).</summary>
        private void CommitInput(AutoSuggestBox sender, string? rawText)
        {
            AddTagsFromText(rawText);
            ClearInput(sender, rawText);
        }

        /// <summary>
        /// Очищает поле и закрывает список сразу и запускает сторож (см. ScheduleClearGuard):
        /// WinUI возвращает текст выбранной подсказки в поле уже после обработчиков
        /// и может заново открыть список. Если пользователь успел начать новый тег — поле не трогаем.
        /// </summary>
        private void ClearInput(AutoSuggestBox sender, string? rawText)
        {
            sender.Text = string.Empty;
            CloseSuggestions();

            var text = rawText ?? string.Empty;

            // Тексты, которые WinUI может вернуть в поле после обработчика: исходная строка и её отдельные теги.
            var expected = TagNormalizer.Split(text)
                .Select(TagNormalizer.Normalize)
                .Append(text.Trim())
                .ToList();

            ScheduleClearGuard(sender, expected);
        }

        /// <summary>
        /// Сторож очистки: несколько тиков подряд стирает «вернувшийся» текст выбранной подсказки.
        /// Один проход диспетчера не помогает — WinUI подставляет текст уже после обработчиков,
        /// поэтому поле проверяется на протяжении ~0,4 с. Как только пользователь начал печатать
        /// что-то своё, сторож отключается и больше в поле не вмешивается.
        /// </summary>
        private void ScheduleClearGuard(AutoSuggestBox sender, List<string> expected)
        {
            _clearGuard?.Stop();

            var guard = DispatcherQueue.CreateTimer();
            guard.Interval = TimeSpan.FromMilliseconds(50);
            guard.IsRepeating = true;

            var ticks = 0;

            guard.Tick += (_, _) =>
            {
                ticks++;

                if (ClearReturnedText(sender, expected) || ticks >= 8)
                {
                    guard.Stop();
                }
            };

            _clearGuard = guard;
            guard.Start();
        }

        /// <summary>Стирает вернувшийся текст тега. true — работу сторожа можно прекращать.</summary>
        private bool ClearReturnedText(AutoSuggestBox sender, List<string> expected)
        {
            var current = sender.Text ?? string.Empty;

            // Пустое поле не трогаем: если пользователь в этот момент нажал на поле,
            // список подсказок должен остаться открытым.
            if (current.Length == 0)
            {
                return false;
            }

            if (!expected.Any(e => string.Equals(e, current, StringComparison.CurrentCultureIgnoreCase)))
            {
                return true; // пользователь начал печатать новый тег — не мешаем
            }

            sender.Text = string.Empty;
            CloseSuggestions();
            return false;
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

        private void TagInput_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Список подсказок открывается только по явному действию: нажатию на поле
            // (пустой запрос — все известные теги) или набору текста.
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