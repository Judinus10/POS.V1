using Xpos.Application.Settings;
using Xpos.Application.Security;
using Xpos.UI.Models;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly string CatalogDirectory = App.Backend.DirectoryPath;
    private readonly List<string> extraCategories = [];
    private bool catalogAvailable = true;
    private bool savingCatalog;
    private long catalogRevision;

    private static string Clean(string value) => Regex.Replace(value.Trim(), @"\s+", " ");
    private static string CategoryKey(string value) => Clean(value).ToUpperInvariant();
    private IReadOnlyList<string> CategoryNames() => entries.Select(entry => entry.Category).Concat(extraCategories).Concat(App.Settings.Read().Categories())
        .Where(value => !string.IsNullOrWhiteSpace(value)).GroupBy(CategoryKey)
        .Select(group => group.First()).OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();

    private string CanonicalCategory(string value, IEnumerable<string>? staged = null) => CategoryNames()
        .Concat(staged ?? []).FirstOrDefault(name => CategoryKey(name) == CategoryKey(value)) ?? Clean(value);

    private void LoadCatalog()
    {
        try
        {
            var saved = LocalPosStore.Update(document =>
            {
                var catalog = document.Get("products", () => new ProductCatalog(entries.ToArray(), extraCategories.ToArray()));
                if (catalog.Products == null || catalog.Categories == null || catalog.Movements == null || catalog.Products.Any(entry =>
                    entry == null || entry.Id == Guid.Empty || string.IsNullOrWhiteSpace(entry.Name) || entry.Stock < 0 || entry.MinimumStock < 0 || entry.Cost < 0 || entry.Price < 0 ||
                    entry.Barcode == null || entry.Sku == null || string.IsNullOrWhiteSpace(entry.Category) || string.IsNullOrWhiteSpace(entry.Unit)) ||
                    catalog.Products.Select(entry => entry.Id).Distinct().Count() != catalog.Products.Length)
                    throw new JsonException("The product catalog contains invalid records.");
                if (!document.Contains("products")) document.Set("products", catalog);
                return catalog;
            });
            AcceptCatalog(saved);
            catalogAvailable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            catalogAvailable = false;
            Ui.Notice($"The product catalog could not be loaded. Restore the local POS data before saving. {error.Message}");
        }
    }

    private void AcceptCatalog(ProductCatalog saved)
    {
        entries.Clear();
        entries.AddRange(saved.Products);
        extraCategories.Clear();
        extraCategories.AddRange(saved.Categories.Where(name => !string.IsNullOrWhiteSpace(name)));
        catalogRevision = saved.Revision;
        var imageKeys = saved.Products.Select(item => $"{item.Id}:{item.ImagePath}:{item.Photo}").ToHashSet();
        foreach (var key in imageCache.Keys.Where(key => !imageKeys.Contains(key)).ToArray()) imageCache.Remove(key);
    }

    private string? checkoutCatalogStamp;
    internal void RefreshInventorySnapshot()
    {
        var stamp = LocalPosStore.Stamp;
        if (checkoutCatalogStamp == stamp && catalogAvailable) return;
        LoadCatalog(); if (catalogAvailable) checkoutCatalogStamp = stamp;
    }

    private bool CommitCatalog(IEnumerable<ProductRecord> products, IEnumerable<string>? addedCategories = null)
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.Products)) { Ui.Notice("Product changes require a manager."); return false; }
        if (savingCatalog) return false;
        if (!catalogAvailable) { Ui.Notice("Restore the local POS data before making changes."); return false; }
        savingCatalog = true;
        try
        {
            var next = products.ToArray();
            var names = extraCategories.Concat(addedCategories ?? []).GroupBy(CategoryKey).Select(group => group.First()).ToArray();
            var saved = LocalPosStore.Update(document =>
            {
                var current = document.Get("products", () => new ProductCatalog(entries.ToArray(), extraCategories.ToArray()));
                if (current.Revision != catalogRevision)
                    throw new InvalidOperationException("The catalog changed. Close this dialog and reopen Products before saving again.");
                foreach (var group in next.Where(item => item.Barcode.Length > 0).GroupBy(item => item.Barcode.Trim(), StringComparer.OrdinalIgnoreCase))
                    if (group.Count() > 1) throw new InvalidOperationException("A barcode is already assigned to another product.");
                foreach (var item in next)
                {
                    var previous = current.Products.FirstOrDefault(p => p.Id == item.Id);
                    if ((previous == null || previous.Barcode != item.Barcode) && ProductBarcodes.Validate(item.Barcode) is string error)
                        throw new InvalidOperationException(error);
                }
                var existingIds = current.Products.Select(item => item.Id).ToHashSet();
                var opening = next.Where(item => !existingIds.Contains(item.Id) && item.TrackInventory && item.Stock > 0)
                    .Select(item => InventoryCatalog.Movement(item with { Stock = 0 }, "Stock In", item.Stock,
                        "Opening stock", "", InventoryCatalog.CurrentOperator, Guid.NewGuid())).ToArray();
                var updated = current with { Products = next, Categories = names, Revision = checked(current.Revision + 1), Movements = [.. current.Movements, .. opening] };
                document.Set("products", updated);
                return updated;
            });
            AcceptCatalog(saved);
            RefreshCategories();
            Refresh();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        { Ui.Notice($"Product changes could not be saved. {error.Message}"); return false; }
        finally { savingCatalog = false; }
    }

    private void ToggleStatus(ProductRecord entry)
    {
        var action = entry.Active ? "Deactivate" : "Activate";
        if (MessageBox.Show(Window.GetWindow(this), $"{action} {entry.Name}?", "Product Status",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        CommitCatalog(entries.Select(item => item.Id == entry.Id ? entry with { Active = !entry.Active } : item));
    }

    private void Remove(ProductRecord entry)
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
