using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private sealed class ProductImageField
    {
        public FrameworkElement View { get; set; } = null!;
        public byte[]? Uploaded { get; set; }
        public int Photo { get; set; }
        public string? Path { get; set; }
        public bool Busy { get; set; }
    }

    private ProductImageField CreateProductImageField(ProductRecord? existing)
    {
        var state = new ProductImageField { Photo = existing?.Photo ?? 0, Path = existing?.ImagePath };
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        var picture = new Image { Source = existing == null ? null : ProductImage(existing), Width = 120, Height = 100, Stretch = Stretch.Uniform };
        var placeholder = Text("No image", 13, color: Paint("#515963")); placeholder.HorizontalAlignment = HorizontalAlignment.Center;
        var preview = new Grid(); preview.Children.Add(picture); preview.Children.Add(placeholder);
        var frame = Surface(preview, 8); frame.Height = 120; frame.VerticalAlignment = VerticalAlignment.Top;
        Place(root, frame, 0);
        var options = new StackPanel(); Place(root, options, 2);
        var mode = new ComboBox { ItemsSource = new[] { "Upload Image", "Image URL" }, SelectedIndex = 0, Height = 40 };
        options.Children.Add(mode);
        var uploadPanel = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var urlPanel = new Grid { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        urlPanel.ColumnDefinitions.Add(new ColumnDefinition()); urlPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var url = new TextBox { Height = 40, ToolTip = "Paste a direct image URL" };
        System.Windows.Automation.AutomationProperties.SetName(url, "Direct image URL");
        Place(urlPanel, url, 0);
        var error = Text("", 12, color: Paint("#AD2325")); error.TextWrapping = TextWrapping.Wrap;
        void UpdatePreview() => placeholder.Visibility = picture.Source == null ? Visibility.Visible : Visibility.Collapsed;
        void Accept(byte[] bytes)
        {
            var image = ImageFromBytes(bytes); // Decode successfully before changing the existing image.
            state.Uploaded = bytes; state.Photo = 0; state.Path = null; picture.Source = image;
            error.Text = ""; UpdatePreview();
        }
        uploadPanel.Children.Add(ActionButton("Choose Image", () =>
        {
            var choose = new OpenFileDialog { Filter = "Product images (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp" };
            if (choose.ShowDialog(Window.GetWindow(root)) != true) return;
            try { Accept(ReadProductImage(choose.FileName)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.IO.FileFormatException)
            { error.Text = e.Message; }
        }, UploadIcon));
        var load = ActionButton("Load Image", () => { }); load.Height = 40; load.Margin = new Thickness(8, 0, 0, 0);
        Place(urlPanel, load, 1);
        // The source lives for this modal, including asynchronous network work.
        var cancellation = new CancellationTokenSource();
        var closed = false;
        root.Unloaded += (_, _) =>
        {
            if (closed) return;
            closed = true; cancellation.Cancel(); if (!state.Busy) cancellation.Dispose();
        };
        Button? remove = null;
        load.Click += async (_, _) =>
        {
            if (state.Busy) return;
            state.Busy = true; remove!.IsEnabled = false; mode.IsEnabled = false; uploadPanel.IsEnabled = false; load.IsEnabled = false; url.IsEnabled = false;
            error.Text = "Loading image…";
            string? temporary = null;
            try
            {
                var download = await ProductImageDownload.LoadAsync(url.Text, cancellation.Token);
                temporary = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xpos-image-" + Guid.NewGuid().ToString("N") + download.Extension);
                await File.WriteAllBytesAsync(temporary, download.Bytes, cancellation.Token);
                var prepared = await Task.Run(() => ReadProductImage(temporary), cancellation.Token);
                if (!closed) Accept(prepared);
            }
            catch (OperationCanceledException) { if (!closed) error.Text = "Image loading timed out. Check the URL and try again."; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or NotSupportedException or ArgumentException or System.IO.FileFormatException)
            { if (!closed) error.Text = "Image could not be loaded: " + e.Message; }
            finally
            {
                if (temporary != null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                state.Busy = false;
                if (closed) cancellation.Dispose();
                if (!closed) { remove!.IsEnabled = true; mode.IsEnabled = true; uploadPanel.IsEnabled = true; load.IsEnabled = true; url.IsEnabled = true; }
            }
        };
        options.Children.Add(uploadPanel); options.Children.Add(urlPanel);
        remove = ActionButton("Remove Image", () =>
        {
            if (state.Busy) return;
            state.Uploaded = null; state.Path = null; state.Photo = 0; picture.Source = null; error.Text = ""; UpdatePreview();
        }, TrashIcon);
        remove.Margin = new Thickness(0, 8, 0, 0); remove.HorizontalAlignment = HorizontalAlignment.Left;
        options.Children.Add(remove);
        var hint = Text("JPG, PNG or WebP · up to 5 MB · URL images saved locally", 12, margin: new Thickness(0, 6, 0, 0));
        hint.TextWrapping = TextWrapping.Wrap; options.Children.Add(hint);
        options.Children.Add(error);
        mode.SelectionChanged += (_, _) =>
        {
            uploadPanel.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            urlPanel.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        };
        url.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; if (!state.Busy) load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.SizeChanged += (_, _) =>
        {
            var narrow = root.ActualWidth < 440;
            Grid.SetColumnSpan(frame, narrow ? 3 : 1);
            frame.HorizontalAlignment = narrow ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            frame.Width = narrow ? 140 : double.NaN;
            Grid.SetRow(options, narrow ? 1 : 0); Grid.SetColumn(options, narrow ? 0 : 2); Grid.SetColumnSpan(options, narrow ? 3 : 1);
            options.Margin = new Thickness(0, narrow ? 10 : 0, 0, 0);
        };
        UpdatePreview(); state.View = root;
        return state;
    }
}
