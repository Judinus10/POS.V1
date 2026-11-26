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

