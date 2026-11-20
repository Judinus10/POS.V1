using Xpos.UI.Models;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private const double Mm = 96d / 25.4;
    private static DrawingImage BarcodeArtwork(string code)
    {
        var bits = ProductBarcodes.Encode(code);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, bits.Width, 50));
            for (var x = 0; x < bits.Width; x++)
                if (bits[x, 0]) dc.DrawRectangle(Brushes.Black, null, new Rect(x, 0, 1, 50));
        }
        var image = new DrawingImage(drawing); image.Freeze(); return image;
    }

    // One physical label per page. Vector bars and quiet zones are shared by print and preview.
    private static FixedPage CreateBarcodeLabel(ProductRecord product, BarcodeLabelSettings options)
    {
        var width = (options.Landscape ? options.Height : options.Width) * Mm;
        var height = (options.Landscape ? options.Width : options.Height) * Mm;
        var bits = ProductBarcodes.Encode(product.Barcode);
        const double inset = 2 * Mm;
        if ((width - inset * 2) / bits.Width < .19 * Mm)
            throw new ArgumentException($"{product.Name}: label is too narrow for this barcode. Choose a wider size or shorter barcode.");
        var page = new FixedPage { Width = width, Height = height, Background = Brushes.White };
        var grid = new Grid { Width = width - inset * 2, Height = height - inset * 2 };
        FixedPage.SetLeft(grid, inset); FixedPage.SetTop(grid, inset); page.Children.Add(grid);
        void AddText(string value, double size, bool bold = false, bool wrap = false)
        {
            var text = new TextBlock { Text = value, FontFamily = new FontFamily("Segoe UI"), FontSize = size,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextAlignment = TextAlignment.Center,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = size * 1.25, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            if (wrap) text.MaxHeight = size * 2.5;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(text, grid.RowDefinitions.Count - 1); grid.Children.Add(text);
        }
        if (options.Name) AddText(product.Name, 9, true, true);
        var barcodeRow = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 8 * Mm });
        var art = new Image { Source = BarcodeArtwork(product.Barcode), Stretch = Stretch.Fill, Margin = new Thickness(0, 2, 0, 2) };
        Grid.SetRow(art, barcodeRow); grid.Children.Add(art);
        if (options.Number) AddText(product.Barcode, 8);
        if (options.Price) AddText($"LKR {product.Price.ToString("N2", CultureInfo.InvariantCulture)}", 10, true);
        if (options.Sku && product.Sku.Length > 0) AddText("SKU: " + product.Sku, 8, wrap: true);
        page.Measure(new Size(width, height)); page.Arrange(new Rect(0, 0, width, height)); page.UpdateLayout();
        if (grid.DesiredSize.Height > height - inset * 2 + .5)
            throw new ArgumentException($"{product.Name}: content does not fit. Increase label height or hide optional text.");
        return page;
    }

    private sealed class BarcodePaginator((ProductRecord Product, int Quantity)[] items, BarcodeLabelSettings options) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;
        public override int PageCount => items.Sum(item => item.Quantity);
        public override Size PageSize { get; set; } = new((options.Landscape ? options.Height : options.Width) * Mm,
            (options.Landscape ? options.Width : options.Height) * Mm);
        public override IDocumentPaginatorSource Source => null!;
        public override DocumentPage GetPage(int pageNumber)
        {
            if (pageNumber < 0 || pageNumber >= PageCount) return DocumentPage.Missing;
            foreach (var item in items)
            {
                if (pageNumber < item.Quantity) return new DocumentPage(CreateBarcodeLabel(item.Product, options), PageSize,
                    new Rect(PageSize), new Rect(PageSize));
                pageNumber -= item.Quantity;
            }
            return DocumentPage.Missing;
        }
    }
}
