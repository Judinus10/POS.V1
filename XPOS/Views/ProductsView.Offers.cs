using System.Windows;
using System.Windows.Media;

namespace Xpos.UI.Views;

internal sealed record OfferProduct(string Name, string Barcode, string Sku, decimal Price, bool Active, ImageSource? Image)
{
    public override string ToString() => Name;
}

public partial class ProductsView
{
    internal IReadOnlyList<OfferProduct> OfferProducts => entries.Select(entry =>
    {
        ImageSource? image = null;
        if (entry.Photo > 0)
        {
            var brush = new ImageBrush(reference)
            {
                Viewbox = new Rect(347d / 1585, (407d + (entry.Photo - 1) * 59) / 992, 76d / 1585, 55d / 992),
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Stretch = Stretch.Uniform
            };
            var square = new RectangleGeometry(new Rect(0, 0, 55, 43));
            image = new DrawingImage(new GeometryDrawing(brush, null, square));
        }
        return new OfferProduct(entry.Name, entry.Barcode, entry.Sku, entry.Price, entry.Active, image);
    }).ToArray();
}
