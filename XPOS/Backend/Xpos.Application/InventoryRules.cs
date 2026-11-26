using System.Text.RegularExpressions;
using Xpos.UI.Models;

namespace Xpos.Application.Inventory;

public static class InventoryRules
{
    public static string Clean(string value) => Regex.Replace(value.Trim(), @"\s+", " ");
    public static string Key(string value) => Clean(value).ToUpperInvariant();
    public static string? BarcodeError(string code)
    {
        if (code.Length==0) return null;
        if (code.Length>48 || code.Any(c=>c<32 || c>126) || code!=code.Trim()) return "Use 1–48 printable ASCII characters without surrounding spaces.";
        if (code.Length==13 && code.All(c=>c is >= '0' and <= '9'))
        {
            var sum=Enumerable.Range(0,12).Sum(i=>(code[i]-'0')*(i%2==0?1:3));
            if ((10-sum%10)%10!=code[12]-'0') return "Invalid EAN-13 check digit. Check the manufacturer barcode.";
        }
        return null;
    }
    public static bool ValidStock(decimal value,string unit) => value==0 || QuantityRules.Valid(value,unit);
    public static void ValidateChanges(ProductCatalog current, ProductRecord[] products,string[] categories)
    {
        var prior=current.Products.ToDictionary(p=>p.Id);
        if (products.Any(p=>p.Id==Guid.Empty) || products.Select(p=>p.Id).Distinct().Count()!=products.Length || prior.Keys.Except(products.Select(p=>p.Id)).Any()) throw new InvalidOperationException("Retain product IDs; deactivate instead of deleting.");
        var barcodes=new Dictionary<string,Guid>(StringComparer.OrdinalIgnoreCase);
        var skus=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in products)
        {
            prior.TryGetValue(p.Id,out var old);
            if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Category) || string.IsNullOrWhiteSpace(p.Unit) || p.Cost<0 || p.Price<0 || p.Stock<0 || p.MinimumStock<0 || p.Barcode==null || p.Sku==null) throw new InvalidOperationException("Invalid product fields: "+p.Name);
            if (p.Sku.Length>0 && !skus.Add(p.Sku.Trim())) throw new InvalidOperationException("Duplicate SKU: "+p.Sku);
            foreach(var code in new[]{p.Barcode,p.CheckoutBarcode}.Where(c=>!string.IsNullOrWhiteSpace(c)))
            { if(barcodes.TryGetValue(code!.Trim(),out var id) && id!=p.Id) throw new InvalidOperationException("Duplicate barcode: "+code); barcodes[code.Trim()]=p.Id; }
            if (old==p) continue; // Preserve legacy demo barcodes and identifiers until edited.
            if (Key(p.Category)=="ALL CATEGORIES") throw new InvalidOperationException("All Categories is a reserved filter name.");
            if (p.Name.Length>200 || p.Category.Length>100 || p.Unit.Length>40 || p.Sku.Length>80 || p.Barcode.Length>48) throw new InvalidOperationException("Product field exceeds allowed length.");
            if ((old==null || old.Barcode!=p.Barcode) && BarcodeError(p.Barcode) is string error) throw new InvalidOperationException(error);
            if (old!=null && old.CheckoutBarcode!=p.CheckoutBarcode || old==null && p.CheckoutBarcode!=null) throw new InvalidOperationException("Internal checkout identifiers cannot be edited.");
            if (!ValidStock(p.Stock,p.Unit)) throw new InvalidOperationException("Invalid stock quantity for "+p.Name);
            if (old!=null && old.Stock!=p.Stock) throw new InvalidOperationException("Use Stock Adjustment to change stock.");
            if (old!=null && old.Stock!=0 && !string.Equals(old.Unit,p.Unit,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Correct stock to zero before changing its unit.");
        }
        if (categories.Any(c=>string.IsNullOrWhiteSpace(c) || c.Length>100 || Key(c)=="ALL CATEGORIES") || categories.Select(Key).Distinct().Count()!=categories.Length) throw new InvalidOperationException("Invalid or duplicate categories.");
    }
}
