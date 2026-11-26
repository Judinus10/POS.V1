using Xpos.UI.Models;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public partial class ProductsView : UserControl
{
    private readonly List<ProductRecord> entries =
    [
        new("Milk Powder 400 g", "8901234560012", "MILK-400", "Dairy", "Pack", 1050, 1250, 42, true, 1),
        new("Bread (Loaf)", "8901234560013", "BREAD", "Bakery", "Piece", 180, 220, 18, true, 2),
        new("Eggs (Pack of 10)", "8901234560014", "EGGS-10", "Grocery", "Pack", 620, 680, 56, true, 3),
        new("Rice (White) 1 kg", "8901234560015", "RICE-1", "Groceries", "Kg", 300, 320, 85, true, 4),
        new("Cooking Oil 1 L", "8901234560016", "OIL-1", "Groceries", "Bottle", 1050, 1180, 27, true, 5),
        new("Tea Leaves 200 g", "8901234560017", "TEA-200", "Beverages", "Pack", 500, 560, 33, true, 6),
        new("Wheat Flour 1 kg", "8901234560018", "FLOUR-1", "Groceries", "Kg", 280, 300, 47, false, 7)
    ];

    private readonly HashSet<string> checkedRows = [];
    private readonly TextBox search = new();
    private readonly ComboBox categories = new();
    private readonly ComboBox status = new();
    private readonly ComboBox stockFilter = new() { ItemsSource = new[] { "All Stock", "In Stock", "Low Stock", "Out of Stock", "Reorder Needed" }, SelectedIndex = 0 };
    private readonly ComboBox pageSize = new() { ItemsSource = new[] { 8, 16, 24 }, SelectedIndex = 0 };
    private readonly StackPanel rows = new();
    private readonly StackPanel paging = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock pageInfo = new();
    private readonly TextBlock[] counts = [new(), new(), new(), new()];
    private int page;
    private string? selectedBarcode = "8901234560012";

    public IReadOnlyList<string> ProductNames => entries.Where(item => item.Active).Select(item => item.Name).Distinct().ToArray();

    public ProductsView()
    {
        if (!App.Backend.DemoEnabled) entries.Clear();
        Resources.MergedDictionaries.Add(ProductResources());
        LoadCatalog();
        selectedBarcode = entries.FirstOrDefault() is ProductRecord first ? Key(first) : null;
        Content = Build();
        RefreshCategories();
        search.TextChanged += (_, _) => ResetPage();
        categories.SelectionChanged += (_, _) => ResetPage();
        status.SelectionChanged += (_, _) => ResetPage();
        stockFilter.SelectionChanged += (_, _) => ResetPage();
        pageSize.SelectionChanged += (_, _) => ResetPage();
        Refresh();
        Loaded += (_, _) => { LoadCatalog(); RefreshCategories(); Refresh(); };
    }

    private static string Key(ProductRecord entry) => entry.Id.ToString("N");

    private void ResetPage()
    {
        page = 0;
        Refresh();
    }

    private void RefreshCategories()
    {
        var current = categories.SelectedItem as string;
        var names = new[] { "All Categories" }.Concat(CategoryNames()).ToArray();
        categories.ItemsSource = names;
        categories.SelectedItem = names.Contains(current) ? current : names[0];
    }

    private bool MatchesStockFilter(ProductRecord item) => stockFilter.SelectedIndex <= 0 ||
        (stockFilter.SelectedItem as string == "Reorder Needed"
            ? item.Active && item.TrackInventory && item.Stock <= item.MinimumStock
            : InventoryCatalog.StockState(item) == stockFilter.SelectedItem as string);

    private void Refresh()
    {
        RefreshBarcodeToolbar();
        counts[0].Text = entries.Count.ToString("N0");
        counts[1].Text = entries.Count(item => item.Active).ToString("N0");
        counts[2].Text = entries.Count(item => !item.Active).ToString("N0");
        counts[3].Text = CategoryNames().Count.ToString("N0");
        stockFilter.ToolTip = $"{entries.Count(p => p.Active && p.TrackInventory && p.Stock <= p.MinimumStock)} active products need restocking.";

        var query = search.Text.Trim();
        var visible = entries.Where(item =>
            (categories.SelectedIndex <= 0 || CategoryKey(item.Category) == CategoryKey(categories.SelectedItem as string ?? "")) &&
            (status.SelectedIndex <= 0 || item.Active == (status.SelectedIndex == 1)) &&
            MatchesStockFilter(item) &&
            new[] { item.Name, item.Barcode, item.Sku }.Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        var size = (int)(pageSize.SelectedItem ?? 8);
        var pages = Math.Max(1, (visible.Length + size - 1) / size);
        page = Math.Clamp(page, 0, pages - 1);
        var offset = page * size;
        var displayed = visible.Skip(offset).Take(size).ToArray();
        rows.Children.Clear();
        rows.Children.Add(BuildTableHeader(displayed));
        for (var i = 0; i < displayed.Length; i++)
            rows.Children.Add(BuildRow(displayed[i], offset + i + 1));
        if (displayed.Length == 0)
            rows.Children.Add(Text("No matching products", 14, margin: new Thickness(14)));

        pageInfo.Text = displayed.Length == 0 ? "Showing 0 products"
            : $"Showing {offset + 1} – {offset + displayed.Length} of {visible.Length:N0} products";
        paging.Children.Clear();
        AddPage("«", 0, page > 0);
        AddPage("‹", page - 1, page > 0);
        var first = Math.Clamp(page - 2, 0, Math.Max(0, pages - 5));
        for (var index = first; index < Math.Min(first + 5, pages); index++)
            AddPage((index + 1).ToString(), index, true, index == page);
        AddPage("›", page + 1, page + 1 < pages);
        AddPage("»", pages - 1, page + 1 < pages);
    }

}
