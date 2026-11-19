using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly string CatalogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS");
    private static readonly string CatalogPath = Path.Combine(CatalogDirectory, "products.json");
    private record CatalogFile(Entry[] Products, string[] Categories);
    private readonly List<string> extraCategories = [];
    private bool catalogAvailable = true;
    private bool savingCatalog;

    private static string? LegacyCheckoutBarcode(string barcode) => barcode switch
    {
        "8901234560012" => "10005", "8901234560013" => "10002", "8901234560014" => "10009",
        "8901234560015" => "10003", "8901234560016" => "10008", "8901234560017" => "10004",
        "8901234560018" => "10007", _ => null
    };

    private static string Clean(string value) => Regex.Replace(value.Trim(), @"\s+", " ");
    private static string CategoryKey(string value) => Clean(value).ToUpperInvariant();
    private IReadOnlyList<string> CategoryNames() => entries.Select(entry => entry.Category).Concat(extraCategories)
        .Where(value => !string.IsNullOrWhiteSpace(value)).GroupBy(CategoryKey)
        .Select(group => group.First()).OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();

    private string CanonicalCategory(string value, IEnumerable<string>? staged = null) => CategoryNames()
        .Concat(staged ?? []).FirstOrDefault(name => CategoryKey(name) == CategoryKey(value)) ?? Clean(value);

    private void LoadCatalog()
    {
        if (!File.Exists(CatalogPath)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(CatalogPath))
                ?? throw new JsonException("The product catalog is empty.");
            if (saved.Products == null || saved.Categories == null || saved.Products.Any(entry =>
                entry == null || entry.Id == Guid.Empty || string.IsNullOrWhiteSpace(entry.Name) ||
                entry.Barcode == null || entry.Sku == null || string.IsNullOrWhiteSpace(entry.Category) ||
                string.IsNullOrWhiteSpace(entry.Unit) || entry.Stock < 0 || entry.Cost < 0 || entry.Price < 0) ||
                saved.Products.Select(entry => entry.Id).Distinct().Count() != saved.Products.Length)
                throw new JsonException("The product catalog contains invalid records.");
            entries.Clear();
            entries.AddRange(saved.Products);
            extraCategories.AddRange(saved.Categories.Where(name => !string.IsNullOrWhiteSpace(name)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            catalogAvailable = false;
            Ui.Notice($"The saved product catalog could not be loaded. Restore products.json before saving. {error.Message}");
        }
    }

    private bool CommitCatalog(IEnumerable<Entry> products, IEnumerable<string>? addedCategories = null)
    {
        if (savingCatalog) return false;
        if (!catalogAvailable)
        {
            Ui.Notice("Restore the saved product catalog before making changes.");
            return false;
        }
        savingCatalog = true;
        var temporary = CatalogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var next = products.ToArray();
            var categoryList = extraCategories.Concat(addedCategories ?? []).GroupBy(CategoryKey)
                .Select(group => group.First()).ToArray();
            Directory.CreateDirectory(CatalogDirectory);
            File.WriteAllText(temporary, JsonSerializer.Serialize(new CatalogFile(next, categoryList)));
            File.Move(temporary, CatalogPath, overwrite: true);
            imageCache.Clear();
            entries.Clear();
            entries.AddRange(next);
            extraCategories.Clear();
            extraCategories.AddRange(categoryList);
            RefreshCategories();
            Refresh();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Ui.Notice($"Product changes could not be saved. {error.Message}");
            return false;
        }
        finally
        {
            savingCatalog = false;
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private void ToggleStatus(Entry entry)
    {
        var action = entry.Active ? "Deactivate" : "Activate";
        if (MessageBox.Show(Window.GetWindow(this), $"{action} {entry.Name}?", "Product Status",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        CommitCatalog(entries.Select(item => item.Id == entry.Id ? entry with { Active = !entry.Active } : item));
    }

    private void Remove(Entry entry)
    {
        if (!entry.Active)
        {
            Ui.Notice("This product is already inactive and retained for historical records.");
            return;
        }
        if (MessageBox.Show(Window.GetWindow(this),
            $"Deactivate {entry.Name}? Product records are retained because the current application has no complete sales-reference index.",
            "Delete Product Safely", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        CommitCatalog(entries.Select(item => item.Id == entry.Id ? entry with { Active = false } : item));
    }
}
