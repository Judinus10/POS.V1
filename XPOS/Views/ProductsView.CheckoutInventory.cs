using Xpos.UI.Models;
using System.Windows.Media;

namespace Xpos.UI.Views;

internal sealed record CheckoutInventoryItem(
    string Barcode, string Name, string Category, string Unit, decimal Price, decimal Stock, bool Active)
{
    public ImageSource? Image { get; init; }
    public bool TrackInventory { get; init; } = true;
    public Guid Id { get; init; }
    public string? CheckoutBarcode { get; init; }
}

public partial class ProductsView
{
    // Expose the current catalog without changing its stock or pricing data.
    internal IReadOnlyList<CheckoutInventoryItem> CheckoutInventory => entries.Select(entry =>
        new CheckoutInventoryItem(entry.Barcode, entry.Name, entry.Category, entry.Unit,
            entry.Price, entry.Stock, entry.Active) { Image = ProductImage(entry), TrackInventory = entry.TrackInventory, Id = entry.Id, CheckoutBarcode = entry.CheckoutBarcode }).ToArray();
}
