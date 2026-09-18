using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DocsTagger.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace DocsTagger.Controls
{
    /// <summary>
    /// Поле пути с поддержкой перетаскивания файлов и папок из Проводника
    /// (путь берётся из свойств перетащенного элемента, включая UNC-пути).
    /// </summary>
    public sealed partial class PathDropField : UserControl
    {
        private bool _updatingTextBox;

        public PathDropField()
        {
            InitializeComponent();
        }

        /// <summary>Событие при изменении пути (ввод, вставка или перетаскивание).</summary>
        public event EventHandler? PathChanged;

        public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
            nameof(Path),
            typeof(string),
            typeof(PathDropField),
            new PropertyMetadata(string.Empty, OnPathPropertyChanged));

        public static readonly DependencyProperty IsFolderProperty = DependencyProperty.Register(
            nameof(IsFolder),
            typeof(bool),
            typeof(PathDropField),
            new PropertyMetadata(false, OnIsFolderPropertyChanged));

        public static readonly DependencyProperty HeaderTextProperty = DependencyProperty.Register(
            nameof(HeaderText),
            typeof(string),
            typeof(PathDropField),
            new PropertyMetadata(string.Empty, OnHeaderTextPropertyChanged));

        public string Path
        {
            get => (string)GetValue(PathProperty);
            set => SetValue(PathProperty, value);
        }

        /// <summary>true, если путь указывает на папку.</summary>
        public bool IsFolder
        {
            get => (bool)GetValue(IsFolderProperty);
            set => SetValue(IsFolderProperty, value);
        }

        public string HeaderText
        {
            get => (string)GetValue(HeaderTextProperty);
            set => SetValue(HeaderTextProperty, value);
        }

        private static void OnPathPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PathDropField)d;
            var value = e.NewValue as string ?? string.Empty;

            control._updatingTextBox = true;
            if (!string.Equals(control.PathBox.Text, value, StringComparison.Ordinal))
            {
                control.PathBox.Text = value;
            }

            control._updatingTextBox = false;
        }

        private static void OnIsFolderPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PathDropField)d;
            var isFolder = e.NewValue is bool value && value;

            control.DropHintText.Text = isFolder
                ? "Выбрана папка — путь подставлен из свойств папки."
                : "Перетащите сюда файл или папку из Проводника — путь подставится автоматически.";
        }

        private static void OnHeaderTextPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (PathDropField)d;
            control.PathBox.Header = e.NewValue as string ?? string.Empty;
        }

        private void PathBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingTextBox) return;

            Path = PathBox.Text;
            PathChanged?.Invoke(this, EventArgs.Empty);
        }

        private void DropRoot_DragOver(object sender, DragEventArgs e)
        {
            if (!CanAccept(e.DataView))
            {
                e.AcceptedOperation = DataPackageOperation.None;
                return;
            }

            e.AcceptedOperation = DataPackageOperation.Copy;

            if (e.DragUIOverride != null)
            {
                e.DragUIOverride.Caption = "Подставить путь";
                e.DragUIOverride.IsCaptionVisible = true;
                e.DragUIOverride.IsGlyphVisible = true;
            }
        }

        private void DropRoot_DragLeave(object sender, DragEventArgs e)
        {
            // подсветка не требуется — оставляем стандартное поведение
        }

        private async void DropRoot_Drop(object sender, DragEventArgs e)
        {
            await ApplyDroppedDataAsync(e.DataView);
        }

        private static bool CanAccept(DataPackageView view)
        {
            return view.Contains(StandardDataFormats.StorageItems) || view.Contains(StandardDataFormats.Text);
        }

        private async Task ApplyDroppedDataAsync(DataPackageView view)
        {
            try
            {
                if (view.Contains(StandardDataFormats.StorageItems))
                {
                    IReadOnlyList<IStorageItem> items = await view.GetStorageItemsAsync();
                    if (items.Count > 0)
                    {
                        var item = items[0];
                        IsFolder = item is StorageFolder;
                        Path = item.Path ?? string.Empty;
                        PathChanged?.Invoke(this, EventArgs.Empty);
                        return;
                    }
                }

                if (view.Contains(StandardDataFormats.Text))
                {
                    var text = await view.GetTextAsync();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        Path = text.Trim().Trim('"');
                        PathChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
            catch (Exception)
            {
                // некорректные данные перетаскивания игнорируем
            }
        }

        private async void BrowseFile_Click(object sender, RoutedEventArgs e)
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.FileTypeFilter.Add("*");

            InitializeWithWindow(picker);

            var file = await picker.PickSingleFileAsync();
            if (file == null) return;

            IsFolder = false;
            Path = file.Path ?? string.Empty;
            PathChanged?.Invoke(this, EventArgs.Empty);
        }

        private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
        {
            var picker = new Windows.Storage.Pickers.FolderPicker();
            picker.FileTypeFilter.Add("*");

            InitializeWithWindow(picker);

            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;

            IsFolder = true;
            Path = folder.Path ?? string.Empty;
            PathChanged?.Invoke(this, EventArgs.Empty);
        }

        private static void InitializeWithWindow(object target)
        {
            var window = App.RootWindow;
            if (window == null) return;

            var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
            WinRT.Interop.InitializeWithWindow.Initialize(target, handle);
        }
    }
}