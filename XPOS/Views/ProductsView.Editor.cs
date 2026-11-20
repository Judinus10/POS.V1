using Xpos.UI.Models;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly string[] GroceryUnits = ["Piece", "Pack", "Kg", "g", "L", "ml", "Bottle", "Box", "Bag"];
    private static string CanonicalUnit(string value) => GroceryUnits.FirstOrDefault(unit =>
        string.Equals(unit, value.Trim(), StringComparison.OrdinalIgnoreCase)) ?? value.Trim();

    private void Edit(ProductRecord? existing, bool duplicate = false)
    {
        var editing = existing != null && !duplicate;
        var stagedCategories = CategoryNames().ToList();
        var form = new StackPanel();
        form.Children.Add(Text("Product Information", 20, true));
        var fields = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        form.Children.Add(fields);
        var errors = new Dictionary<string, TextBlock>();
        var controls = new Dictionary<string, Control>();
        StackPanel Field(string key, string label, Control control)
        {
            var panel = new StackPanel { Width = 325, Margin = new Thickness(0, 0, 16, 14) };
            panel.Children.Add(Text(label, 14));
            control.FontSize = 14;
            control.MinHeight = 0;
            control.Margin = new Thickness(0);
            control.ClearValue(StyleProperty);
            control.BorderThickness = new Thickness(0);
            control.Background = Brushes.Transparent;
            control.VerticalContentAlignment = VerticalAlignment.Center;
            control.Padding = new Thickness(0);
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            var border = Surface(control, 8);
            border.Height = 40;
            border.Padding = new Thickness(10, 0, 10, 0);
            border.Margin = new Thickness(0, 5, 0, 0);
            panel.Children.Add(border);
            control.GotKeyboardFocus += (_, _) => border.BorderBrush = Green;
            control.LostKeyboardFocus += (_, _) => border.BorderBrush = BorderColor;
            var error = Text("", 12, color: Paint("#AD2325"));
            error.TextWrapping = TextWrapping.Wrap;
            error.Visibility = Visibility.Collapsed;
            panel.Children.Add(error);
            errors[key] = error;
            controls[key] = control;
            fields.Children.Add(panel);
            return panel;
        }
        var name = new TextBox { Text = duplicate ? existing!.Name + " (copy)" : existing?.Name ?? "" };
        var barcode = new TextBox { Text = editing ? existing!.Barcode : "" };
        var sku = new TextBox { Text = editing ? existing!.Sku : "" };
        var group = new ComboBox { ItemsSource = stagedCategories, SelectedItem = existing?.Category };
        var unitNames = GroceryUnits.Concat(entries.Select(item => item.Unit)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var unit = new ComboBox { ItemsSource = unitNames, SelectedItem = existing == null ? "Piece" : CanonicalUnit(existing.Unit) };
        Field("name", "Product Name *", name);
        var barcodePanel = Field("barcode", "Barcode (optional)", barcode);
        var barcodePreview = new Image { Height = 34, Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center };
        var readableBarcode = Text("", 12);
        readableBarcode.TextAlignment = TextAlignment.Center;
        readableBarcode.TextTrimming = TextTrimming.CharacterEllipsis;
        var barcodeFormat = Text("", 11, color: Paint("#515963"));
        barcodeFormat.TextAlignment = TextAlignment.Center;
        var barcodeContent = new StackPanel();
        barcodeContent.Children.Add(barcodePreview); barcodeContent.Children.Add(readableBarcode); barcodeContent.Children.Add(barcodeFormat);
        var barcodeCard = Surface(barcodeContent, 8);
        barcodeCard.Padding = new Thickness(10, 7, 10, 7);
        barcodeCard.Margin = new Thickness(0, 0, 16, 14);
        barcodeCard.MaxWidth = 440;
        barcodeCard.HorizontalAlignment = HorizontalAlignment.Center;
        barcodeCard.Visibility = Visibility.Collapsed;
        var generate = ActionButton("Generate Barcode", () =>
        {
            if (barcode.Text.Length > 0 && MessageBox.Show(Window.GetWindow(barcode), "Replace the current barcode? Changes are saved only with Save Product.",
                "Generate Barcode", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { barcode.Text = ProductBarcodes.Generate(InventoryCatalog.Read().Products.Select(p => p.Barcode)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            { errors["barcode"].Text = error.Message; errors["barcode"].Visibility = Visibility.Visible; }
        });
        generate.Height = 40; generate.Padding = new Thickness(9, 0, 9, 0); generate.Margin = new Thickness(8, 5, 0, 0);
        var barcodeInput = (Border)barcodePanel.Children[1];
        barcodePanel.Children.Remove(barcodeInput);
        var barcodeLine = GridOf(1, 0);
        barcodeLine.ColumnDefinitions[1].Width = GridLength.Auto;
        Place(barcodeLine, barcodeInput, 0); Place(barcodeLine, generate, 1);
        barcodePanel.Children.Insert(1, barcodeLine);
        void RefreshBarcodePreview()
        {
            var code = barcode.Text.Trim();
            barcodePreview.Source = null; readableBarcode.Text = ""; barcodeFormat.Text = "";
            barcodeCard.Visibility = Visibility.Collapsed;
            var error = ProductBarcodes.Validate(code);
            if (code.Length > 0 && entries.Any(p => (!editing || p.Id != existing!.Id) &&
                string.Equals(p.Barcode, code, StringComparison.OrdinalIgnoreCase))) error = "This barcode is already assigned to a product.";
            errors["barcode"].Text = error ?? "";
            errors["barcode"].Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
            if (code.Length == 0 || error != null) return;
            try
            {
                barcodePreview.Source = BarcodeArtwork(code);
                readableBarcode.Text = code;
                barcodeFormat.Text = ProductBarcodes.IsEan(code) ? "EAN-13" : "Code 128";
                barcodeCard.Visibility = Visibility.Visible;
            }
            catch (ArgumentException e) { errors["barcode"].Text = e.Message; errors["barcode"].Visibility = Visibility.Visible; }
        }
        barcode.TextChanged += (_, _) => RefreshBarcodePreview();
        RefreshBarcodePreview();
        // A USB scanner behaves as a keyboard. Enter must not submit the entire product dialog.
        barcode.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; sku.Focus(); } };
        Field("sku", "SKU (optional)", sku);
        var categoryPanel = Field("category", "Category *", group);
        var addCategory = ActionButton("Add New Category", () =>
        {
            var input = new TextBox { FontSize = 14, MinHeight = 37 };
            var body = new StackPanel();
            body.Children.Add(Text("Category name", 14));
            body.Children.Add(input);
            var feedback = Text("", 13, color: Paint("#AD2325"));
            feedback.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(feedback);
            ProductModal("Add New Category", body, "Add Category", () =>
            {
                var value = Clean(input.Text);
                if (value.Length == 0) { feedback.Text = "Enter a category name."; return false; }
                var match = stagedCategories.FirstOrDefault(item => CategoryKey(item) == CategoryKey(value));
                if (match == null) stagedCategories.Add(value);
                group.ItemsSource = stagedCategories.ToArray();
                group.SelectedItem = match ?? value;
                return true;
            }, 460, 260);
        }, AddIcon);
        addCategory.Height = 40; addCategory.Padding = new Thickness(8, 0, 8, 0); addCategory.Margin = new Thickness(8, 5, 0, 0);
        var categoryInput = (Border)categoryPanel.Children[1]; categoryPanel.Children.Remove(categoryInput);
        var categoryLine = GridOf(1, 0); categoryLine.ColumnDefinitions[1].Width = GridLength.Auto;
        Place(categoryLine, categoryInput, 0); Place(categoryLine, addCategory, 1); categoryPanel.Children.Insert(1, categoryLine);
        Field("unit", "Unit *", unit);
        var active = new ComboBox { ItemsSource = new[] { "Active", "Inactive" }, SelectedIndex = existing?.Active == false ? 1 : 0 };
        Field("active", "Status", active);

        form.Children.Add(barcodeCard);
        var pricingTitle = Text("Pricing and Stock", 20, true, margin: new Thickness(0, 16, 0, 12));
        var pricing = new WrapPanel();

        void FitFields(WrapPanel panel)
        {
            if (panel.ActualWidth <= 0) return;
            var columns = panel.ActualWidth < 540 ? 1 : 2;
            var width = Math.Max(120, panel.ActualWidth / columns - 16);
            foreach (var child in panel.Children.OfType<StackPanel>()) child.Width = width;
        }
        fields.SizeChanged += (_, _) => FitFields(fields);
        pricing.SizeChanged += (_, _) => FitFields(pricing);
        var cost = new TextBox { Text = (existing?.Cost ?? 0).ToString("0.00", CultureInfo.CurrentCulture) };
        var price = new TextBox { Text = (existing?.Price ?? 0).ToString("0.00", CultureInfo.CurrentCulture) };
        var tracked = new CheckBox { Content = "Track inventory for this product", IsChecked = existing?.TrackInventory ?? true, Margin = new Thickness(0, 6, 0, 12) };

        var minimum = new TextBox { Text = (existing?.MinimumStock ?? 5).ToString() };
        var stock = new TextBox { Text = editing ? existing!.Stock.ToString() : "0", IsReadOnly = editing };
        foreach (var field in new[] { Field("cost", "Cost Price (LKR)", cost), Field("price", "Selling Price (LKR)", price), Field("stock", editing ? "Current Stock (read-only)" : "Initial Stock", stock), Field("minimum", "Minimum Stock Threshold", minimum) })
        {
            fields.Children.Remove(field);
            pricing.Children.Add(field);
        }

        form.Children.Add(Text("Product Image", 20, true, margin: new Thickness(0, 6, 0, 8)));
        byte[]? uploaded = null;
        var photoIndex = existing?.Photo ?? 0;
        var imagePath = existing?.ImagePath;
        var preview = new Image { Source = existing == null ? null : ProductImage(existing), Stretch = Stretch.Uniform, Width = 120, Height = 96 };
        var emptyImage = Text("No image", 14, color: Paint("#515963"));
        emptyImage.HorizontalAlignment = HorizontalAlignment.Center;
        var previewGrid = new Grid();
        previewGrid.Children.Add(preview);
        previewGrid.Children.Add(emptyImage);
        void UpdatePreview() => emptyImage.Visibility = preview.Source == null ? Visibility.Visible : Visibility.Collapsed;
        UpdatePreview();
        var images = new WrapPanel();
        images.Children.Add(Surface(previewGrid, 10));
        var imageButtons = new StackPanel { Margin = new Thickness(16, 0, 0, 0) };
        var imageError = Text("", 12, color: Paint("#AD2325"));
        imageError.TextWrapping = TextWrapping.Wrap;
        imageError.MaxWidth = 430;
        imageButtons.Children.Add(ActionButton("Choose / Replace Image", () =>
        {
            var choose = new OpenFileDialog { Filter = "Product images (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp" };
            if (choose.ShowDialog(Window.GetWindow(preview)) != true) return;
            try
            {
                var bytes = ReadProductImage(choose.FileName);
                preview.Source = ImageFromBytes(bytes);
                uploaded = bytes;
                photoIndex = 0;
                imagePath = null;
                imageError.Text = "";
                UpdatePreview();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.IO.FileFormatException)
            { imageError.Text = error.Message; }
        }, UploadIcon));
        imageButtons.Children.Add(ActionButton("Remove Image", () =>
        {
            uploaded = null; imagePath = null; photoIndex = 0; preview.Source = null;
            imageError.Text = "";
            UpdatePreview();
        }, TrashIcon));
        imageButtons.Children.Add(Text("JPG, PNG or WebP · up to 5 MB", 12, margin: new Thickness(0, 7, 0, 0)));
        imageButtons.Children.Add(imageError);
        images.Children.Add(imageButtons);
        form.SizeChanged += (_, _) =>
        {
            imageButtons.MaxWidth = Math.Max(120, form.ActualWidth - 16);
            imageError.MaxWidth = Math.Max(120, Math.Min(430, form.ActualWidth - 16));
        };
        form.Children.Add(images);
        form.Children.Add(pricingTitle);
        form.Children.Add(tracked);
        form.Children.Add(pricing);
        var saveError = Text("", 13, color: Paint("#AD2325"));
        saveError.TextWrapping = TextWrapping.Wrap;
        form.Children.Add(saveError);

        void Error(string key, string message) { errors[key].Text = message; errors[key].Visibility = Visibility.Visible; }
        ProductModal(editing ? "Edit Product" : "Add Product", form, "Save Product", () =>
        {
            foreach (var feedback in errors.Values) feedback.Visibility = Visibility.Collapsed;
            saveError.Text = "";
            var code = barcode.Text.Trim();
            var itemSku = sku.Text.Trim();
            var others = entries.Where(item => !editing || item.Id != existing!.Id).ToArray();
            if (string.IsNullOrWhiteSpace(name.Text)) Error("name", "Enter a product name.");
            if (code.Length > 0 && others.Any(item => string.Equals(item.Barcode, code, StringComparison.OrdinalIgnoreCase))) Error("barcode", "This barcode is already assigned to a product.");
            if ((!editing || code != existing!.Barcode) && ProductBarcodes.Validate(code) is string barcodeError) Error("barcode", barcodeError);
            if (itemSku.Length > 0 && others.Any(item => string.Equals(item.Sku, itemSku, StringComparison.OrdinalIgnoreCase))) Error("sku", "This SKU is already assigned to a product.");
            if (group.SelectedItem is not string category || !stagedCategories.Contains(category)) Error("category", "Select a category.");
            if (unit.SelectedItem is not string chosenUnit || !unitNames.Contains(chosenUnit)) Error("unit", "Select a unit.");
            if (!decimal.TryParse(cost.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsedCost) || parsedCost < 0) Error("cost", "Enter a non-negative cost price.");
            if (!decimal.TryParse(price.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsedPrice) || parsedPrice < 0) Error("price", "Enter a non-negative selling price.");
            if (!int.TryParse(stock.Text, out var parsedStock) || parsedStock < 0) Error("stock", "Enter a non-negative whole number.");
            if (!int.TryParse(minimum.Text, out var parsedMinimum) || parsedMinimum < 0) Error("minimum", "Enter a non-negative whole number.");
            var invalid = errors.FirstOrDefault(pair => pair.Value.Visibility == Visibility.Visible);
            if (invalid.Value != null) { controls[invalid.Key].BringIntoView(); controls[invalid.Key].Focus(); return false; }
            if (editing && code != existing!.Barcode && MessageBox.Show(Window.GetWindow(barcode),
                "Save the changed barcode? Existing printed labels will no longer identify this product.", "Change Barcode",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
            var previousImagePath = imagePath;
            string? createdImage = null;
            var committed = false;
            try
            {
                if (uploaded != null) imagePath = createdImage = SaveImage(uploaded);
                var product = new ProductRecord(Clean(name.Text), code, itemSku, CanonicalCategory((string)group.SelectedItem!, stagedCategories),
                    CanonicalUnit((string)unit.SelectedItem!), parsedCost, parsedPrice, editing ? existing!.Stock : parsedStock,
                    active.SelectedIndex == 0, photoIndex) { Id = editing ? existing!.Id : Guid.NewGuid(), ImagePath = imagePath,
                    CheckoutBarcode = editing ? existing!.CheckoutBarcode : null,
                    TrackInventory = tracked.IsChecked == true, MinimumStock = parsedMinimum };
                var updated = editing ? entries.Select(item => item.Id == existing!.Id ? product : item).ToArray() : entries.Append(product).ToArray();
                if (!CommitCatalog(updated, stagedCategories)) { saveError.Text = "Changes could not be saved. Your entered values are retained."; return false; }
                committed = true;
                selectedBarcode = Key(product);
                ResetPage();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { saveError.Text = error.Message; return false; }
            finally
            {
                if (!committed && createdImage != null)
                {
                    try { File.Delete(Path.Combine(CatalogDirectory, "ProductImages", createdImage)); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                    imagePath = previousImagePath;
                }
            }
        });
    }
}
