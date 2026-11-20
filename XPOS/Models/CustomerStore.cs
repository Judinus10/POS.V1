using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

public enum PosPlan { Starter, Business, Advanced }

public record Customer(Guid Id, string Name, string Phone, string Email, string Notes, bool AllowMessages)
{
    public bool Active { get; init; } = true;
    public DateTime? JoinedAt { get; init; }

    public override string ToString() => $"{Name}  ·  {Phone}";
}

public record CustomerPurchase(Guid CustomerId, string Receipt, DateTime At, decimal Total, int Points, string Items)
{
    public int? ItemCount { get; init; }
}
public record CustomerMessageDraft(DateTime At, string Channel, string Recipient);
public record CompletedSaleOperation(Guid Id, int Receipt, string Fingerprint);
public record CustomerData(Customer[] Customers, CustomerPurchase[] Purchases, decimal SpendPerPoint, int NextReceipt)
{
    public CompletedSaleOperation[] CompletedSales { get; init; } = [];
    public bool SampleDataAdded { get; init; }
    public bool LoyaltyEnabled { get; init; } = true;
    public bool RoundPointsToNearest { get; init; }
    public CustomerMessageDraft[] MessageDrafts { get; init; } = [];
}

public sealed class CustomerStore
{
    private CustomerData data = new([], [], 100m, 1249);
    private bool loaded;
    private bool failed;
    public event Action? Changed;
    public CustomerData Data
    {
        get
        {
            EnsureLoaded();
            try { data = LocalPosStore.Read("customers", () => data); failed = false; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failed = true; }
            return data;
        }
    }
    public bool IsAvailable { get { _ = Data; return !failed; } }

    private void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            data = LocalPosStore.Update(document =>
            {
                var current = document.Get("customers", () => data);
                if (!current.SampleDataAdded && current.Customers.Length == 0 && current.Purchases.Length == 0)
                    current = CreateSampleData(current);
                if (!document.Contains("customers") || current.SampleDataAdded != document.Get("customers", () => data).SampleDataAdded)
                    document.Set("customers", current);
                return current;
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failed = true; }
    }

    private void Change(Func<CustomerData, CustomerData> change)
    {
        EnsureLoaded();
        data = LocalPosStore.Update(document =>
        {
            var current = document.Get("customers", () => data);
            var updated = change(current);
            document.Set("customers", updated);
            return updated;
        });
        failed = false;
        Changed?.Invoke();
    }

    public void SaveCustomer(Customer customer) => Change(current =>
    {
        if (current.Customers.Any(item => item.Id != customer.Id && Digits(item.Phone) == Digits(customer.Phone) && Digits(customer.Phone).Length > 0))
            throw new InvalidOperationException("That phone number is already assigned to a customer.");
        return current with { Customers = current.Customers.Any(item => item.Id == customer.Id)
            ? current.Customers.Select(item => item.Id == customer.Id ? customer : item).ToArray()
            : [.. current.Customers, customer] };
    });

    public void SetSpendPerPoint(decimal amount) => SetLoyalty(amount > 0, amount, Data.RoundPointsToNearest);
    public void SetLoyalty(bool enabled, decimal amount, bool roundToNearest)
    {
        if (amount < 0 || (enabled && amount == 0)) throw new InvalidOperationException("Enter an amount greater than zero to enable points.");
        Change(current => current with { SpendPerPoint = amount, LoyaltyEnabled = enabled, RoundPointsToNearest = roundToNearest });
    }
    public void RecordMessageDraft(string channel, string recipient) => Change(current => current with
        { MessageDrafts = [.. current.MessageDrafts, new CustomerMessageDraft(DateTime.Now, channel, recipient)] });

    public int CompleteSale(Guid? customer, decimal total, string items, int? itemCount = null,
        IReadOnlyList<StockSaleLine>? stockLines = null, Guid? operationId = null, bool applyInventory = true)
    {
        EnsureLoaded();
        if (total < 0) throw new InvalidOperationException("Sale total cannot be negative.");
        var operation = operationId ?? Guid.NewGuid();
        var lines = stockLines?.OrderBy(line => line.ProductId).ToArray() ?? [];
        var payload = JsonSerializer.Serialize(new { customer, total, items, itemCount, lines, applyInventory });
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)));
        var result = LocalPosStore.Update(document =>
        {
            var current = document.Get("customers", () => data);
            var repeated = current.CompletedSales.FirstOrDefault(sale => sale.Id == operation);
            if (repeated != null)
            {
                if (repeated.Fingerprint != fingerprint) throw new InvalidOperationException("This sale was already saved with different contents. Start a new bill.");
                return (Receipt: repeated.Receipt, Data: current);
            }
            var receipt = current.NextReceipt;
            var purchases = current.Purchases;
            if (customer is Guid id)
            {
                if (!current.Customers.Any(item => item.Id == id)) throw new InvalidOperationException("Select an existing customer.");
                var earned = current.LoyaltyEnabled && current.SpendPerPoint > 0 ? total / current.SpendPerPoint : 0;
                var points = checked((int)(current.RoundPointsToNearest ? decimal.Round(earned, 0, MidpointRounding.AwayFromZero) : decimal.Floor(earned)));
                purchases = [.. purchases, new CustomerPurchase(id, $"RCP-{receipt:D6}", DateTime.Now, total, points, items) { ItemCount = itemCount }];
            }
            InventoryCatalog.ApplySale(document, lines, $"RCP-{receipt:D6}", InventoryCatalog.CurrentOperator, operation, applyInventory);
            var updated = current with { Purchases = purchases, NextReceipt = checked(receipt + 1),
                CompletedSales = [.. current.CompletedSales, new CompletedSaleOperation(operation, receipt, fingerprint)] };
            document.Set("customers", updated);
            return (Receipt: receipt, Data: updated);
        });
        data = result.Data;
        failed = false;
        if (customer.HasValue) Changed?.Invoke();
        return result.Receipt;
    }

    private static CustomerData CreateSampleData(CustomerData current)
    {
        Customer[] people =
        [
            new Customer(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "S. Praveen", "+94000000001", "customer01@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-120) },
            new Customer(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "Nirmala Perera", "+94000000002", "customer02@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-123) },
            new Customer(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "K. Ajith", "+94000000003", "customer03@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-126) },
            new Customer(new Guid("800adf0b-c8b3-5bcf-bfbe-f737200de41d"), "Devika S.", "+94000000004", "customer04@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-129) },
            new Customer(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "R. Pathmanathan", "+94000000005", "customer05@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-132) },
            new Customer(new Guid("2f51258a-a79c-5094-84d0-4a2ffc9e8317"), "Anusha Fernando", "+94000000006", "customer06@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-135) },
            new Customer(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "M. Kavitha", "+94000000007", "customer07@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-138) },
            new Customer(new Guid("5cca4a99-8201-524c-9e86-659794e42f39"), "Dinesh Silva", "+94000000008", "customer08@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-141) },
            new Customer(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "S. Tharshan", "+94000000009", "customer09@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-144) },
            new Customer(new Guid("bb066c8b-6187-56ea-8a51-a1924f1b0d9a"), "Priya Rajan", "+94000000010", "customer10@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-147) },
            new Customer(new Guid("0ab7b1c6-8829-590b-ac1d-acbe358649ac"), "N. Vithushan", "+94000000011", "customer11@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-150) },
            new Customer(new Guid("0d6bd778-74a5-5d65-9f3e-4781efd769a0"), "Shalini Kumar", "+94000000012", "customer12@example.com", "Dummy customer for UI preview.", false)
            { Active = true, JoinedAt = DateTime.Today.AddDays(-153) },
            new Customer(new Guid("024fa8e9-fb3c-5fa1-8a37-43b20c13ebb1"), "Arun Joseph", "+94000000013", "customer13@example.com", "Dummy customer for UI preview.", false)
            { Active = false, JoinedAt = DateTime.Today.AddDays(-156) },
            new Customer(new Guid("cd614168-a4f6-532b-8e93-f2942f4ab3bf"), "Meena S.", "+94000000014", "customer14@example.com", "Dummy customer for UI preview.", false)
            { Active = false, JoinedAt = DateTime.Today.AddDays(-159) },
            new Customer(new Guid("c0ca0cbf-82ae-5366-9830-52d3a9917463"), "Ravi Fernando", "+94000000015", "customer15@example.com", "Dummy customer for UI preview.", false)
            { Active = false, JoinedAt = DateTime.Today.AddDays(-162) }
        ];
        CustomerPurchase[] purchases =
        [
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900001", DateTime.Today.AddDays(-0).AddHours(9), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900002", DateTime.Today.AddDays(-3).AddHours(10), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900003", DateTime.Today.AddDays(-6).AddHours(11), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900004", DateTime.Today.AddDays(-9).AddHours(12), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900005", DateTime.Today.AddDays(-12).AddHours(13), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900006", DateTime.Today.AddDays(-15).AddHours(14), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900007", DateTime.Today.AddDays(-18).AddHours(15), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900008", DateTime.Today.AddDays(-21).AddHours(16), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900009", DateTime.Today.AddDays(-24).AddHours(9), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900010", DateTime.Today.AddDays(-27).AddHours(10), 1380.56m, 13, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900011", DateTime.Today.AddDays(-30).AddHours(11), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900012", DateTime.Today.AddDays(-33).AddHours(12), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900013", DateTime.Today.AddDays(-36).AddHours(13), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900014", DateTime.Today.AddDays(-39).AddHours(14), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900015", DateTime.Today.AddDays(-42).AddHours(15), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900016", DateTime.Today.AddDays(-45).AddHours(16), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900017", DateTime.Today.AddDays(-48).AddHours(9), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("918398da-ae13-51ef-a938-b4a9c5d0afb6"), "DEMO-900018", DateTime.Today.AddDays(-51).AddHours(10), 1380.55m, 13, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900019", DateTime.Today.AddDays(-1).AddHours(9), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900020", DateTime.Today.AddDays(-4).AddHours(10), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900021", DateTime.Today.AddDays(-7).AddHours(11), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900022", DateTime.Today.AddDays(-10).AddHours(12), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900023", DateTime.Today.AddDays(-13).AddHours(13), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900024", DateTime.Today.AddDays(-16).AddHours(14), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900025", DateTime.Today.AddDays(-19).AddHours(15), 1377.78m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900026", DateTime.Today.AddDays(-22).AddHours(16), 1377.77m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("b332c953-45e8-5352-854a-7ae0de9caaca"), "DEMO-900027", DateTime.Today.AddDays(-25).AddHours(9), 1377.77m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900028", DateTime.Today.AddDays(-2).AddHours(9), 1308.34m, 13, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900029", DateTime.Today.AddDays(-5).AddHours(10), 1308.34m, 13, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900030", DateTime.Today.AddDays(-8).AddHours(11), 1308.33m, 13, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900031", DateTime.Today.AddDays(-11).AddHours(12), 1308.33m, 13, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900032", DateTime.Today.AddDays(-14).AddHours(13), 1308.33m, 13, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("7d842032-ec8b-50a2-97ac-295377e206dc"), "DEMO-900033", DateTime.Today.AddDays(-17).AddHours(14), 1308.33m, 13, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("800adf0b-c8b3-5bcf-bfbe-f737200de41d"), "DEMO-900034", DateTime.Today.AddDays(-3).AddHours(9), 1280.00m, 12, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("800adf0b-c8b3-5bcf-bfbe-f737200de41d"), "DEMO-900035", DateTime.Today.AddDays(-6).AddHours(10), 1280.00m, 12, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("800adf0b-c8b3-5bcf-bfbe-f737200de41d"), "DEMO-900036", DateTime.Today.AddDays(-9).AddHours(11), 1280.00m, 12, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("800adf0b-c8b3-5bcf-bfbe-f737200de41d"), "DEMO-900037", DateTime.Today.AddDays(-12).AddHours(12), 1280.00m, 12, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900038", DateTime.Today.AddDays(-4).AddHours(9), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900039", DateTime.Today.AddDays(-7).AddHours(10), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900040", DateTime.Today.AddDays(-10).AddHours(11), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900041", DateTime.Today.AddDays(-13).AddHours(12), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900042", DateTime.Today.AddDays(-16).AddHours(13), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900043", DateTime.Today.AddDays(-19).AddHours(14), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900044", DateTime.Today.AddDays(-22).AddHours(15), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900045", DateTime.Today.AddDays(-25).AddHours(16), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900046", DateTime.Today.AddDays(-28).AddHours(9), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900047", DateTime.Today.AddDays(-31).AddHours(10), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900048", DateTime.Today.AddDays(-34).AddHours(11), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("e4870906-7cb2-5288-8235-88250467c323"), "DEMO-900049", DateTime.Today.AddDays(-37).AddHours(12), 1530.00m, 15, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("2f51258a-a79c-5094-84d0-4a2ffc9e8317"), "DEMO-900050", DateTime.Today.AddDays(-5).AddHours(9), 1216.67m, 12, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("2f51258a-a79c-5094-84d0-4a2ffc9e8317"), "DEMO-900051", DateTime.Today.AddDays(-8).AddHours(10), 1216.67m, 12, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("2f51258a-a79c-5094-84d0-4a2ffc9e8317"), "DEMO-900052", DateTime.Today.AddDays(-11).AddHours(11), 1216.66m, 12, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900053", DateTime.Today.AddDays(-6).AddHours(9), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900054", DateTime.Today.AddDays(-9).AddHours(10), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900055", DateTime.Today.AddDays(-12).AddHours(11), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900056", DateTime.Today.AddDays(-15).AddHours(12), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900057", DateTime.Today.AddDays(-18).AddHours(13), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900058", DateTime.Today.AddDays(-21).AddHours(14), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 8 },
            new CustomerPurchase(new Guid("a299af09-a1f0-53e6-a1ed-97d60d6c837f"), "DEMO-900059", DateTime.Today.AddDays(-24).AddHours(15), 1400.00m, 14, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("5cca4a99-8201-524c-9e86-659794e42f39"), "DEMO-900060", DateTime.Today.AddDays(-7).AddHours(9), 1225.00m, 12, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("5cca4a99-8201-524c-9e86-659794e42f39"), "DEMO-900061", DateTime.Today.AddDays(-10).AddHours(10), 1225.00m, 12, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "DEMO-900062", DateTime.Today.AddDays(-8).AddHours(9), 1290.00m, 12, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "DEMO-900063", DateTime.Today.AddDays(-11).AddHours(10), 1290.00m, 12, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "DEMO-900064", DateTime.Today.AddDays(-14).AddHours(11), 1290.00m, 12, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "DEMO-900065", DateTime.Today.AddDays(-17).AddHours(12), 1290.00m, 12, "Sample grocery purchase") { ItemCount = 6 },
            new CustomerPurchase(new Guid("0735eda6-caa2-5c14-a6d3-8993edc20fdd"), "DEMO-900066", DateTime.Today.AddDays(-20).AddHours(13), 1290.00m, 12, "Sample grocery purchase") { ItemCount = 7 },
            new CustomerPurchase(new Guid("bb066c8b-6187-56ea-8a51-a1924f1b0d9a"), "DEMO-900067", DateTime.Today.AddDays(-9).AddHours(9), 1200.00m, 12, "Sample grocery purchase") { ItemCount = 3 },
            new CustomerPurchase(new Guid("bb066c8b-6187-56ea-8a51-a1924f1b0d9a"), "DEMO-900068", DateTime.Today.AddDays(-12).AddHours(10), 1200.00m, 12, "Sample grocery purchase") { ItemCount = 4 },
            new CustomerPurchase(new Guid("bb066c8b-6187-56ea-8a51-a1924f1b0d9a"), "DEMO-900069", DateTime.Today.AddDays(-15).AddHours(11), 1200.00m, 12, "Sample grocery purchase") { ItemCount = 5 },
            new CustomerPurchase(new Guid("bb066c8b-6187-56ea-8a51-a1924f1b0d9a"), "DEMO-900070", DateTime.Today.AddDays(-18).AddHours(12), 1200.00m, 12, "Sample grocery purchase") { ItemCount = 6 }
        ];
        return current with { Customers = people, Purchases = purchases, SampleDataAdded = true };
    }

    public static string Digits(string phone) => new(phone.Where(character => character is >= '0' and <= '9').ToArray());
}
