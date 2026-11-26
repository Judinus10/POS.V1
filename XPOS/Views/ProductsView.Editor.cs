using Xpos.Application.Settings;
using Xpos.UI.Models;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly string[] GroceryUnits = ["Piece", "Pack", "Kg", "g", "L", "ml", "Bottle", "Box", "Bag"];
    private static string CanonicalUnit(string value) => GroceryUnits.FirstOrDefault(unit =>
        string.Equals(unit, value.Trim(), StringComparison.OrdinalIgnoreCase)) ?? value.Trim();

    private void Edit(ProductRecord? existing, bool duplicate = false)
    {
        var editing = existing != null && !duplicate;
        var prefs=App.Settings.Read();
        var stagedCategories = CategoryNames().Concat(prefs.Categories()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var form = new StackPanel();
        form.Children.Add(Text("Product Information", 20, true));
        var fieldPanels = new List<FrameworkElement>();
        var errors = new Dictionary<string, TextBlock>();
        var controls = new Dictionary<string, Control>();
        StackPanel Field(string key, string label, Control control)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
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
            fieldPanels.Add(panel);
            return panel;
        }
        var name = new TextBox { Text = duplicate ? existing!.Name + " (copy)" : existing?.Name ?? "" };
        var barcode = new TextBox { Text = editing ? existing!.Barcode : "" };
        var sku = new TextBox { Text = editing ? existing!.Sku : "" };
        var group = new ComboBox { ItemsSource = stagedCategories, SelectedItem = existing?.Category };
        var unitNames = GroceryUnits.Concat(entries.Select(item => item.Unit)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var unit = new ComboBox { ItemsSource = unitNames, SelectedItem = existing == null ? prefs.Unit() : CanonicalUnit(existing.Unit) };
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
        barcodeCard.Margin = new Thickness(0, 7, 0, 0);
        barcodeCard.MaxWidth = 440;
        barcodeCard.HorizontalAlignment = HorizontalAlignment.Center;
        barcodeCard.Visibility = Visibility.Collapsed;
        var generate = ActionButton("Generate Barcode", () =>
        {
            if (barcode.Text.Length > 0 && MessageBox.Show(Window.GetWindow(barcode), "Replace the current barcode? Changes are saved only with Save Product.",
                "Generate Barcode", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { barcode.Text = ProductBarcodes.Generate(InventoryCatalog.Read().Products.SelectMany(p => new[] { p.Barcode, p.CheckoutBarcode ?? "" })); }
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
        ConfigureInlineCategory(group, categoryPanel, stagedCategories, errors["category"]);
        Field("unit", "Unit *", unit);
        var active = new ComboBox { ItemsSource = new[] { "Active", "Inactive" }, SelectedIndex = existing?.Active == false ? 1 : 0 };
        Field("active", "Status", active);

        barcodePanel.Children.Add(barcodeCard);
        var information = ProductFormGrid(fieldPanels.ToArray());
        information.Margin = new Thickness(0, 12, 0, 0);
        form.Children.Add(information);
        fieldPanels.Clear();
        var pricingTitle = Text("Pricing and Stock", 20, true, margin: new Thickness(0, 16, 0, 12));
        var cost = new TextBox { Text = (existing?.Cost ?? 0).ToString("0.00", CultureInfo.CurrentCulture) };
        var price = new TextBox { Text = (existing?.Price ?? 0).ToString("0.00", CultureInfo.CurrentCulture) };
        var tracked = new CheckBox { Content = "Track inventory for this product", IsChecked = existing?.TrackInventory ?? true, Margin = new Thickness(0, 6, 0, 12) };

        var minimum = new TextBox { Text = (existing?.MinimumStock ?? prefs.Number("low_stock",5)).ToString() };
        var stock = new TextBox { Text = editing ? existing!.Stock.ToString() : "0", IsReadOnly = editing };
        Field("cost", "Cost Price (LKR)", cost);
        Field("price", "Selling Price (LKR)", price);
        Field("stock", editing ? "Current Stock (read-only)" : "Initial Stock", stock);
        Field("minimum", "Minimum Stock Threshold", minimum);
        var pricing = ProductFormGrid(fieldPanels.ToArray());
        form.Children.Add(Text("Product Image", 20, true, margin: new Thickness(0, 6, 0, 10)));
        var image = CreateProductImageField(existing);
        form.Children.Add(image.View);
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
            if (image.Busy) { saveError.Text = "Wait for the image to finish loading, or cancel the form."; return false; }
            var code = barcode.Text.Trim();
            var itemSku = sku.Text.Trim();
            var others = entries.Where(item => !editing || item.Id != existing!.Id).ToArray();
            if (string.IsNullOrWhiteSpace(name.Text)) Error("name", "Enter a product name.");
            if (code.Length > 0 && others.Any(item => string.Equals(item.Barcode, code, StringComparison.OrdinalIgnoreCase))) Error("barcode", "This barcode is already assigned to a product.");
            if ((!editing || code != existing!.Barcode) && ProductBarcodes.Validate(code) is string barcodeError) Error("barcode", barcodeError);
            if (itemSku.Length > 0 && others.Any(item => string.Equals(item.Sku, itemSku, StringComparison.OrdinalIgnoreCase))) Error("sku", "This SKU is already assigned to a product.");
            if (group.Visibility != Visibility.Visible || group.SelectedItem is not string category || !stagedCategories.Contains(category)) Error("category", "Select a category.");
            if (unit.SelectedItem is not string chosenUnit || !unitNames.Contains(chosenUnit)) Error("unit", "Select a unit.");
            if (!decimal.TryParse(cost.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsedCost) || parsedCost < 0) Error("cost", "Enter a non-negative cost price.");
            if (!decimal.TryParse(price.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsedPrice) || parsedPrice < 0) Error("price", "Enter a non-negative selling price.");
            if (!decimal.TryParse(stock.Text, out var parsedStock) || parsedStock < 0 || parsedStock > 0 && !QuantityRules.Valid(parsedStock, unit.SelectedItem?.ToString() ?? "Piece")) Error("stock", "Enter a non-negative whole number.");
            if (!int.TryParse(minimum.Text, out var parsedMinimum) || parsedMinimum < 0) Error("minimum", "Enter a non-negative whole number.");
            var invalid = errors.FirstOrDefault(pair => pair.Value.Visibility == Visibility.Visible);
            if (invalid.Value != null) { controls[invalid.Key].BringIntoView(); controls[invalid.Key].Focus(); return false; }
            if (editing && code != existing!.Barcode && MessageBox.Show(Window.GetWindow(barcode),
                "Save the changed barcode? Existing printed labels will no longer identify this product.", "Change Barcode",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
            var previousImagePath = image.Path;
            string? createdImage = null;
            var committed = false;
            try
            {
                if (image.Uploaded != null) image.Path = createdImage = SaveImage(image.Uploaded);
                var product = new ProductRecord(Clean(name.Text), code, itemSku, CanonicalCategory((string)group.SelectedItem!, stagedCategories),
                    CanonicalUnit((string)unit.SelectedItem!), parsedCost, parsedPrice, editing ? existing!.Stock : parsedStock,
                    active.SelectedIndex == 0, image.Photo) { Id = editing ? existing!.Id : Guid.NewGuid(), ImagePath = image.Path,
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
                    image.Path = previousImagePath;
                }
            }
        });
    }
}
