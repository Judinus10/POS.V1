using Xpos.UI.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private bool ProductModal(string title, FrameworkElement body, string confirm, Func<bool> save,
        double width = 800, double height = 710)
    {
        var owner = Window.GetWindow(this);
        var work = SystemParameters.WorkArea;
        var dialog = new Window
        {
            Owner = owner, Title = title, Width = Math.Min(width, Math.Max(280, work.Width - 40)),
            Height = Math.Min(height, Math.Max(200, work.Height - 40)),
            MaxHeight = work.Height, MaxWidth = work.Width,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResize,
            Background = Paint("#FAFBFC"), FontFamily = owner?.FontFamily ?? FontFamily,
            FontSize = owner?.FontSize ?? FontSize, UseLayoutRounding = true
        };
        PrepareProductDialog(dialog);
        var root = new DockPanel { Margin = new Thickness(20) };
        var footer = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var submitting = false;
        Button? accept = null;
        accept = ActionButton(confirm, () =>
        {
            if (submitting) return;
            submitting = true;
            accept!.IsEnabled = false;
            try { if (save()) dialog.DialogResult = true; }
            finally { submitting = false; accept!.IsEnabled = true; }
        }, primary: true);
        accept.IsDefault = true;
        footer.Children.Add(accept);
        var cancel = ActionButton("Cancel", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        footer.Children.Add(cancel);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 8)
        });
        dialog.Content = root;
        return dialog.ShowDialog() == true;
    }

    private void ShowProductDetails(ProductRecord entry)
    {
        var panel = new StackPanel();
        var image = ProductImage(entry);
        panel.Children.Add(image == null ? new Border { Height = 120, Child = Icon(DashboardIcons.Box, 55, Green) } :
            new Image { Source = image, Height = 120, Stretch = Stretch.Uniform });
        foreach (var (label, value) in new[]
        {
            ("Product Name", entry.Name), ("Barcode", entry.Barcode), ("SKU", entry.Sku), ("Category", entry.Category),
            ("Unit", entry.Unit), ("Cost Price", $"LKR {entry.Cost:N2}"), ("Selling Price", $"LKR {entry.Price:N2}"),
            ("Current Stock", entry.Stock.ToString()), ("Status", entry.Active ? "Active" : "Inactive")
        })
        {
            var row = GridOf(1, 2);
            row.Margin = new Thickness(0, 7, 0, 7);
            Place(row, Text(label, 14, true), 0);
            var text = Text(value.Length == 0 ? "—" : value, 14);
            text.TextWrapping = TextWrapping.Wrap;
            Place(row, text, 1);
            panel.Children.Add(row);
        }
        ProductModal("Product Details", panel, "Close", () => true, 640, 630);
    }
}
