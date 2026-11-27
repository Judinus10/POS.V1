using Xpos.Application.Settings;
using Xpos.UI.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private void PrintProductLabels(ProductRecord[] selected)
    {
        try
        {
            if (!EnsurePrintableBarcodes(selected)) return;
            OpenBarcodeDialog(selected);
        }
        catch (Exception error) { Xpos.UI.Controls.Ui.Notice("Barcode labels: " + error.Message); }
    }

    private void OpenBarcodeDialog(ProductRecord[] selected)
    {
        var prefs = App.Settings.Read();
        var saved = LabelDefaults(prefs, LocalPosStore.Read("barcodeLabels", () => new BarcodeLabelSettings()));
        var defaultQuantity = prefs.Number("label_quantity",1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var window = new Window { Title = "Barcode Label Printing", Owner = Window.GetWindow(this), Width = Math.Min(900, SystemParameters.WorkArea.Width - 30),
            Height = Math.Min(780, SystemParameters.WorkArea.Height - 30), WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint("#FAFBFC"), FontFamily = FontFamily };
        PrepareProductDialog(window);
        var root = new DockPanel { Margin = new Thickness(20) };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var body = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 8) });
        window.Content = root;
        var message = Text("One label per printer page. Load adhesive label media before printing.", 13);
        message.TextWrapping = TextWrapping.Wrap; body.Children.Add(message);
        var quantities = new List<(ProductRecord Product, TextBox Quantity)>();
        var same = new TextBox { Text = defaultQuantity, Width = 65, VerticalContentAlignment = VerticalAlignment.Center };
        var apply = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        apply.Children.Add(Text("Quantity for all", 14)); apply.Children.Add(same);
        apply.Children.Add(ActionButton("Apply", () => { foreach (var item in quantities) item.Quantity.Text = same.Text; }));
        var quantityPanel = new StackPanel();
        quantityPanel.Children.Add(apply);
        var productRows = new StackPanel();
        foreach (var product in selected)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var quantity = new TextBox { Text = defaultQuantity, Width = 65, MinHeight = 40, VerticalContentAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(quantity, Dock.Right); row.Children.Add(quantity);
            var label = Text(product.Name + "  ·  " + product.Barcode, 13); label.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(label); productRows.Children.Add(row); quantities.Add((product, quantity));
        }
        quantityPanel.Children.Add(new ScrollViewer { Content = productRows, MaxHeight = 155,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        body.Children.Add(DialogSection("Products and Quantities", quantityPanel));
        var settings = new WrapPanel(); body.Children.Add(DialogSection("Printer and Label Size", settings));
        void Field(string title, Control control)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 14, 10) };
            panel.Width = title.StartsWith("Label printer") ? 290 : 215;
            var caption = Text(title, 13); caption.TextWrapping = TextWrapping.Wrap;
            caption.Margin = new Thickness(0, 0, 0, 5); panel.Children.Add(caption);
            control.MinHeight = 40; control.MinWidth = 0; control.MaxWidth = panel.Width;
            panel.Children.Add(control); settings.Children.Add(panel);
        }
        var printers = new ComboBox { ItemsSource = LabelPrinters(), MinWidth = 240 };
        printers.SelectedItem = saved.Printer; if (saved.Printer.Length == 0 && printers.Items.Count > 0) printers.SelectedIndex = 0;
        Field("Label printer (separate from receipts)", printers);
        var sizes = new ComboBox { ItemsSource = new[] { "40 × 30 mm", "50 × 30 mm", "50 × 25 mm", "60 × 40 mm", "Custom" }, SelectedIndex = 4 };
        Field("Label size", sizes);
        var width = new TextBox { Text = saved.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        var height = new TextBox { Text = saved.Height.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        Field("Width (mm)", width); Field("Height (mm)", height);
        var orientation = new ComboBox { ItemsSource = new[] { "As entered", "Rotate dimensions" }, SelectedIndex = saved.Landscape ? 1 : 0 };
        Field("Orientation", orientation);
        var toggles = new WrapPanel(); body.Children.Add(DialogSection("Label Information", toggles));
        CheckBox Toggle(string label, bool value) { var check = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 0, 16, 10) }; toggles.Children.Add(check); return check; }
        var name = Toggle("Product Name", saved.Name); var price = Toggle("Price", saved.Price);
        var sku = Toggle("SKU", saved.Sku); var number = Toggle("Barcode Number", saved.Number);
        var previewSection = new StackPanel();
        var total = Text("", 14, true); previewSection.Children.Add(total);
        var dimensions = Text("", 12, color: Paint("#515963")); previewSection.Children.Add(dimensions);
        var navigation = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) }; previewSection.Children.Add(navigation);
        var pageInfo = Text("", 13); var index = 0;
        var preview = new Viewbox { Stretch = Stretch.Uniform, Height = 190, Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Center };
        previewSection.Children.Add(new Border { Background = Paint("#E8EBEF"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = preview });
        var previewError = Text("", 13, color: Paint("#AD2325")); previewError.TextWrapping = TextWrapping.Wrap;
        previewSection.Children.Add(previewError);
        body.Children.Add(DialogSection("Label Preview", previewSection));
        var feedback = Text("", 13); feedback.TextWrapping = TextWrapping.Wrap; body.Children.Add(feedback);
        (ProductRecord Product, int Quantity)[] ReadItems()
        {
            var items = quantities.Select(item => (item.Product, Quantity: int.TryParse(item.Quantity.Text, out var count) && count > 0 && count <= 10000 ? count :
                throw new ArgumentException("Each label quantity must be between 1 and 10,000."))).ToArray();
            if (items.Sum(i => i.Quantity) > 10000) throw new ArgumentException("Print at most 10,000 labels per job.");
            return items;
        }
        BarcodeLabelSettings Options()
        {
            if (!double.TryParse(width.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var w) ||
                !double.TryParse(height.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var h) ||
                !double.IsFinite(w) || !double.IsFinite(h) || w < 25 || w > 150 || h < 20 || h > 150)
                throw new ArgumentException("Custom dimensions must be width 25–150 mm and height 20–150 mm.");
            return new BarcodeLabelSettings { Printer = printers.SelectedItem as string ?? "", Width = w, Height = h,
                Landscape = orientation.SelectedIndex == 1, Name = name.IsChecked == true, Price = price.IsChecked == true, Sku = sku.IsChecked == true, Number = number.IsChecked == true };
        }
        void UpdatePreview()
        {
            try
            {
                var items = ReadItems(); var options = Options(); var paginator = new BarcodePaginator(items, options);
                index = Math.Clamp(index, 0, paginator.PageCount - 1);
                var page = paginator.GetPage(index);
                preview.Child = (FrameworkElement)page.Visual;
                pageInfo.Text = $"Label {index + 1} of {paginator.PageCount}";
                total.Text = $"Total: {paginator.PageCount:N0} labels"; previewError.Text = "";
                dimensions.Text = $"{(options.Landscape ? options.Height : options.Width):0.##} × {(options.Landscape ? options.Width : options.Height):0.##} mm · preview scaled to fit";
            }
            catch (Exception error) { preview.Child = null; pageInfo.Text = "Preview unavailable"; total.Text = "Check quantities and label settings"; dimensions.Text = ""; previewError.Text = error.Message; }
        }
        var previousLabel = ActionButton("Previous", () => { index--; UpdatePreview(); }); navigation.Children.Add(previousLabel);
        navigation.Children.Add(pageInfo);
        var nextLabel = ActionButton("Next", () => { index++; UpdatePreview(); }); navigation.Children.Add(nextLabel);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => { timer.Stop(); UpdatePreview(); };
        void Changed() { timer.Stop(); timer.Start(); }
        foreach (var item in quantities) item.Quantity.TextChanged += (_, _) => Changed();
        width.TextChanged += (_, _) => Changed(); height.TextChanged += (_, _) => Changed();
        orientation.SelectionChanged += (_, _) => Changed();
        foreach (var check in new[] { name, price, sku, number }) { check.Checked += (_, _) => Changed(); check.Unchecked += (_, _) => Changed(); }
        var selectingPreset = false;
        void SyncPreset()
        {
            if (selectingPreset) return;
            selectingPreset = true;
            var presetValues = new[] { (40d, 30d), (50d, 30d), (50d, 25d), (60d, 40d) };
            var match = Array.FindIndex(presetValues, p =>
                double.TryParse(width.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var w) &&
                double.TryParse(height.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var h) && p.Item1 == w && p.Item2 == h);
            sizes.SelectedIndex = match < 0 ? 4 : match;
            selectingPreset = false;
        }
        width.TextChanged += (_, _) => SyncPreset(); height.TextChanged += (_, _) => SyncPreset();
        sizes.SelectionChanged += (_, _) =>
        {
            if (selectingPreset) return;
            selectingPreset = true;
            var preset = sizes.SelectedIndex switch { 0 => (40, 30), 1 => (50, 30), 2 => (50, 25), 3 => (60, 40), _ => (0, 0) };
            if (preset.Item1 > 0) { width.Text = preset.Item1.ToString(); height.Text = preset.Item2.ToString(); }
            selectingPreset = false;
            Changed();
        };
        SyncPreset();
        var savePreferences = ActionButton("Save Preferences", () =>
        {
            try
            {
                var options = Options();
                LocalPosStore.Update(d => { d.Set("barcodeLabels", options); return true; });
                feedback.Text = "Label preferences saved. Hardware settings take priority for default printer and dimensions.";
            }
            catch (Exception error) { feedback.Text = error.Message; }
        });
        footer.Children.Add(savePreferences);
        var busy = false;
        var print = ActionButton("Print", () => { }, primary: true); footer.Children.Add(print);
        var cancel = ActionButton("Cancel", () => window.Close()); footer.Children.Add(cancel);
        print.Click += async (_, _) =>
        {
            if (busy) return;
            busy = true; timer.Stop(); savePreferences.IsEnabled = false; print.IsEnabled = false; cancel.IsEnabled = false; body.IsEnabled = false;
            try
            {
                var items = ReadItems(); var options = Options();
                if (options.Printer.Length == 0 || !LabelPrinters().Contains(options.Printer)) throw new InvalidOperationException("Select an available Windows-installed label printer.");
                foreach (var item in items) CreateBarcodeLabel(item.Product, options);
                LocalPosStore.Update(d => { d.Set("barcodeLabels", options); return true; });
                feedback.Text = "Submitting labels to Windows…";
                await SubmitLabels(items, options,"Labels");
                feedback.Text = "Windows accepted the print job. Check the printer for output.";
                print.IsEnabled = false;
                // Deliberate repeat printing requires a fresh dialog after successful submission.
                print.Visibility = Visibility.Collapsed;
            }
            catch (Exception error) { feedback.Text = "Printing failed: " + error.Message + " Check the Windows queue before retrying, as some labels may already have printed."; print.IsEnabled = true; }
            finally { busy = false; savePreferences.IsEnabled = true; cancel.IsEnabled = true; body.IsEnabled = true; }
        };
        window.Closing += (_, e) => { if (busy) e.Cancel = true; };
        window.Closed += (_, _) => timer.Stop();
        UpdatePreview();
        if (saved.Printer.Length > 0 && printers.SelectedItem == null)
            feedback.Text = "Your preferred label printer is unavailable. Select another installed label printer before printing.";
        window.ShowDialog();
    }
}
