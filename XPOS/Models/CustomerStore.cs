using Xpos.Application.Checkout;
using Xpos.Application.Settings;
using Xpos.Application.Security;
using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

public sealed partial class CustomerStore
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
        NotifyChanged();
    }

    public void SaveCustomer(Customer customer)
    {
        OperationAccess.Require(Permission.Customers);
        var errors = CustomerRules.Validate(customer);
        if (errors.Count > 0) throw new InvalidOperationException(errors.First().Value);
        var normalized = customer with { Name = customer.Name.Trim(), Phone = CustomerRules.NormalizePhone(customer.Phone),
            Email = customer.Email.Trim(), Address = customer.Address.Trim(), Groups = customer.Groups.Select(g=>g.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() };
        Change(current =>
        {
            if (current.Customers.Any(item => item.Id != normalized.Id && CustomerRules.SamePhone(item.Phone, normalized.Phone)))
                throw new InvalidOperationException("That phone number is already assigned to a customer.");
            var prior = current.Customers.FirstOrDefault(item=>item.Id==normalized.Id);
            var saved = normalized with { JoinedAt = prior == null ? DateTime.Now : prior.JoinedAt };
            return current with { Customers = current.Customers.Any(item => item.Id == normalized.Id)
                ? current.Customers.Select(item => item.Id == saved.Id ? saved : item).ToArray()
                : [.. current.Customers, saved] };
        });
    }

    public void SetSpendPerPoint(decimal amount) => SetLoyalty(amount > 0, amount, Data.RoundPointsToNearest);
    public void SetLoyalty(bool enabled, decimal amount, bool roundToNearest, int? expiryDays = null)
    {
        OperationAccess.Require(Permission.Settings);
        if (!PaymentRules.IsMoney(amount) || amount > 1_000_000 || (enabled && amount == 0) || expiryDays is < 0 or > 3650) throw new InvalidOperationException("Use a valid earning amount and expiry of 0–3650 days.");
        Change(current => current with { SpendPerPoint = amount, LoyaltyEnabled = enabled, RoundPointsToNearest = roundToNearest, PointsExpiryDays = expiryDays ?? current.PointsExpiryDays });
    }

    public int CompleteSale(Guid? customer, decimal total, string items, int? itemCount = null,
        IReadOnlyList<StockSaleLine>? stockLines = null, Guid? operationId = null, bool applyInventory = true, string? paymentMethod = null, SaleQuote? pricing = null, decimal? cashReceived = null, SalePaymentSnapshot[]? payments = null, TaxSnapshot? expectedTax = null, Guid? heldBillId = null, long? heldVersion = null, bool allowUnregistered = false)
    {
        OperationAccess.Require(Permission.Checkout);
        if (pricing != null && (pricing.RequestedBillDiscount > 0 || pricing.Inputs.Any(x => x.ManualDiscount > 0 || x.ManualOverride))) OperationAccess.Require(Permission.ManualDiscount);
        EnsureLoaded();
        if (!PaymentRules.IsMoney(total) || pricing == null || pricing.Inputs.Length == 0 || pricing.Total != total) throw new InvalidOperationException("A valid nonempty priced bill is required.");
        if (!allowUnregistered && pricing.Inputs.Any(p=>!p.ProductId.HasValue)) throw new InvalidOperationException("All sale items must be registered products.");
        var operation = operationId ?? Guid.NewGuid();
        if(operation==Guid.Empty) throw new InvalidOperationException("Use a valid operation ID.");
        var tender = payments ?? [new SalePaymentSnapshot(paymentMethod ?? "Other",total)];
        var method = paymentMethod ?? "Other";
        var lines = stockLines?.OrderBy(line => line.ProductId).ToArray() ?? [];
        var payload = pricing != null ? JsonSerializer.Serialize(new { customer, total, items, itemCount, lines, applyInventory, paymentMethod, pricing }) : paymentMethod == null ? JsonSerializer.Serialize(new { customer, total, items, itemCount, lines, applyInventory }) :
            JsonSerializer.Serialize(new { customer, total, items, itemCount, lines, applyInventory, paymentMethod });
        if(cashReceived.HasValue)payload=JsonSerializer.Serialize(new{payload,cashReceived});
        if(payments!=null || expectedTax!=null || heldBillId.HasValue) payload=JsonSerializer.Serialize(new{payload,tender,expectedTax,heldBillId,heldVersion,actor=LocalPosStore.CurrentOperator});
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
            var settings = SettingsService.From(document);
            var change = PaymentRules.Validate(settings,total,method,tender,cashReceived);
            var tax = PaymentRules.Tax(settings,total);
            if(expectedTax!=null && expectedTax!=tax || expectedTax==null && tax.Rate>0) throw new InvalidOperationException("Tax settings changed. Review the bill again.");
            var management=document.Get("sales-management",()=>new SalesManagementData());
            if(management.Returns.Any(r=>r.OperationId==operation)||management.Payments.Any(p=>p.OperationId==operation)) throw new InvalidOperationException("Operation identifier already used.");
            HeldBillStore.Consume(document,operation,heldBillId,heldVersion,LocalPosStore.CurrentOperator);
            if (document.Contains(SettingsService.Section))
            {
                if (!settings.ItemDiscount && pricing.Inputs.Any(x=>x.ManualDiscount>0 || x.ManualOverride)) throw new InvalidOperationException("Item discounts are disabled.");
                if (pricing != null)
                {
                    if (!settings.Enabled("whole_bill_discount", true) && pricing.RequestedBillDiscount > 0) throw new InvalidOperationException("Bill discounts are disabled.");
                    var max = settings.Number("discount_max", 20) / 100m;
                    if (pricing.Inputs.Any(x => x.ManualDiscount > pricing.Lines.Single(l=>l.Key==x.Key).OriginalUnitPrice * x.Quantity * max) || pricing.RequestedBillDiscount > pricing.Lines.Sum(x => x.FinalLineTotal) * max) throw new InvalidOperationException("Manual discount exceeds the configured limit.");
                }
            }
            var receipt = current.NextReceipt;
            if(receipt<=0 || document.Get("receipts",()=>Array.Empty<CompletedReceipt>()).Any(r=>r.Number==receipt)) throw new InvalidOperationException("Receipt sequence conflict. Restore a consistent database.");
            Xpos.Application.Finance.DrawerService.RecordCash(document,operation,"Sales",PaymentRules.Cash(tender),$"Sale RCP-{receipt:D6}");
            var purchases = current.Purchases;
            var loyalty = current.LoyaltyHistory;
            int? earnedSnapshot=null; long? balanceSnapshot=null;
            if (customer is Guid id)
            {
                if (!current.Customers.Any(item => item.Id == id && item.Active)) throw new InvalidOperationException("Select an active customer.");
                var earned = current.LoyaltyEnabled && current.SpendPerPoint > 0 ? total / current.SpendPerPoint : 0;
                var points = checked((int)(current.RoundPointsToNearest ? decimal.Round(earned, 0, MidpointRounding.AwayFromZero) : decimal.Floor(earned)) + (current.LoyaltyEnabled ? pricing?.BonusPoints ?? 0 : 0));
                var at = DateTime.Now;
                var previousBalance = CustomerBalance(current, id, at);
                if (previousBalance < 0) throw new InvalidOperationException("The stored customer points balance is invalid.");
                var balance = checked(previousBalance + points);
                earnedSnapshot=points;balanceSnapshot=balance;
                if (balance < 0) throw new InvalidOperationException("Customer points cannot be negative.");
                purchases = [.. purchases, new CustomerPurchase(id, $"RCP-{receipt:D6}", at, total, points, items)
                    { ItemCount = itemCount, PaymentMethod = paymentMethod }];
                if (points > 0) loyalty = [.. loyalty, new LoyaltyTransaction(Guid.NewGuid(), id, at,
                    $"RCP-{receipt:D6}", "Earned", points, balance, operation) { Operator = LocalPosStore.CurrentOperator, ExpiresAt = current.PointsExpiryDays > 0 ? at.AddDays(current.PointsExpiryDays) : null }];
            }
            if (pricing != null)
            {
                var expectedStock = pricing.Inputs.Where(p => p.ProductId.HasValue).GroupBy(p => p.ProductId!.Value)
                    .ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
                var actualStock = lines.GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
                if (expectedStock.Count != actualStock.Count || expectedStock.Any(p => !actualStock.TryGetValue(p.Key, out var qty) || qty != p.Value))
                    throw new InvalidOperationException("Product quantities do not match the priced bill.");
                PromotionStore.Commit(document, pricing, total, paymentMethod ?? "Other", receipt, operation, customer);
            }
            if(pricing!=null)
            {
                var receipts=document.Get("receipts",()=>Array.Empty<CompletedReceipt>());var profile=current.Customers.FirstOrDefault(c=>c.Id==customer);var productData=document.Get("products",()=>new ProductCatalog([],[]));
                
                document.Set("receipts",receipts.Select(r=>r.OperationId==operation?r with{CustomerName=profile?.Name,CustomerPhone=profile?.Phone,
                    Products=pricing.Lines.Select(l=>new SaleProductSnapshot(l.Key,productData.Products.FirstOrDefault(p=>p.Id==l.ProductId)?.Barcode??l.Barcode,productData.Products.FirstOrDefault(p=>p.Id==l.ProductId)?.Sku??""){UnitCost=productData.Products.FirstOrDefault(p=>p.Id==l.ProductId)?.Cost}).ToArray(),
                    Payments=tender,CashReceived=cashReceived,ChangeGiven=change,Tax=tax.Amount,TaxName=tax.Name,TaxRate=tax.Rate,LoyaltyPointsEarned=earnedSnapshot,LoyaltyBalanceAfter=balanceSnapshot}:r).ToArray());
            }
            InventoryCatalog.ApplySale(document, lines, $"RCP-{receipt:D6}", InventoryCatalog.CurrentOperator, operation, document.Contains(SettingsService.Section) ? settings.DeductStock() : applyInventory);
            var updated = current with { Purchases = purchases, LoyaltyHistory = loyalty, NextReceipt = checked(receipt + 1),
                CompletedSales = [.. current.CompletedSales, new CompletedSaleOperation(operation, receipt, fingerprint)] };
            document.Set("customers", updated);
            return (Receipt: receipt, Data: updated);
        });
        data = result.Data;
        failed = false;
        if (customer.HasValue && Changed is { } changed) foreach(Action subscriber in changed.GetInvocationList()) { try { subscriber(); } catch(Exception error) { System.Diagnostics.Trace.TraceError("Post-sale refresh failed: {0}",error); } }
        return result.Receipt;
    }

    private void NotifyChanged()
    {
        if(Changed is not { } changed)return;
        foreach(Action subscriber in changed.GetInvocationList()) { try { subscriber(); } catch(Exception error) { System.Diagnostics.Trace.TraceError("Customer refresh failed: {0}",error); } }
    }

    public static string Digits(string phone) => new(phone.Where(character => character is >= '0' and <= '9').ToArray());
}
