using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private void AdjustStock(ProductRecord selected)
    {
        LoadCatalog();
        var product = entries.FirstOrDefault(item => item.Id == selected.Id);
        if (product == null) return;
        if (!product.TrackInventory) { Ui.Notice("Enable Track inventory in Edit Product before adjusting stock."); return; }
        var panel = new StackPanel();
        var overview = new DockPanel { Margin = new Thickness(0, 0, 0, 15) };
        var image = ProductImage(product);
        overview.Children.Add(new Border
        {
            Width = 100, Height = 85, Margin = new Thickness(0, 0, 16, 0),
            Child = image == null ? Icon(DashboardIcons.Box, 45, Green) : new Image { Source = image, Stretch = Stretch.Uniform }
        });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Text(product.Name, 20, true));
        info.Children.Add(Text($"SKU: {product.Sku}   Barcode: {product.Barcode}", 13));
        info.Children.Add(Text($"Available: {product.Stock:0.###} {product.Unit}", 15, true, Green));
        overview.Children.Add(info);
        panel.Children.Add(overview);
        var operation = new ComboBox { ItemsSource = new[] { "Stock In", "Stock Out", "Stock Correction" }, SelectedIndex = 0, MinHeight = 37 };
        var quantity = new TextBox { Text = "", FontSize = 15, MinHeight = 37, VerticalContentAlignment = VerticalAlignment.Center };
        var reason = new ComboBox { MinHeight = 37 };
        var reference = new TextBox { FontSize = 15, MinHeight = 37 };
        var notes = new TextBox { FontSize = 15, MinHeight = 65, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var form = GridOf(1, 1);
        var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        var right = new StackPanel();
        Place(form, left, 0); Place(form, right, 1);
        TextBlock Field(StackPanel target, string label, Control input)
        {
            var caption = Text(label, 14, true, margin: new Thickness(0, 4, 0, 5));
            target.Children.Add(caption);
            input.Margin = new Thickness(0);
            input.Padding = new Thickness(0);
            input.BorderThickness = new Thickness(0);
            input.Background = Brushes.Transparent;
            input.VerticalContentAlignment = input is TextBox { AcceptsReturn: true } ? VerticalAlignment.Top : VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(input, label);
            var frame = Surface(input, 8);
            frame.Padding = new Thickness(10, 2, 10, 2);
            frame.Margin = new Thickness(0, 0, 0, 10);
            target.Children.Add(frame);
            return caption;
        }
        Field(left, "Operation", operation);
        var quantityCaption = Field(left, "Quantity received", quantity);
        Field(right, "Reason", reason);
        Field(right, "Reference (optional)", reference);
        panel.Children.Add(form);
        Field(panel, "Notes (optional)", notes);
        var feedback = Text("", 13, color: Paint("#AD2325"));
        feedback.TextWrapping = TextWrapping.Wrap;
        var preview = Text("", 16, true, Green);
        preview.Margin = new Thickness(0, 12, 0, 12);
        preview.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(preview); panel.Children.Add(feedback);
        bool Preview(out decimal value, out decimal next)
        {
            next = product.Stock;
            if (!decimal.TryParse(quantity.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out value)) return false;
            decimal computed = operation.SelectedIndex switch
            {
                0 => product.Stock + value,
                1 => product.Stock - value,
                2 => value,
                _ => -1
            };
            if (value < 0 || computed < 0 || computed > int.MaxValue || (operation.SelectedIndex != 2 && value == 0)) return false;
            if (computed > 0 && !QuantityRules.Valid(computed, product.Unit)) return false;
            next = computed;
            return true;
        }
        void UpdatePreview()
        {
            preview.Text = Preview(out _, out var next)
                ? $"Previous Stock: {product.Stock:0.###}   ·   Change: {next - product.Stock:+0.###;-0.###;0}   ·   New Stock: {next:0.###}"
                : $"Previous Stock: {product.Stock:0.###}   ·   Enter a valid quantity to preview the new stock.";
        }
        void ChangeReasons()
        {
            quantityCaption.Text = operation.SelectedIndex switch { 0 => "Quantity received", 1 => "Quantity to remove", _ => "Actual counted quantity" };
            System.Windows.Automation.AutomationProperties.SetName(quantity, quantityCaption.Text);
            reason.ItemsSource = operation.SelectedIndex switch
            {
                0 => new[] { "Select reason (optional)", "Received stock", "Other" },
                1 => new[] { "Select a reason", "Damaged", "Expired", "Lost", "Other" },
                _ => new[] { "Select a reason", "Physical stock count", "Data correction", "Other" }
            };
            reason.SelectedIndex = 0;
            UpdatePreview();
        }
        operation.SelectionChanged += (_, _) => ChangeReasons();
        quantity.TextChanged += (_, _) => UpdatePreview();
        ChangeReasons();
        var operationId = Guid.NewGuid();
        ProductModal("Adjust Stock", panel, "Confirm Adjustment", () =>
        {
            feedback.Text = "";
            if (!Preview(out var value, out var next)) { feedback.Text = "Enter a valid whole-number quantity. Stock Out cannot exceed available stock."; return false; }
            if (next == product.Stock) { feedback.Text = "The adjustment must change the stock count."; return false; }
            if (operation.SelectedIndex != 0 && reason.SelectedIndex <= 0) { feedback.Text = "Choose a reason."; return false; }
            if (operation.SelectedIndex == 2 && MessageBox.Show(Window.GetWindow(panel),
                $"Correct {product.Name} from {product.Stock:0.###} to {next:0.###} {product.Unit}? Difference: {next - product.Stock:+0.###;-0.###;0}.",
                "Confirm Stock Correction", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            var explanation = reason.SelectedIndex > 0 ? reason.SelectedItem?.ToString() ?? "" : "";
            if (!string.IsNullOrWhiteSpace(notes.Text)) explanation += (explanation.Length > 0 ? " · " : "") + notes.Text.Trim();
            try
            {
                var saved = InventoryCatalog.Adjust(product.Id, (string)operation.SelectedItem, value, explanation,
                    reference.Text.Trim(), InventoryCatalog.CurrentOperator, product.Stock, operationId);
                AcceptCatalog(saved); RefreshCategories(); Refresh();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
            { feedback.Text = error.Message; return false; }
        }, 720, 690);
    }
}
