using System.Windows.Media;
namespace Xpos.UI.Views;
internal sealed record OfferProduct(string Name, string Barcode, string Sku, decimal Price, bool Active, ImageSource? Image)
{
    public Guid Id { get; init; }
    public decimal Stock { get; init; }
    public bool TrackInventory { get; init; }
    public override string ToString() => $"{Name} · LKR {Price:N2} · {(TrackInventory ? $"Stock: {Stock}" : "Not tracked")}";
}
public partial class ProductsView
{
    internal IReadOnlyList<OfferProduct> OfferProducts
    {
        get
        {
            LoadCatalog();
            return entries.Select(p => new OfferProduct(p.Name, p.Barcode, p.Sku, p.Price, p.Active, ProductImage(p))
                { Id = p.Id, Stock = p.Stock, TrackInventory = p.TrackInventory }).ToArray();
        }
    }
}
