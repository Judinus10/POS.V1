using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private IReadOnlyList<CheckoutInventoryItem> inventoryItems = [];
    private bool inventoryCatalogAvailable;
    private bool inventoryTracking;
    private bool inventorySettingsAvailable = true;

    private void RefreshInventoryContext()
    {
        try
        {
            inventoryItems = InventoryCatalog.Read().Products.Select(entry => new CheckoutInventoryItem(entry.Barcode, entry.Name, entry.Category, entry.Unit,
                entry.Price, entry.Stock, entry.Active) { Image=ProductsView.ProductImage(entry), TrackInventory=entry.TrackInventory, Id=entry.Id, CheckoutBarcode=entry.CheckoutBarcode }).ToArray();
            inventoryCatalogAvailable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { inventoryItems = []; inventoryCatalogAvailable = false; }
        PopulateCategories();
        var path = Path.Combine(App.Backend.DirectoryPath, "settings.json");
        try
        {
            inventoryTracking = false;
            if (File.Exists(path))
            {
                using var settings = JsonDocument.Parse(File.ReadAllText(path));
                inventoryTracking = settings.RootElement.TryGetProperty("Stock", out var stock) &&
                    stock.ValueKind == JsonValueKind.True;
            }
            inventorySettingsAvailable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            inventorySettingsAvailable = false;
        }
    }

    private IReadOnlyList<CheckoutInventoryItem> InventoryItems() => inventoryItems;

    private CheckoutInventoryItem? InventoryFor(Product product) => InventoryItems()
        .FirstOrDefault(item => CheckoutKey(item) == product.Barcode) ?? InventoryItems()
        .FirstOrDefault(item => item.Barcode.Length > 0 && item.Barcode == product.Barcode) ?? InventoryItems()
        .FirstOrDefault(item => string.Equals(item.Name, product.Name, StringComparison.OrdinalIgnoreCase));

    private static string CheckoutKey(CheckoutInventoryItem item) =>
        item.CheckoutBarcode ?? "product-" + item.Id.ToString("N");

    private IEnumerable<Product> BaseCatalog()
    {
        var current = InventoryItems();
        if (!App.Backend.DemoEnabled) return current.Select(CanonicalProduct);
        var managedKeys = current.Select(CheckoutKey).ToHashSet(StringComparer.Ordinal);
        return current.Select(CanonicalProduct).Concat(Tiles.Select(tile => tile.Product)
            .Concat(Samples.Products).Where(product => !managedKeys.Contains(product.Barcode)))
            .DistinctBy(product => product.Barcode);
    }

    private Product CanonicalProduct(CheckoutInventoryItem item) =>
        new(CheckoutKey(item), item.Name, item.Category, item.Price);

    private bool CanSetProductQuantity(Product product, decimal quantity)
    {
        if (!inventorySettingsAvailable || !inventoryCatalogAvailable)
        {
            Ui.Notice("Inventory settings or product data could not be loaded. Reopen Checkout and try again.");
            return false;
        }
        if (!QuantityRules.Valid(quantity, InventoryFor(product)?.Unit ?? "Piece"))
        {
            Ui.Notice("Enter a positive quantity valid for this product unit (up to three decimal places for kg, g, L or ml).");
            return false;
        }
        var stock = InventoryFor(product);
        if (stock is { Active: false })
        {
            Ui.Notice("This product is unavailable.");
            return false;
        }
        if (!inventoryTracking || stock == null || !stock.TrackInventory) return true;
        if (quantity > stock.Stock)
        {
            Ui.Notice(stock.Stock <= 0 ? "Out of Stock" : $"Only {stock.Stock} units are available.");
            return false;
        }
        return true;
    }
}
