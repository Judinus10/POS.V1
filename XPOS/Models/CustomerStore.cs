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
public record CustomerData(Customer[] Customers, CustomerPurchase[] Purchases, decimal SpendPerPoint, int NextReceipt)
{
    public bool LoyaltyEnabled { get; init; } = true;
    public bool RoundPointsToNearest { get; init; }
    public CustomerMessageDraft[] MessageDrafts { get; init; } = [];
}

public sealed class CustomerStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CompylX", "XPOS", "customers.json");

    private CustomerData data = new([], [], 100m, 1249);
    private bool loaded;
    private bool failed;

    public CustomerData Data
    {
        get { EnsureLoaded(); return data; }
    }

    public event Action? Changed;
    public bool IsAvailable { get { EnsureLoaded(); return !failed; } }

    private void EnsureLoaded()
    {
        if (loaded)
            return;
        loaded = true;
        try
        {
            if (File.Exists(FilePath))
                data = JsonSerializer.Deserialize<CustomerData>(File.ReadAllText(FilePath))
                    ?? throw new JsonException("The customer data file is empty.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            failed = true;
        }
    }

    public void SaveCustomer(Customer customer)
    {
        EnsureLoaded();
        if (data.Customers.Any(item => item.Id != customer.Id &&
            Digits(item.Phone) == Digits(customer.Phone) && Digits(customer.Phone).Length > 0))
            throw new InvalidOperationException("That phone number is already assigned to a customer.");
        var people = data.Customers.Any(item => item.Id == customer.Id)
            ? data.Customers.Select(item => item.Id == customer.Id ? customer : item).ToArray()
            : data.Customers.Append(customer).ToArray();
        Save(data with { Customers = people });
        Changed?.Invoke();
    }

    public void SetSpendPerPoint(decimal amount)
    {
        SetLoyalty(amount > 0, amount, Data.RoundPointsToNearest);
    }

    public void SetLoyalty(bool enabled, decimal amount, bool roundToNearest)
    {
        if (amount < 0 || (enabled && amount == 0))
            throw new InvalidOperationException("Enter an amount greater than zero to enable points.");
        Save(Data with { SpendPerPoint = amount, LoyaltyEnabled = enabled, RoundPointsToNearest = roundToNearest });
        Changed?.Invoke();
    }

    public void RecordMessageDraft(string channel, string recipient)
    {
        var entry = new CustomerMessageDraft(DateTime.Now, channel, recipient);
        Save(Data with { MessageDrafts = [.. Data.MessageDrafts, entry] });
        Changed?.Invoke();
    }

    public int CompleteSale(Guid? customer, decimal total, string items, int? itemCount = null)
    {
        EnsureLoaded();
        var receipt = data.NextReceipt;
        var purchases = data.Purchases;
        if (customer is Guid id)
        {
            if (!data.Customers.Any(item => item.Id == id))
                throw new InvalidOperationException("Select an existing customer.");
            var earned = data.LoyaltyEnabled && data.SpendPerPoint > 0 ? Math.Max(0, total) / data.SpendPerPoint : 0;
            var points = checked((int)(data.RoundPointsToNearest
                ? decimal.Round(earned, 0, MidpointRounding.AwayFromZero) : decimal.Floor(earned)));
            var purchase = new CustomerPurchase(id, $"RCP-{receipt:D6}", DateTime.Now, total, points, items)
            {
                ItemCount = itemCount
            };
            purchases = [.. purchases, purchase];
        }
        Save(data with { Purchases = purchases, NextReceipt = checked(receipt + 1) });
        if (customer.HasValue)
            Changed?.Invoke();
        return receipt;
    }

    private void Save(CustomerData updated)
    {
        if (!IsAvailable)
            throw new InvalidOperationException("Customer data could not be loaded. Restore the data file before saving.");

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated));
            File.Move(temporary, FilePath, overwrite: true);
            data = updated;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public static string Digits(string phone) => new(phone.Where(character => character is >= '0' and <= '9').ToArray());
}
