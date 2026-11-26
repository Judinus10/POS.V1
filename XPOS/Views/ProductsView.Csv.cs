using Xpos.UI.Models;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly string[] Columns = ["Name", "Barcode", "SKU", "Category", "Unit", "Cost", "Price", "Stock", "Active"];

    private void Import()
    {
        var dialog = new OpenFileDialog { Filter = "CSV files (*.csv)|*.csv" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 20 * 1024 * 1024) throw new InvalidDataException("CSV must be smaller than 20 MB.");
            using var parser = new TextFieldParser(dialog.FileName);
            parser.SetDelimiters(",");
            parser.HasFieldsEnclosedInQuotes = true;
            if (parser.EndOfData || !Columns.SequenceEqual(parser.ReadFields() ?? [], StringComparer.OrdinalIgnoreCase))
            {
                Ui.Notice($"Use the CSV headers: {string.Join(", ", Columns)}.");
                return;
            }
            var imported = new List<ProductRecord>();
            var barcodes = entries.SelectMany(item => new[] { item.Barcode, item.CheckoutBarcode ?? "" }).Where(code => code.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var skus = entries.Where(item => item.Sku.Length > 0).Select(item => item.Sku).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var record = 1;
            while (!parser.EndOfData)
            {
                record++;
                if (record > 10001) throw new InvalidDataException("Import at most 10,000 products per file.");
                var cell = parser.ReadFields() ?? [];
                if (cell.Length != Columns.Length)
                    throw new InvalidDataException($"CSV record {record} must contain {Columns.Length} columns.");
                cell = cell.Select(value => value.Trim()).ToArray();
                if (new[] { 0, 3, 4 }.Any(index => string.IsNullOrWhiteSpace(cell[index])) ||
                    !CsvAmount(cell[5], out var cost) || !CsvAmount(cell[6], out var price) ||
                    !decimal.TryParse(cell[7], NumberStyles.Number, CultureInfo.InvariantCulture, out var stock) ||
                    !bool.TryParse(cell[8], out var active))
                    throw new InvalidDataException($"CSV record {record} contains missing fields, invalid amounts, stock, or status.");
                if ((cell[1].Length > 0 && !barcodes.Add(cell[1])) || (cell[2].Length > 0 && !skus.Add(cell[2])))
                    throw new InvalidDataException($"CSV record {record} has a duplicate barcode or SKU.");
                if (ProductBarcodes.Validate(cell[1]) is string barcodeError) throw new InvalidDataException($"CSV record {record}: {barcodeError}");
                var category = CanonicalCategory(cell[3], imported.Select(item => item.Category));
                if (stock < 0 || stock > 0 && !QuantityRules.Valid(stock, CanonicalUnit(cell[4]))) throw new InvalidDataException($"CSV record {record} has an invalid quantity for its unit.");
                imported.Add(new ProductRecord(Clean(cell[0]), cell[1], cell[2], category, CanonicalUnit(cell[4]), cost, price, stock, active) { CheckoutBarcode = null });
            }
            if (imported.Count > 0 && CommitCatalog(entries.Concat(imported))) ResetPage();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MalformedLineException)
        {
            Ui.Notice($"Could not import the CSV. {error.Message}");
        }
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "products.csv", AddExtension = true };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var lines = entries.Select(item => new[]
            {
                item.Name, item.Barcode, item.Sku, item.Category, item.Unit,
                item.Cost.ToString(CultureInfo.InvariantCulture), item.Price.ToString(CultureInfo.InvariantCulture),
                item.Stock.ToString(CultureInfo.InvariantCulture), item.Active.ToString()
            }).Select(row => string.Join(",", row.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
            File.WriteAllLines(dialog.FileName, lines.Prepend(string.Join(",", Columns)), new UTF8Encoding(true));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Ui.Notice($"Could not export the CSV. {error.Message}");
        }
    }

    private static bool CsvAmount(string text, out decimal value) => decimal.TryParse(text,
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
        CultureInfo.InvariantCulture, out value) && value >= 0;
}
