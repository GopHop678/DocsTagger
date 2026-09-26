using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DocsTagger.Controls
{
    /// <summary>
    /// Выпадающий селектор в стиле Проводника Windows 10.
    /// В отличие от ComboBox список открывается строго под полем: положение списка не зависит
    /// от выбранного пункта, поэтому элементы не «прыгают» при смене значения.
    /// </summary>
    public sealed partial class SelectField : UserControl
    {
        private readonly List<string> _items = new List<string>();
        private bool _suppress;
        private bool _arrowNavigation;

        public SelectField()
        {
            InitializeComponent();
        }

        /// <summary>Значение изменилось (программно или по выбору пользователя).</summary>
        public event EventHandler<EventArgs>? SelectionChanged;

        /// <summary>Заголовок поля.</summary>
        public string Header
        {
            get => (string)GetValue(HeaderProperty);
            set => SetValue(HeaderProperty, value);
        }

        public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(SelectField),
            new PropertyMetadata(string.Empty, OnHeaderChanged));

        /// <summary>Варианты выбора.</summary>
        public IEnumerable ItemsSource
        {
            get => (IEnumerable)GetValue(ItemsSourceProperty);
            set => SetValue(ItemsSourceProperty, value);
        }

        public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(IEnumerable),
            typeof(SelectField),
            new PropertyMetadata(null, OnItemsSourceChanged));

        /// <summary>Индекс выбранного варианта (-1 — ничего не выбрано).</summary>
        public int SelectedIndex
        {
            get => (int)GetValue(SelectedIndexProperty);
            set => SetValue(SelectedIndexProperty, value);
        }

        public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
            nameof(SelectedIndex),
            typeof(int),
            typeof(SelectField),
            new PropertyMetadata(-1, OnSelectedIndexChanged));

        /// <summary>Идентификатор поля для UI-автотестов (expose как AutomationId кнопки).</summary>
        public string FieldId
        {
            get => (string)GetValue(FieldIdProperty);
            set => SetValue(FieldIdProperty, value);
        }

        public static readonly DependencyProperty FieldIdProperty = DependencyProperty.Register(
            nameof(FieldId),
            typeof(string),
            typeof(SelectField),
            new PropertyMetadata(string.Empty, OnFieldIdChanged));

        /// <summary>Текст выбранного варианта.</summary>
        public string SelectedText => ValueText.Text;

        private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var field = (SelectField)d;
            field.HeaderLabel.Text = e.NewValue as string ?? string.Empty;
            field.UpdateAutomationName();
        }

        private static void OnFieldIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var field = (SelectField)d;
            var id = e.NewValue as string ?? string.Empty;
            if (id.Length > 0)
            {
                AutomationProperties.SetAutomationId(field.SelectButton, id);
            }
        }

        private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var field = (SelectField)d;

            field._items.Clear();
            if (e.NewValue is IEnumerable source)
            {
                foreach (var item in source)
                {
                    field._items.Add(item?.ToString() ?? string.Empty);
                }
            }

            field.OptionsList.ItemsSource = field._items;
            field.UpdateValueText();
        }

        private static void OnSelectedIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var field = (SelectField)d;

            if (!field._suppress)
            {
                field._suppress = true;
                field.OptionsList.SelectedIndex = field.SelectedIndex;
                field._suppress = false;
            }

            field.UpdateValueText();
            field.SelectionChanged?.Invoke(field, EventArgs.Empty);
        }

        private void UpdateValueText()
        {
            var index = SelectedIndex;
            ValueText.Text = index >= 0 && index < _items.Count ? _items[index] : string.Empty;
            UpdateAutomationName();
        }

        private void UpdateAutomationName()
        {
            var header = Header ?? string.Empty;
            var value = ValueText.Text;
            var name = string.IsNullOrEmpty(value) ? header : header + ": " + value;
            if (string.IsNullOrWhiteSpace(name)) name = "Поле выбора";

            AutomationProperties.SetName(SelectButton, name);
        }

        private void OptionsFlyout_Opened(object sender, object e)
        {
            // Ширина списка равна ширине поля; положение задаёт сам Flyout (Placement=Bottom),
            // поэтому список не зависит от того, какой пункт выбран.
            var width = SelectButton.ActualWidth;
            if (width > 0) OptionsList.MinWidth = width;

            _arrowNavigation = false;
            _suppress = true;
            OptionsList.SelectedIndex = SelectedIndex;
            _suppress = false;

            OptionsList.Focus(FocusState.Programmatic);

            var current = OptionsList.SelectedIndex;
            if (current >= 0 && current < OptionsList.Items.Count)
            {
                OptionsList.ScrollIntoView(OptionsList.Items[current]);
            }
        }

        private void OptionsList_ItemClick(object sender, ItemClickEventArgs e)
        {
            _arrowNavigation = false;
            Commit(OptionsList.SelectedIndex);
        }

        private void OptionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Клик мышью и выбор через UI Automation применяются сразу;
            // стрелки Up/Down только перемещают подсветку (подтверждение — Enter).
            if (_suppress || _arrowNavigation) return;

            Commit(OptionsList.SelectedIndex);
        }

        private void OptionsList_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            switch (e.Key)
            {
                case Windows.System.VirtualKey.Up:
                case Windows.System.VirtualKey.Down:
                    // Просмотр списка стрелками не меняет значение.
                    _arrowNavigation = true;
                    break;

                case Windows.System.VirtualKey.Escape:
                    _arrowNavigation = false;
                    OptionsFlyout.Hide();
                    e.Handled = true;
                    break;

                case Windows.System.VirtualKey.Enter:
                case Windows.System.VirtualKey.Space:
                    _arrowNavigation = false;
                    Commit(OptionsList.SelectedIndex);
                    e.Handled = true;
                    break;
            }
        }

        private void Commit(int index)
        {
            OptionsFlyout.Hide();

            if (index >= 0 && index != SelectedIndex)
            {
                SelectedIndex = index;
            }
        }
    }
}
