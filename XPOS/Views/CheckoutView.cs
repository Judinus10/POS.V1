using Xpos.Application.Checkout;
using Xpos.Application.Settings;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Controls;
using Xpos.UI.Models;
using Xpos.Application.Security;

namespace Xpos.UI.Views;

public record HeldBill(Guid Id, DateTime HeldAt, IReadOnlyList<Product> Items)
{
    public string Time => HeldAt.ToString("h:mm tt", CultureInfo.InvariantCulture);
    public int ItemCount => Items.Count;
    public decimal? SavedTotal { get; init; }
    public decimal Total => SavedTotal ?? Items.Sum(item => item.Price);
}

public partial class CheckoutView : UserControl
{
    private record Tile(Product Product, string Pack, Rect Photo);
    private record Line(int Id, Product Product, decimal Quantity = 1);


    private static readonly Tile[] Tiles =
    [
        new(new("10005", "Milk Powder 400 g", "Dairy", 1250), "400 g", new(255,377,128,108)),
        new(new("10003", "Rice (White) 1 kg", "Grocery", 320), "1 kg", new(419,377,128,108)),
        new(new("10006", "Sugar 1 kg", "Grocery", 280), "1 kg", new(580,377,128,108)),
        new(new("10007", "Wheat Flour 1 kg", "Grocery", 300), "1 kg", new(742,377,128,108)),
        new(new("10004", "Tea Leaves 200 g", "Beverages", 560), "200 g", new(255,610,128,105)),
        new(new("10008", "Cooking Oil 1 L", "Grocery", 1180), "1 L", new(419,610,128,105)),
        new(new("10002", "Bread (Loaf)", "Snacks", 220), "(Loaf)", new(580,610,128,105)),
        new(new("10009", "Eggs (Pack of 10)", "Dairy", 680), "(Pack of 10)", new(742,610,128,105))
    ];

    private readonly List<Line> cart = [];
    private readonly List<HeldBill> held = [];
    private readonly Dictionary<Guid, HeldCart> saved = [];
    private HeldCart? resumedBill;
    private TaxSnapshot displayedTax = new("",0,0);
    private readonly Dictionary<int, decimal> discounts = [];
    private decimal billDiscount;
    private int nextLine;
    private readonly CustomerStore customers;
    private Guid? customerId;
    private bool sampleCart;
    private bool completingSale;
    private bool processingScan;
    private Guid saleOperationId = Guid.NewGuid();
    private string category = "All Items";
    private string payment = "Cash";
    private int? selection;

    public IReadOnlyList<HeldBill> HeldBills => held;
    internal bool HasPendingWork => cart.Count > 0 && !sampleCart;

    public CheckoutView(bool includeDashboardSamples = false, CustomerStore? customers = null)
    {
        this.customers = customers ?? new CustomerStore();
        if (includeDashboardSamples)
        {
            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(10).AddMinutes(42),
                [.. Tiles.Select(tile => tile.Product).Where(item => item.Price == 1250 || item.Price == 320 || item.Price == 280 || item.Price == 300 || item.Price == 220),
                 new("PREVIEW-01", "Fresh produce", "Grocery", 210)]));
            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(10).AddMinutes(28),
                [Tiles[6].Product, Tiles[1].Product, Tiles[2].Product, new("PREVIEW-02", "Dhal", "Grocery", 425)]));

            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(10).AddMinutes(15),
                [Tiles[0].Product, Tiles[1].Product, Tiles[2].Product, Tiles[3].Product, Tiles[4].Product,
                 Tiles[5].Product, Tiles[6].Product, Tiles[7].Product]));
            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(9).AddMinutes(56),
                [Tiles[1].Product, Tiles[2].Product, Tiles[3].Product]));

            AddUnits(Tiles[0].Product, 1);
            AddUnits(Tiles[6].Product, 2);
            AddUnits(Tiles[7].Product, 1);
            selection = cart[^1].Id;
            sampleCart = true;
        }

        LoadHeldBills();
        BuildLayout();
        WatchPromotions();
        Loaded += (_, _) =>
        {
            LoadHeldBills();
            RefreshInventoryContext();
            ApplyPaymentSettings();
            RefreshProducts();
            Refresh();
            search.Focus();
        };
        PreviewKeyDown += OnShortcut;
        Refresh();
    }

    private void AddUnits(Product product, decimal count)
    {
        var line = cart.FirstOrDefault(item => item.Product.Barcode == product.Barcode);
        if (line == null) cart.Add(new(++nextLine, product, count));
        else cart[cart.IndexOf(line)] = line with { Quantity = line.Quantity + count };
    }

    private bool AddProduct(Product product)
    {
        var currentQuantity = cart.Where(item => item.Product.Barcode == product.Barcode).Sum(item => item.Quantity);
        if (!CanSetProductQuantity(product, currentQuantity + 1))
            return false;
        sampleCart = false;
        AddUnits(product, 1);
        selection = cart[^1].Id;
        Refresh();
        selectedProductBarcode = product.Barcode;
        RefreshProductSelection();
        if (App.Settings.Read().Enabled("focus_search",true)) { search.Focus(); search.CaretIndex = search.Text.Length; }
        return true;
    }

    private IEnumerable<Product> Catalog() => BaseCatalog()
        .Concat(InventoryItems().Where(item => item.Active).Select(CanonicalProduct))
        .DistinctBy(product => product.Barcode);

    private void FocusBarcodeInput()
    {
        search.Focus();
        search.SelectAll();
    }

    private void Scan()
    {
        var barcode = search.Text.Trim();
        if (processingScan || barcode.Length == 0)
            return;
        processingScan = true;
        try
        {
            RefreshInventoryContext();
            var registered = InventoryItems().FirstOrDefault(product => string.Equals(product.Barcode, barcode, StringComparison.OrdinalIgnoreCase) || string.Equals(product.CheckoutBarcode, barcode, StringComparison.OrdinalIgnoreCase));
            if (registered is { Active: false })
            {
                Ui.Notice("This product is unavailable.");
                return;
            }
            var item = registered != null ? CanonicalProduct(registered) :
                BaseCatalog().FirstOrDefault(product => product.Barcode == barcode);
            if (item == null)
            {
                if (App.Settings.Read().Enabled("scan_unknown_beep")) System.Media.SystemSounds.Exclamation.Play();
                Ui.Notice("Product not found");
                return;
            }
            var prefs=App.Settings.Read();
            if (!prefs.Enabled("scan_auto_add",true)) { RefreshProducts(); return; }
            if (!prefs.Enabled("scan_increment",true) && cart.Any(l=>l.Product.Barcode==item.Barcode)) { Ui.Notice("Repeated barcode scans are disabled."); return; }
            if (AddProduct(item)) { if(prefs.Enabled("scanner_beep",true)) System.Media.SystemSounds.Beep.Play(); search.Clear(); }
        }
        finally
        {
            processingScan = false;
            if (App.Settings.Read().Enabled("focus_search",true)) FocusBarcodeInput();
        }
    }

    private void SelectQuantity(int id, decimal count)
    {
        var line = cart.FirstOrDefault(item => item.Id == id);
        if (line == null || count < 0) return;
        if (count == 0 && App.Settings.Read().Enabled("confirm_remove") && MessageBox.Show(Window.GetWindow(this), "Remove this item?", "Remove item", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (count > 0 && !CanSetProductQuantity(line.Product, count)) return;
        sampleCart = false;
        if (count == 0) { cart.Remove(line); discounts.Remove(id); }
        else cart[cart.IndexOf(line)] = line with { Quantity = count };
        selection = count == 0 ? null : id;
        Refresh();
    }

    private void AdjustQuantity(int id, int change)
    {
        var current = cart.Where(item => item.Id == id).Sum(item => item.Quantity);
        SelectQuantity(id, Math.Clamp(current + change, 1, 999));
    }

    private void LoadHeldBills()
    {
        try
        {
            foreach(var id in saved.Keys) held.RemoveAll(b=>b.Id==id);
            saved.Clear();
            foreach(var state in HeldBillStore.Read(App.Auth.Current!.Username))
            {
                if(state.Id==resumedBill?.Id) continue;
                saved[state.Id]=state;
                held.Add(new(state.Id,state.HeldAt.LocalDateTime,state.Lines.Select(l=>new Product(l.Barcode,l.Name,l.Category,l.Price)).ToArray()) { SavedTotal=state.Total });
            }
            held.Sort((a,b)=>b.HeldAt.CompareTo(a.HeldAt));
        }
        catch(Exception error) { Ui.Notice("Held bills could not be loaded: "+error.Message); }
    }

    private void Hold()
    {
        if (!App.Settings.Read().Enabled("hold_bill",true)) { Ui.Notice("Hold Bill is disabled."); return; }
        if (cart.Count == 0 || sampleCart) return;
        try
        {
            RefreshInventoryContext(); Refresh();
            if(pricingError!=null) { Ui.Notice("Resolve the pricing error before holding this bill."); return; }
            var state=new HeldCart(resumedBill?.Id??Guid.NewGuid(),saleOperationId,App.Auth.Current!.Username,DateTimeOffset.Now,
                cart.Select(l=>new HeldLine(l.Id,InventoryFor(l.Product)?.Id,l.Product.Barcode,l.Product.Name,l.Product.Category,l.Product.Price,l.Quantity)).ToArray(),
                new Dictionary<int,decimal>(discounts),billDiscount,customerId,couponCodes.ToArray(),Total());
            HeldBillStore.Save(state,resumedBill?.Version);
            resumedBill=null;
            Clear(); LoadHeldBills();
        }
        catch(Exception error) { Ui.Notice("Could not hold the bill: "+error.Message); }
    }

    public void ResumeBill(Guid id)
    {
        if (cart.Count > 0 && !sampleCart || resumedBill!=null) { Ui.Notice("Hold or clear the current bill before resuming another."); return; }
        LoadHeldBills();
        var bill=held.Find(b=>b.Id==id); if(bill==null)return;
        RefreshInventoryContext();
        if(saved.TryGetValue(id,out var state))
        {
            var restored=new List<Line>();
            foreach(var l in state.Lines)
            {
                var item=l.ProductId.HasValue?InventoryItems().FirstOrDefault(p=>p.Id==l.ProductId):null;
                if(l.ProductId.HasValue && (item==null||!item.Active)) { Ui.Notice(l.Name+" is unavailable. Held bill was preserved."); return; }
                if(item==null&&!App.Backend.DemoEnabled) { Ui.Notice("Held bill contains an unregistered product."); return; }
                restored.Add(new(l.Key,item!=null?CanonicalProduct(item):new Product(l.Barcode,l.Name,l.Category,l.Price),l.Quantity));
            }
            Clear(); cart.AddRange(restored); nextLine=Math.Max(nextLine,cart.Max(l=>l.Id));
            foreach(var discount in state.Discounts)discounts[discount.Key]=discount.Value;
            billDiscount=state.BillDiscount; customerId=state.CustomerId; couponCodes.AddRange(state.Coupons);
            saleOperationId=state.OperationId; resumedBill=state;
        }
        else { Clear(); foreach(var product in bill.Items)AddUnits(product,1); }
        held.Remove(bill); Refresh();
        if(bill.SavedTotal.HasValue&&bill.SavedTotal.Value!=Total())Ui.Notice("This held bill was repriced using current offers and product prices.");
        search.Focus();
    }

    private void ChooseHeldBill()
    {
        LoadHeldBills();
        if (held.Count == 0)
        {
            Ui.Notice("No held bills.");
            return;
        }

        var list = new ListBox { ItemsSource = held.Select(bill =>
            $"{bill.Time}   |   {bill.ItemCount} items   |   {Money(bill.Total)}").ToArray(), SelectedIndex = 0 };
        if (OpenDialog("Resume Held Bill", list, "Resume") && list.SelectedIndex >= 0)
            ResumeBill(held[list.SelectedIndex].Id);
    }

    private void ConfirmClear()
    {
        if (cart.Count>0 && App.Settings.Read().Enabled("confirm_clear",true) && MessageBox.Show(Window.GetWindow(this), "Clear the current bill?", "Clear Bill", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if(resumedBill!=null)
        {
            if(MessageBox.Show(Window.GetWindow(this),"Permanently discard this saved held bill?", "Discard held bill", MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            try { HeldBillStore.Discard(resumedBill.Id,resumedBill.Version,App.Auth.Current!.Username); resumedBill=null; }
            catch(Exception error){Ui.Notice(error.Message);return;}
        }
        Clear(); LoadHeldBills();
    }
    private void Clear()
    {
        saleOperationId = Guid.NewGuid();
        nextLine=0;
        cashValue.Clear();
        cart.Clear();
        couponCodes.Clear();
        discounts.Clear();
        billDiscount = 0;
        customerId = null;
        selection = null;
        sampleCart = false;
        Refresh();
    }

    private decimal LineTotal(IGrouping<int, Line> line) => pricedBill.Lines.FirstOrDefault(p => p.Key == line.Key)?.FinalLineTotal ?? 0;
    private decimal Total() => pricedBill.Total;

    private void Complete()
    {
        if (completingSale)
            return;
        completingSale = true;
        if (completeButton != null)
            completeButton.IsEnabled = false;
        try
        {
            if (cart.Count == 0)
            {
                Ui.Notice("Add an item before completing the sale.");
                return;
            }
            RefreshInventoryContext();
            var previousPrice = PricingEngine.Signature(pricedBill);
            var previousTax=displayedTax;
            Refresh();
            if (pricingError != null) { Ui.Notice("Cannot price this bill: " + pricingError); return; }
            if (previousPrice != PricingEngine.Signature(pricedBill) || previousTax!=displayedTax) { Ui.Notice("Offers or prices changed. Review the updated total and complete the sale again."); return; }
            foreach (var group in cart.GroupBy(line => line.Id))
                if (!CanSetProductQuantity(group.First().Product, group.Sum(l => l.Quantity))) return;
            var prefs=App.Settings.Read();
            if (!PaymentMethodAllowed(prefs,payment)) { Ui.Notice("This payment method is disabled."); ApplyPaymentSettings(); return; }
            if(!TryCollectPayments(prefs,out var tender,out var received))return;
            if (MessageBox.Show(Window.GetWindow(this),
                    $"Confirm sale for {Money(Total())}.\n"+string.Join("\n",tender.Select(p=>$"{p.Method}: {Money(p.Amount)}"))+(received.HasValue?"\nChange: "+Money(received.Value-PaymentRules.Cash(tender)):""),
                    "Complete Sale", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            int number;
            try
            {
                var items = string.Join(", ", cart.GroupBy(item => item.Id)
                    .Select(line => $"{line.Sum(l => l.Quantity):0.###} × {line.First().Product.Name}"));
                StockSaleLine[] stockLines = cart.GroupBy(line => line.Product.Barcode)
                    .Select(group => (Stock: InventoryFor(group.First().Product), Quantity: group.Sum(l => l.Quantity)))
                    .Where(line => line.Stock != null)
                    .Select(line => new StockSaleLine(line.Stock!.Id, line.Quantity)).ToArray();
                number=customers.CompleteSale(customerId, Total(), items, cart.Count, stockLines, saleOperationId, inventoryTracking, paymentMethod: payment, pricing: pricedBill, cashReceived: received, payments:tender,expectedTax:displayedTax,heldBillId:resumedBill?.Id,heldVersion:resumedBill?.Version,allowUnregistered:App.Backend.DemoEnabled);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
            {
                Refresh();
                Ui.Notice($"Could not complete the sale. {error.Message}");
                return;
            }
            var completedOperation=saleOperationId;
            resumedBill=null;
            try { Clear(); LoadHeldBills(); ApplyPaymentSettings(); RefreshInventoryContext(); RefreshProducts(); search.Focus(); }
            catch(Exception error) { Ui.Notice($"Sale RCP-{number:D6} was saved, but checkout refresh failed: {error.Message}. Reopen Checkout."); }
            // Hardware is a post-commit side effect, never part of the sale transaction.
            try
            {
                if (prefs.Enabled("escpos_drawer_auto") && PaymentRules.Cash(tender)>0 && Xpos.Application.Finance.DrawerService.Read().Active!=null)
                    WindowsHardware.PulseDrawer(prefs,"Sale drawer",completedOperation.ToString("D"));
            }
            catch(Exception error) { Ui.Notice($"Sale RCP-{number:D6} is saved. Drawer command could not be confirmed: {error.Message}. Check the physical drawer and Windows queue; do not repeat the sale."); }
            OfferReceipt(completedOperation,number);
        }
        finally
        {
            completingSale = false;
            if (completeButton != null)
                completeButton.IsEnabled = true;
        }
    }

    private void EditQuantity()
    {
        if (selection is not int id || !cart.Any(item => item.Id == id))
        {
            Ui.Notice("Select a cart row first.");
            return;
        }

        var current = cart.Where(item => item.Id == id).Sum(item => item.Quantity);
        var value = AskNumber("Edit Quantity", current, 0.001m, 999, whole: !QuantityRules.Fractional(InventoryFor(cart.First(l => l.Id == id).Product)?.Unit ?? "Piece"));
        if (value is decimal quantity)
            SelectQuantity(id, quantity);
    }

    private void SetDiscount(bool item)
    {
        if (!AccessPolicy.Allows(App.Auth.Current, Permission.ManualDiscount)) { Ui.Notice("Sign in as a manager to apply manual discounts."); return; }
        var prefs=App.Settings.Read();
        if (item && !prefs.ItemDiscount) { Ui.Notice("Item discounts are disabled."); return; }
        if (!item && !prefs.Enabled("whole_bill_discount",true)) { Ui.Notice("Bill discounts are disabled."); return; }
        if (cart.Count == 0)
            return;
        if (item && selection is null)
        {
            Ui.Notice("Select a cart row first.");
            return;
        }

        var id = selection.GetValueOrDefault();
        UpdatePromotions();
        var maximum = item ? pricedBill.Lines.Where(line => line.Key == id).Sum(line => line.OriginalUnitPrice * line.Quantity)
            : pricedBill.Lines.Sum(line => line.FinalLineTotal);
        var percent = prefs.Get("discount_default","Percentage") == "Percentage";
        var limit=prefs.Number("discount_max",20);
        var prior=item ? discounts.GetValueOrDefault(id) : billDiscount;
        var value=AskNumber((item ? "Item Discount" : "Bill Discount")+(percent?" (%)":" (LKR)"), percent && maximum>0 ? prior/maximum*100 : prior, 0, percent?limit:maximum*limit/100, whole:false);
        if (percent && value.HasValue) value=decimal.Round(maximum*value.Value/100,2,MidpointRounding.ToZero);
        if (value is not decimal amount)
            return;

        sampleCart = false;
        if (item)
        {
            if (amount > 0 && pricedBill.Lines.FirstOrDefault(p => p.Key == id)?.OfferId != null &&
                MessageBox.Show(Window.GetWindow(this), "Replace the automatic item offer with this manual discount? They will not stack.",
                    "Replace Offer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (amount == 0) discounts.Remove(id); else discounts[id] = amount;
        }
        else
            billDiscount = amount;
        Refresh();
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        Action? action = e.Key switch
        {
            Key.F3 => EditQuantity, Key.F4 => Hold, Key.F5 => ChooseHeldBill, Key.F6 => ConfirmClear,
            Key.F7 => () => SelectPayment("Cash"), Key.F8 => () => SelectPayment("Card"),
            Key.F9 => () => SelectPayment("Other"), Key.F10 => Complete, _ => null
        };
        if (action is null)
            return;
        e.Handled = true;
        action();
    }
}
