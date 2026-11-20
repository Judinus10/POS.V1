using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class OffersView
{
    private void EditOffer(Promotion? existing, bool duplicate = false)
    {
        if (loadError != null) { Xpos.UI.Controls.Ui.Notice(loadError); return; }
        var revision = catalog.Revision; var zone = PromotionStore.Zone(catalog);
        var available = readProducts().Where(p => p.Active || !duplicate && existing?.ProductIds.Contains(p.Id) == true).ToArray();
        if (available.Length == 0) { Xpos.UI.Controls.Ui.Notice("Add an active product before creating an offer."); return; }
        var ids = existing?.ProductIds.Where(id => available.Any(p => p.Id == id)).ToHashSet() ?? [];
        var form = new StackPanel(); form.Children.Add(Text(duplicate ? "Review dates and discount. Duplicates start inactive." : "Offer Information", 19, true));
        var fields = new List<FrameworkElement>();
        StackPanel Field(string title, FrameworkElement control)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            panel.Children.Add(Text(title, 14)); control.Margin = new Thickness(0, 5, 0, 0);
            if (control is Control input) { input.Height = 40; System.Windows.Automation.AutomationProperties.SetName(input, title); }
            panel.Children.Add(control); fields.Add(panel); return panel;
        }
        var name = new TextBox { Text = existing == null ? "" : existing.Name + (duplicate ? " (copy)" : "") };
        var type = Picker(Types.Cast<object>().ToArray()); type.SelectedIndex = (int)(existing?.Kind ?? PromotionKind.Percentage);
        var value = new TextBox { Text = existing?.Value.ToString("0.############################", CultureInfo.CurrentCulture) ?? "" };
        var productSearch = new TextBox { ToolTip = "Search name, SKU or barcode", Height = 40 };
        var productPicker = new ComboBox { Height = 40 };
        var selectedProducts = new StackPanel(); var products = new StackPanel(); var preview = new StackPanel();
        products.Children.Add(productSearch);
        var add = Action("Add", () => { if (productPicker.SelectedItem is OfferProduct p) { ids.Add(p.Id); RenderProducts(); Preview(); } }, Plus);
        var productLine = new DockPanel { Height = 40, Margin = new Thickness(0, 5, 0, 5) };
        DockPanel.SetDock(add, Dock.Right); add.Margin = new Thickness(8, 0, 0, 0); productLine.Children.Add(add); productLine.Children.Add(productPicker);
        products.Children.Add(productLine); products.Children.Add(new ScrollViewer { Content = selectedProducts, MaxHeight = 75, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void FindProducts()
        {
            var text = productSearch.Text.Trim();
            productPicker.ItemsSource = available.Where(p => (p.Active || ids.Contains(p.Id)) && new[] { p.Name, p.Sku, p.Barcode }.Any(v => v.Contains(text, StringComparison.OrdinalIgnoreCase))).ToArray();
            productPicker.SelectedIndex = productPicker.Items.Count > 0 ? 0 : -1;
        }
        productSearch.TextChanged += (_, _) => { FindProducts(); productPicker.IsDropDownOpen = true; };
        productSearch.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } };
        var startLocal = existing == null ? Local(DateTimeOffset.UtcNow).Date : Local(existing.Starts);
        var endLocal = existing == null ? startLocal.Date.AddDays(1) : Local(existing.Ends);
        var starts = new DatePicker { SelectedDate = startLocal.Date }; var ends = new DatePicker { SelectedDate = endLocal.Date };
        var startTime = new TextBox { Text = startLocal.ToString("HH:mm") }; var endTime = new TextBox { Text = endLocal.ToString("HH:mm") };
        var enabled = Picker("Enabled", "Inactive"); enabled.SelectedIndex = duplicate || existing?.Enabled == false ? 1 : 0;
        Field("Offer Name *", name); Field("Offer Type", type); Field("Product Selection *", products); Field("Discount Value (% or LKR) *", value);
        Field("Start Date", starts); Field("End Date", ends); Field("Start Time (HH:mm)", startTime); Field("End Time (exclusive, HH:mm)", endTime); Field("Status", enabled);
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var field in fields) grid.Children.Add(field);
        var previous = 0;
        void Layout()
        {
            var columns = grid.ActualWidth > 0 && grid.ActualWidth < 540 ? 1 : 2; if (columns == previous) return; previous = columns;
            grid.RowDefinitions.Clear(); for (var i = 0; i < (fields.Count + columns - 1) / columns; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < fields.Count; i++) { Grid.SetRow(fields[i], i / columns); Grid.SetColumn(fields[i], columns == 1 ? 0 : i % 2 * 2); Grid.SetColumnSpan(fields[i], columns == 1 ? 3 : 1); }
        }
        grid.SizeChanged += (_, _) => Layout(); Layout(); grid.Margin = new Thickness(0, 14, 0, 0); form.Children.Add(grid);
        form.Children.Add(Text($"Schedule timezone: {zone.DisplayName}", 12, color: Muted));
        form.Children.Add(Text("Live Price Preview", 18, true)); form.Children.Add(preview);
        var error = Text("", 13, color: Paint("#AD2325")); error.TextWrapping = TextWrapping.Wrap; form.Children.Add(error);
        void RenderProducts()
        {
            selectedProducts.Children.Clear();
            foreach (var product in available.Where(p => ids.Contains(p.Id)))
            {
                var row = new DockPanel(); var remove = Action("Remove", () => { ids.Remove(product.Id); RenderProducts(); Preview(); });
                DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove); row.Children.Add(Text(product.ToString(), 12)); selectedProducts.Children.Add(row);
            }
        }
        void Preview()
        {
            preview.Children.Clear();
            if (!decimal.TryParse(value.Text, out var discount) || discount <= 0 || type.SelectedIndex == 0 && discount > 100)
            { preview.Children.Add(Text("Enter a valid discount to see individual product prices.", 13, color: Muted)); return; }
            foreach (var product in available.Where(p => ids.Contains(p.Id)))
            {
                var final = PricingEngine.Money(Math.Max(0, type.SelectedIndex == 0 ? product.Price * (1 - discount / 100m) : product.Price - discount));
                var previewText = Text(type.SelectedIndex == 1 && discount > product.Price ? $"{product.Name}: discount exceeds selling price." :
                    $"{product.Name} · Original LKR {product.Price:N2} · {discount:0.############################}{(type.SelectedIndex == 0 ? "%" : " LKR")} discount · Save LKR {product.Price - final:N2} · Final LKR {final:N2}", 13);
                previewText.TextWrapping = TextWrapping.Wrap; previewText.TextTrimming = TextTrimming.None; preview.Children.Add(previewText);
            }
        }
        value.TextChanged += (_, _) => Preview(); type.SelectionChanged += (_, _) => Preview(); FindProducts(); RenderProducts(); Preview();
        OfferDialog(duplicate ? "Duplicate Offer" : existing == null ? "Create Offer" : "Edit Offer", form, "Save Offer", () =>
        {
            try
            {
                if (starts.SelectedDate == null || ends.SelectedDate == null || !TimeSpan.TryParseExact(startTime.Text, "hh\\:mm", CultureInfo.InvariantCulture, out var from) ||
                    !TimeSpan.TryParseExact(endTime.Text, "hh\\:mm", CultureInfo.InvariantCulture, out var to) || from.TotalHours >= 24 || to.TotalHours >= 24 || !decimal.TryParse(value.Text, out var amount))
                    throw new InvalidOperationException("Choose dates, valid HH:mm times and a valid decimal discount.");
                var offer = new Promotion(duplicate || existing == null ? Guid.NewGuid() : existing.Id, name.Text.Trim(), ids.ToArray(),
                    (PromotionKind)type.SelectedIndex, amount, PromotionStore.ToInstant(starts.SelectedDate.Value, from, zone), PromotionStore.ToInstant(ends.SelectedDate.Value, to, zone), enabled.SelectedIndex == 0);
                PromotionStore.Save(offer, revision); Refresh(); return true;
            }
            catch (Exception failure) { error.Text = failure.Message; error.Dispatcher.BeginInvoke(new Action(() => error.BringIntoView())); return false; }
        });
    }
}
