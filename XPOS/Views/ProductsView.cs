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
    private record Entry(string Name, string Barcode, string Sku, string Category, string Unit,
        decimal Cost, decimal Price, int Stock, bool Active, int Photo = 0);

    private readonly List<Entry> entries =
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
    private readonly ComboBox pageSize = new() { ItemsSource = new[] { 8, 16, 24 }, SelectedIndex = 0 };
    private readonly StackPanel rows = new();
    private readonly StackPanel paging = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock pageInfo = new();
    private readonly TextBlock[] counts = [new(), new(), new(), new()];
    private readonly BitmapImage reference = new(new Uri("pack://application:,,,/Assets/ProductsReference.png"));
    private int page;
    private string? selectedBarcode = "8901234560012";

    public IReadOnlyList<string> ProductNames => entries.Where(item => item.Active).Select(item => item.Name).Distinct().ToArray();

    public ProductsView()
    {
        Content = Build();
        RefreshCategories();
        search.TextChanged += (_, _) => ResetPage();
        categories.SelectionChanged += (_, _) => ResetPage();
        status.SelectionChanged += (_, _) => ResetPage();
        pageSize.SelectionChanged += (_, _) => ResetPage();
        Refresh();
    }

    private void ResetPage()
    {
        page = 0;
        Refresh();
    }

    private void RefreshCategories()
    {
        var current = categories.SelectedItem as string;
        var names = new[] { "All Categories" }.Concat(entries.Select(item => item.Category).Distinct().Order()).ToArray();
        categories.ItemsSource = names;
        categories.SelectedItem = names.Contains(current) ? current : names[0];
    }

    private void Refresh()
    {
        counts[0].Text = entries.Count.ToString("N0");
        counts[1].Text = entries.Count(item => item.Active).ToString("N0");
        counts[2].Text = entries.Count(item => !item.Active).ToString("N0");
        counts[3].Text = entries.Select(item => item.Category).Distinct().Count().ToString("N0");

        var query = search.Text.Trim();
        var visible = entries.Where(item =>
            (categories.SelectedIndex <= 0 || item.Category == categories.SelectedItem as string) &&
            (status.SelectedIndex <= 0 || item.Active == (status.SelectedIndex == 1)) &&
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

    private void Edit(Entry? existing)
    {
        var form = new StackPanel();
        var name = Ui.Field(form, "Product name", existing?.Name ?? "");
        var barcode = Ui.Field(form, "Barcode", existing?.Barcode ?? "");
        var sku = Ui.Field(form, "SKU", existing?.Sku ?? "");
        var group = Ui.Field(form, "Category", existing?.Category ?? "");
        var unit = Ui.Field(form, "Unit", existing?.Unit ?? "Pack");
        var numbers = GridOf(1, 1, 1);
        form.Children.Add(numbers);
        TextBox Number(string label, string value, int position)
        {
            var field = new StackPanel();
            Place(numbers, field, position);
            return Ui.Field(field, label, value);
        }
        var cost = Number("Cost (LKR)", existing?.Cost.ToString(CultureInfo.InvariantCulture) ?? "0", 0);
        var price = Number("Price (LKR)", existing?.Price.ToString(CultureInfo.InvariantCulture) ?? "0", 1);
        var stock = Number("Stock", existing?.Stock.ToString() ?? "0", 2);
        var active = new CheckBox { Content = "Active", IsChecked = existing?.Active ?? true };
        form.Children.Add(active);

        Dialog(existing is null ? "Add Product" : "Edit Product", form, "Save Product", () =>
        {
            var code = barcode.Text.Trim();
            if (new[] { name.Text, code, group.Text, unit.Text }.Any(string.IsNullOrWhiteSpace) ||
                entries.Any(item => item != existing && item.Barcode == code) ||
                !Amount(cost.Text, out var parsedCost) || !Amount(price.Text, out var parsedPrice) ||
                !int.TryParse(stock.Text, out var parsedStock) || parsedStock < 0)
            {
                Ui.Notice("Enter a name, unique barcode, category, unit, and valid nonnegative amounts.");
                return false;
            }
            var entry = new Entry(name.Text.Trim(), code, sku.Text.Trim(), group.Text.Trim(), unit.Text.Trim(),
                parsedCost, parsedPrice, parsedStock, active.IsChecked == true, existing?.Photo ?? 0);
            if (existing is null)
                entries.Add(entry);
            else
            {
                entries[entries.IndexOf(existing)] = entry;
                if (checkedRows.Remove(existing.Barcode))
                    checkedRows.Add(code);
            }
            selectedBarcode = code;
            RefreshCategories();
            ResetPage();
            return true;
        });
    }

    private void Remove(Entry entry)
    {
        if (MessageBox.Show(Window.GetWindow(this), $"Delete {entry.Name}?", "Delete Product",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        entries.Remove(entry);
        checkedRows.Remove(entry.Barcode);
        RefreshCategories();
        Refresh();
    }

    private void ToggleStatus(Entry entry)
    {
        entries[entries.IndexOf(entry)] = entry with { Active = !entry.Active };
        Refresh();
    }

    private static readonly string[] Columns =
        ["Name", "Barcode", "SKU", "Category", "Unit", "Cost", "Price", "Stock", "Active"];

    private void Import()
    {
        var dialog = new OpenFileDialog { Filter = "CSV files (*.csv)|*.csv" };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            using var parser = new TextFieldParser(dialog.FileName);
            parser.SetDelimiters(",");
            if (parser.EndOfData || !Columns.SequenceEqual(parser.ReadFields() ?? [], StringComparer.OrdinalIgnoreCase))
            {
                Ui.Notice($"Use the CSV headers: {string.Join(", ", Columns)}.");
                return;
            }

            var imported = new List<Entry>();
            var barcodes = entries.Select(item => item.Barcode).ToHashSet();
            var row = 1;
            while (!parser.EndOfData)
            {
                row++;
                var cell = parser.ReadFields() ?? [];
                if (cell.Length != Columns.Length || new[] { 0, 1, 3, 4 }.Any(i => string.IsNullOrWhiteSpace(cell[i])) ||
                    !barcodes.Add(cell[1]) || !Amount(cell[5], out var cost) || !Amount(cell[6], out var price) ||
                    !int.TryParse(cell[7], out var stock) || stock < 0 || !bool.TryParse(cell[8], out var active))
                {
                    Ui.Notice($"CSV record {row} has invalid fields or a duplicate barcode.");
                    return;
                }
                imported.Add(new(cell[0], cell[1], cell[2], cell[3], cell[4], cost, price, stock, active));
            }
            entries.AddRange(imported);
            RefreshCategories();
            ResetPage();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MalformedLineException)
        {
            Ui.Notice($"Could not read the CSV. {error.Message}");
        }
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "products.csv", AddExtension = true };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var output = entries.Select(item => new[]
            {
                item.Name, item.Barcode, item.Sku, item.Category, item.Unit,
                item.Cost.ToString(CultureInfo.InvariantCulture), item.Price.ToString(CultureInfo.InvariantCulture),
                item.Stock.ToString(CultureInfo.InvariantCulture), item.Active.ToString()
            }).Select(row => string.Join(",", row.Select(value => $"\"{value.Replace("\"", "\"\"")}\"")));
            File.WriteAllLines(dialog.FileName, output.Prepend(string.Join(",", Columns)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Ui.Notice($"Could not write the CSV. {error.Message}");
        }
    }

    private static bool Amount(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture, out value) && value >= 0;
}
