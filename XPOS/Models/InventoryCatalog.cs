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

    internal static StockMovement Movement(ProductRecord product, string operation, decimal next, string reason,
        string reference, string actor, Guid operationId) => new(Guid.NewGuid(), product.Id, DateTimeOffset.Now,
            operation, checked(next - product.Stock), product.Stock, next, reason, reference, actor, operationId);

    internal static ProductCatalog Adjust(Guid productId, string operation, decimal quantity, string reason,
        string reference, string actor, decimal expectedStock, Guid operationId) => LocalPosStore.Update(document =>
    {
        OperationAccess.Require(Permission.Products);
        OperationAccess.RequireActor(actor);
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
