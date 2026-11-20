namespace Xpos.UI.Models;

public record ProductRecord(string Name, string Barcode, string Sku, string Category, string Unit,
    decimal Cost, decimal Price, decimal Stock, bool Active, int Photo = 0)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? ImagePath { get; init; }
    public string? CheckoutBarcode { get; init; } = Barcode switch
    {
        "8901234560012" => "10005", "8901234560013" => "10002", "8901234560014" => "10009",
        "8901234560015" => "10003", "8901234560016" => "10008", "8901234560017" => "10004",
        "8901234560018" => "10007", _ => null
    };
    public bool TrackInventory { get; init; } = true;
    public int MinimumStock { get; init; } = 5;
}

public record StockMovement(Guid Id, Guid ProductId, DateTimeOffset At, string Operation, decimal QuantityChange,
    decimal PreviousStock, decimal NewStock, string Reason, string Reference, string Operator, Guid OperationId);
public record StockSaleLine(Guid ProductId, decimal Quantity);
public record ProductCatalog(ProductRecord[] Products, string[] Categories)
{
    public long Revision { get; init; }
    public StockMovement[] Movements { get; init; } = [];
}

internal static class InventoryCatalog
{
    internal static string CurrentOperator => System.Windows.Application.Current?.Properties["OperatorName"] as string ?? "Operator";
    internal static string StockState(ProductRecord product) => !product.TrackInventory ? "Not tracked" :
        product.Stock == 0 ? "Out of Stock" : product.Stock <= product.MinimumStock ? "Low Stock" : "In Stock";

    internal static ProductCatalog Read() => LocalPosStore.Read("products", () => new ProductCatalog([], []));

    internal static StockMovement Movement(ProductRecord product, string operation, decimal next, string reason,
        string reference, string actor, Guid operationId) => new(Guid.NewGuid(), product.Id, DateTimeOffset.Now,
            operation, checked(next - product.Stock), product.Stock, next, reason, reference, actor, operationId);

    internal static ProductCatalog Adjust(Guid productId, string operation, decimal quantity, string reason,
        string reference, string actor, decimal expectedStock, Guid operationId) => LocalPosStore.Update(document =>
    {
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
            if (!deductStock || !product.TrackInventory) continue;
            if (quantity > product.Stock) throw new InvalidOperationException($"Only {product.Stock} units of {product.Name} are available.");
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
