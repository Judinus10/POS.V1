using Xpos.Application.Inventory;
using Xpos.Application.Settings;
using Xpos.Application.Security;
using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

internal static class InventoryCatalog
{
    internal static string CurrentOperator => LocalPosStore.CurrentOperator;
    internal static string StockState(ProductRecord product) => !product.TrackInventory ? "Not tracked" :
        product.Stock == 0 ? "Out of Stock" : product.Stock <= product.MinimumStock ? "Low Stock" : "In Stock";

    internal static ProductCatalog Read() => LocalPosStore.Read("products", () => new ProductCatalog([], []));

    internal static ProductCatalog SaveProducts(ProductRecord[] next, string[] categories, long expectedRevision) => LocalPosStore.Update(document =>
    {
        OperationAccess.Require(Permission.Products);
        var current = document.Get("products", () => new ProductCatalog([], []));
        if (current.Revision != expectedRevision) throw new InvalidOperationException("Catalog changed. Reopen Products before saving.");
        InventoryRules.ValidateChanges(current, next, categories);
        var existing = current.Products.Select(p=>p.Id).ToHashSet();
        var opening = next.Where(p=>!existing.Contains(p.Id) && p.Stock>0)
            .Select(p=>Movement(p with { Stock=0 }, "Stock In",p.Stock,"Opening stock","",CurrentOperator,Guid.NewGuid())).ToArray();
        var updated=current with { Products=next, Categories=categories, Revision=checked(current.Revision+1), Movements=[..current.Movements,..opening] };
        document.Set("products",updated);
        return updated;
    });

    internal static ProductCatalog ChangeCategory(string? previous, string? replacement, long expectedRevision) => LocalPosStore.Update(document =>
    {
        OperationAccess.Require(Permission.Products);
        var catalog=document.Get("products",()=>new ProductCatalog([],[]));
        if(catalog.Revision!=expectedRevision) throw new InvalidOperationException("Catalog changed. Reopen Products.");
        var names=catalog.Categories.ToList();
        var settings=document.Contains(SettingsService.Section)?SettingsService.From(document).Categories():[];
        var all=names.Concat(catalog.Products.Select(p=>p.Category)).Concat(settings).ToArray();
        if(previous!=null)
        {
            var key=InventoryRules.Key(previous);
            if(settings.Any(c=>InventoryRules.Key(c)==key)) throw new InvalidOperationException("Remove the configured category suggestion in Settings first.");
            if(!all.Any(c=>InventoryRules.Key(c)==key)) throw new InvalidOperationException("Category no longer exists.");
            if(catalog.Products.Any(p=>InventoryRules.Key(p.Category)==key)) throw new InvalidOperationException("Move all products to another category first, including inactive products.");
            var offers=document.Get("promotions",()=>new PromotionCatalog([], "UTC"));
            if(offers.Offers.Any(o=>o.Rules?.Categories.Any(c=>InventoryRules.Key(c)==key)==true)) throw new InvalidOperationException("This category is referenced by an offer.");
            names.RemoveAll(c=>InventoryRules.Key(c)==key);
        }
        if(replacement!=null)
        {
            replacement=InventoryRules.Clean(replacement);
            if(replacement.Length==0 || replacement.Length>100 || InventoryRules.Key(replacement)=="ALL CATEGORIES" || all.Any(c=>InventoryRules.Key(c)==InventoryRules.Key(replacement) && (previous==null || InventoryRules.Key(c)!=InventoryRules.Key(previous)))) throw new InvalidOperationException("Enter a unique category name (1–100 characters).");
            names.Add(replacement);
        }
        var updated=catalog with { Categories=names.ToArray(),Revision=checked(catalog.Revision+1) };
        document.Set("products",updated); return updated;
    });

    internal static ProductRecord[] LowStock() => Read().Products.Where(p=>p.Active && p.TrackInventory && p.Stock<=p.MinimumStock).OrderBy(p=>p.Stock).ThenBy(p=>p.Name).ToArray();

    internal static StockMovement Movement(ProductRecord product, string operation, decimal next, string reason,
        string reference, string actor, Guid operationId) => new(Guid.NewGuid(), product.Id, DateTimeOffset.Now,
            operation, checked(next - product.Stock), product.Stock, next, reason, reference, actor, operationId);

    internal static ProductCatalog Adjust(Guid productId, string operation, decimal quantity, string reason,
        string reference, string actor, decimal expectedStock, Guid operationId) => LocalPosStore.Update(document =>
    {
        OperationAccess.Require(Permission.Products);
        OperationAccess.RequireActor(actor);
        if (operationId == Guid.Empty) throw new InvalidOperationException("Missing stock operation identifier.");
        var catalog = document.Get("products", () => new ProductCatalog([], []));
        var repeated = catalog.Movements.FirstOrDefault(item => item.OperationId == operationId);
        if (repeated != null)
        {
            var requestedChange = operation == "Stock Correction" ? quantity - expectedStock : operation == "Stock Out" ? -quantity : quantity;
            if (repeated.ProductId != productId || repeated.Operation != operation || repeated.QuantityChange != requestedChange ||
                repeated.Reason != reason || repeated.Reference != reference || repeated.Operator != actor)
                throw new InvalidOperationException("This adjustment was already saved with different values. Reopen the adjustment dialog.");
            return catalog;
        }
        var product = catalog.Products.FirstOrDefault(item => item.Id == productId)
            ?? throw new InvalidOperationException("The product no longer exists.");
        if (!product.TrackInventory) throw new InvalidOperationException("Enable stock tracking for this product before adjusting stock.");
        if (product.Stock != expectedStock) throw new InvalidOperationException("Stock changed while this dialog was open. Reopen the adjustment and confirm the updated count.");
        if (quantity < 0 || quantity > 0 && !QuantityRules.Valid(quantity, product.Unit) || (operation != "Stock Correction" && quantity == 0))
            throw new InvalidOperationException("Enter a valid nonnegative quantity for this product unit.");
        if (operation != "Stock In" && string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Choose a reason for this operation.");
        var next = operation switch
        {
            "Stock In" => checked(product.Stock + quantity),
            "Stock Out" => checked(product.Stock - quantity),
            "Stock Correction" => quantity,
            _ => throw new InvalidOperationException("Choose a stock operation.")
        };
        if (next < 0) throw new InvalidOperationException("Stock Out cannot exceed the available stock.");
        if (!InventoryRules.ValidStock(next, product.Unit)) throw new InvalidOperationException("Resulting stock exceeds the allowed quantity or precision.");
        if (next == product.Stock) throw new InvalidOperationException("This adjustment would not change stock.");
        var movement = Movement(product, operation, next, reason, reference, actor, operationId);
        var updated = catalog with
        {
            Products = catalog.Products.Select(item => item.Id == productId ? item with { Stock = next } : item).ToArray(),
            Revision = checked(catalog.Revision + 1), Movements = [.. catalog.Movements, movement]
        };
        document.Set("products", updated);
        return updated;
    });

    internal static void ApplySale(PosDocument document, IReadOnlyList<StockSaleLine> lines, string receipt,
        string actor, Guid operationId, bool deductStock)
    {
        if (lines.Count == 0) return;
        var catalog = document.Get("products", () => new ProductCatalog([], []));
        var products = catalog.Products.ToDictionary(item => item.Id);
        var movements = new List<StockMovement>();
        foreach (var line in lines.GroupBy(item => item.ProductId))
        {
            var quantity = checked(line.Sum(item => item.Quantity));
            if (quantity <= 0) throw new InvalidOperationException("Sale quantities must be positive.");
            if (!products.TryGetValue(line.Key, out var product) || !product.Active)
                throw new InvalidOperationException("A product is no longer available. Review the cart.");
            if (!QuantityRules.Valid(quantity, product.Unit)) throw new InvalidOperationException("Invalid quantity for this product unit.");
            if (!product.TrackInventory) continue;
            var checkStock = document.Contains(SettingsService.Section) ? SettingsService.From(document).TrackStock() : deductStock;
            if ((checkStock || deductStock) && quantity > product.Stock) throw new InvalidOperationException($"Only {product.Stock} units of {product.Name} are available.");
            if (!deductStock) continue;
            var next = checked(product.Stock - quantity);
            movements.Add(Movement(product, "Sale", next, "Checkout sale", receipt, actor, operationId));
            products[line.Key] = product with { Stock = next };
        }
        if (movements.Count == 0) return;
        document.Set("products", catalog with
        {
            Products = catalog.Products.Select(item => products[item.Id]).ToArray(),
            Movements = [.. catalog.Movements, .. movements], Revision = checked(catalog.Revision + 1)
        });
    }
}
