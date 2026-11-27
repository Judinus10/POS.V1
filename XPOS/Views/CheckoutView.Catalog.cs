using Xpos.Application.Settings;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private string? selectedProductBarcode;

    private DockPanel BuildCatalog()
    {
        var panel = new DockPanel();
        var searchRow = new DockPanel { Margin = new Thickness(10, 0, 8, 0) };
        var icon = Icon(DashboardIcons.Search, 22, Green);
        icon.Margin = new Thickness(0, 0, 9, 0);
        searchRow.Children.Add(icon);
        var scanButton = CreateButton("", FocusBarcodeInput, ScanIcon);
        scanButton.Margin = new Thickness(0);
        scanButton.Padding = new Thickness(7);
        scanButton.Width = 35;
        scanButton.Height = 35;
        scanButton.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(scanButton, "Focus barcode input");
        scanButton.ToolTip = "Focus input for keyboard-wedge scanner. Enter submits; Tab submits only when configured.";
        DockPanel.SetDock(scanButton, Dock.Right);
        searchRow.Children.Add(scanButton);
        Field(search, "Scan barcode or search product");
        search.Style = null;
        search.Padding = new Thickness(0);
        search.Margin = new Thickness(6, 0, 6, 0);
        search.VerticalAlignment = VerticalAlignment.Center;
        search.Background = Brushes.Transparent;
        search.BorderThickness = new Thickness(0);
        search.TextChanged += (_, _) => RefreshProducts();
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Handled || (e.Key != Key.Enter && (e.Key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None || search.Text.Trim().Length == 0 || App.Settings.Read().Get("scanner_suffix","Enter") != "Tab")))
                return;
            e.Handled = true;
            if (!e.IsRepeat)
                Scan();
        };
        var searchField = new Grid();
        searchField.Children.Add(search);
        var placeholder = Label("Scan barcode or search product...", 14, color: Paint("#515963"));
        placeholder.Margin = new Thickness(6, 0, 6, 0);
        placeholder.IsHitTestVisible = false;
        search.TextChanged += (_, _) => placeholder.Visibility = search.Text.Length == 0
            ? Visibility.Visible : Visibility.Collapsed;
        searchField.Children.Add(placeholder);
        searchRow.Children.Add(searchField);
        var searchBox = Frame(searchRow);
        searchBox.Height = 49;
        searchBox.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            searchBox.BorderBrush = searchBox.IsKeyboardFocusWithin ? Green : Hairline;
            searchBox.BorderThickness = new Thickness(searchBox.IsKeyboardFocusWithin ? 2 : 1);
        };
        DockPanel.SetDock(searchBox, Dock.Top);
        panel.Children.Add(searchBox);

        var categories = Columns(1, 1, 1, 1, 1, .28);
        categories.Margin = new Thickness(0, 13, 0, 12);
        categoryPanel = categories;
        PopulateCategories();
        var nextCategory = CreateButton("", () =>
        {
            var names = AvailableCategoryNames();
            var current = Array.FindIndex(names, name => string.Equals(name, category, StringComparison.OrdinalIgnoreCase));
            category = names[(current + 1) % names.Length];
            PopulateCategories();
            SyncCategory();
            RefreshProducts();
        }, "M 8,3 L 17,12 L 8,21");
        nextCategory.Padding = new Thickness(0);
        nextCategory.Height = 63;
        AutomationProperties.SetName(nextCategory, "Next product category");
        Place(categories, nextCategory, 5, new Thickness(0));
        DockPanel.SetDock(categories, Dock.Top);
        panel.Children.Add(categories);
        productScroll.Content = products;
        panel.Children.Add(productScroll);
        SyncCategory();
        RefreshProducts();
        return panel;
    }

    private Grid? categoryPanel;

    private string[] AvailableCategoryNames() => new[] { "All Items" }
        .Concat(Catalog().Where(product => InventoryFor(product)?.Active != false).Select(ProductCategory))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private string ProductCategory(Xpos.UI.Models.Product product) => InventoryFor(product)?.Category ?? product.Category;

    private void PopulateCategories()
    {
        if (categoryPanel == null) return;
        for (var index = 0; index < 5; index++)
        {
            var child = categoryPanel.Children.OfType<FrameworkElement>()
                .FirstOrDefault(item => Grid.GetColumn(item) == index);
            if (child != null) categoryPanel.Children.Remove(child);
        }
        categoryButtons.Clear();
        var names = AvailableCategoryNames();
        if (!names.Contains(category, StringComparer.OrdinalIgnoreCase)) category = "All Items";
        var selected = Array.FindIndex(names, name => string.Equals(name, category, StringComparison.OrdinalIgnoreCase));
        var first = selected < 5 ? 0 : Math.Max(0, selected - 4);
        for (var index = first; index < Math.Min(first + 5, names.Length); index++)
        {
            var name = names[index];
            var glyph = name switch
            {
                "All Items" => SquareIcon, "Grocery" or "Groceries" => DashboardIcons.Cart,
                "Beverages" => BottleIcon, "Snacks" or "Bakery" => SnackIcon, "Dairy" => DairyIcon,
                _ => DashboardIcons.Box
            };
            var button = CreateButton(name, () => { category = name; SyncCategory(); RefreshProducts(); }, glyph, vertical: true);
            button.Height = button.MinHeight = 63;
            button.Padding = new Thickness(3, 5, 3, 5);
            categoryButtons[name] = button;
            Place(categoryPanel, button, index - first, new Thickness(0, 0, 7, 0));
        }
        SyncCategory();
    }

    private void RefreshProducts()
    {
        var prefs=App.Settings.Read();
        products.Children.Clear();
        var query = search.Text.Trim();
        var matches = Catalog().Where(product =>
            (category == "All Items" || string.Equals(ProductCategory(product), category, StringComparison.OrdinalIgnoreCase)) &&
            InventoryFor(product)?.Active != false &&
            (product.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             product.Barcode.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             InventoryFor(product)?.Barcode.Contains(query, StringComparison.OrdinalIgnoreCase) == true));

        foreach (var product in matches)
        {
            var tile = Tiles.FirstOrDefault(entry => entry.Product == product);
            var inventory = InventoryFor(product);
            var content = new Grid();
            foreach (var height in new[] { 78d, 32, 18, 15, 25 })
                content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });
            var photo = new Border
            {
                Width = 100, Height = 78, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0)
            };
            if (inventory != null)
                photo.Child = inventory.Image == null ? Icon(DashboardIcons.Box, 27, Green) :
                    new Image { Source = inventory.Image, Stretch = Stretch.Uniform };
            else if (tile != null)
            {
                var crop = tile.Photo;
                var image = new Image
                {
                    Source = new CroppedBitmap(reference, new Int32Rect((int)crop.X, (int)crop.Y,
                        (int)crop.Width, (int)crop.Height)),
                    Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                photo.Child = image;
            }
            else
                photo.Child = Icon(DashboardIcons.Box, 27, Green);
            if(prefs.Enabled("checkout_images",true)) content.Children.Add(photo);

            var name = product.Name;
            if (tile is not null && name.EndsWith(tile.Pack, StringComparison.Ordinal))
                name = name[..^tile.Pack.Length].TrimEnd();
            var title = Label(name, 13, true);
            title.TextWrapping = TextWrapping.Wrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.MaxHeight = 32;
            title.ToolTip = product.Name;
            Grid.SetRow(title, 1);
            content.Children.Add(title);
            var pack = Label(tile?.Pack ?? inventory?.Unit ?? "", 12);
            Grid.SetRow(pack, 2);
            content.Children.Add(pack);
            var price = Label(Money(product.Price), 14, true, Green);
            Grid.SetRow(price, 4);
            price.VerticalAlignment = VerticalAlignment.Bottom;
            content.Children.Add(price);

            if (inventoryTracking && inventory is { TrackInventory: true })
            {
                var availability = Label(!inventory.Active ? "Unavailable" : inventory.Stock <= 0 ? "Out of Stock" : $"Stock: {inventory.Stock}",
                    12, color: Paint("#515963"));
                Grid.SetRow(availability, 3);
                content.Children.Add(availability);
            }

            var button = CreateButton("", () => AddProduct(product));
            button.Tag = product;
            button.BorderBrush = selectedProductBarcode == product.Barcode ? Green : Paint("#D5DAE1");
            button.Content = content;
            button.Padding = new Thickness(8, 5, 8, 9);
            button.Height = button.MinHeight = button.MaxHeight = 186;
            button.VerticalAlignment = VerticalAlignment.Top;
            button.Margin = new Thickness(1, 0, 9, 11);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button, $"Add {product.Name}");
            products.Children.Add(button);
        }
        if (products.Children.Count == 0)
            products.Children.Add(Label("No matching products", 13));
        SizeProductCards();
    }

    private void SizeProductCards()
    {
        products.Columns = 4;
        products.VerticalAlignment = VerticalAlignment.Top;
        foreach (var tile in products.Children.OfType<Button>())
            tile.Height = tile.MinHeight = tile.MaxHeight = 186;
    }

    private void RefreshProductSelection()
    {
        foreach (var button in products.Children.OfType<Button>())
        {
            if (button.Tag is Xpos.UI.Models.Product product)
                button.BorderBrush = product.Barcode == selectedProductBarcode ? Green : Paint("#D5DAE1");
        }
    }
}
