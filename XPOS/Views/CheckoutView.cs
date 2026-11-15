using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public record HeldBill(Guid Id, DateTime HeldAt, IReadOnlyList<Product> Items)
{
    public string Time => HeldAt.ToString("h:mm tt");
    public int ItemCount => Items.Count;
    public decimal Total => Items.Sum(item => item.Price);
}

public class CheckoutView : UserControl
{
    private readonly ObservableCollection<Product> cart = [];
    private readonly List<HeldBill> held = [];
    private readonly TextBlock total = Ui.Text("Total   LKR 0.00", 24);
    private readonly TextBox input;
    public IReadOnlyList<HeldBill> HeldBills => held;

    public CheckoutView(bool includeDashboardSamples = false)
    {
        if (includeDashboardSamples)
        {
            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(10).AddMinutes(42),
            [
                new("10001", "Fresh milk 1L", "Dairy", 520m),
                new("10002", "White bread", "Bakery", 220m),
                new("10003", "Rice 1kg", "Grocery", 280m),
                new("10004", "Tea 100g", "Grocery", 450m),
                new("PREVIEW-05", "Cooking oil", "Grocery", 650m),
                new("PREVIEW-06", "Sugar 1kg", "Grocery", 460m)
            ]));
            held.Add(new(Guid.NewGuid(), DateTime.Today.AddHours(10).AddMinutes(28),
            [
                new("10002", "White bread", "Bakery", 220m),
                new("10003", "Rice 1kg", "Grocery", 280m),
                new("10004", "Tea 100g", "Grocery", 450m),
                new("PREVIEW-07", "Dhal 500g", "Grocery", 295m)
            ]));
        }

        var page = Ui.Page(this, "Checkout");
        input = Ui.Field(page, "Scan barcode or search product");
        var results = new ListBox { ItemsSource = Samples.Products, DisplayMemberPath = "Name", Height = 125 };
        input.TextChanged += (_, _) =>
        {
            results.ItemsSource = Samples.Products.Where(product =>
                product.Name.Contains(input.Text, StringComparison.OrdinalIgnoreCase) ||
                product.Barcode.Contains(input.Text)).ToList();
        };
        input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            var product = Samples.Products.FirstOrDefault(item => item.Barcode == input.Text.Trim());
            if (product is null)
                return;
            Add(product);
            input.Clear();
            e.Handled = true;
        };
        Loaded += (_, _) => input.Focus();
        page.Children.Add(results);
        page.Children.Add(Ui.Button("Add selected item", () =>
        {
            if (results.SelectedItem is Product product)
                Add(product);
        }));
        var grid = new DataGrid { ItemsSource = cart, Height = 200 };
        page.Children.Add(grid);
        var actions = new WrapPanel();
        actions.Children.Add(Ui.Button("Remove selected", () =>
        {
            if (grid.SelectedIndex >= 0)
            {
                cart.RemoveAt(grid.SelectedIndex);
                Refresh();
            }
        }));
        actions.Children.Add(Ui.Button("Hold bill", () =>
        {
            if (cart.Count == 0)
                return;
            held.Add(new(Guid.NewGuid(), DateTime.Now, cart.ToArray()));
            cart.Clear();
            Refresh();
        }));
        actions.Children.Add(Ui.Button("Resume oldest held bill", () =>
        {
            var bill = held.MinBy(item => item.HeldAt);
            if (bill is null)
                Ui.Notice("No held bills.");
            else
                ResumeBill(bill.Id);
        }));
        actions.Children.Add(Ui.Button("Clear bill", () =>
        {
            cart.Clear();
            Refresh();
        }));
        page.Children.Add(actions);
        page.Children.Add(total);
        var cash = Ui.Field(page, "Cash received (LKR)");
        page.Children.Add(Ui.Button("Preview cash payment", () =>
        {
            if (cart.Count == 0)
            {
                Ui.Notice("Add an item first.");
                return;
            }
            var amount = cart.Sum(product => product.Price);
            if (!decimal.TryParse(cash.Text, out var received) || received < amount)
            {
                Ui.Notice("Enter enough cash to cover the total.");
                return;
            }
            Ui.Notice($"Payment preview\nTotal LKR {amount:N2}\nChange LKR {received - amount:N2}\nNo sale has been saved.");
        }, true));
    }

    public void ResumeBill(Guid id)
    {
        var bill = held.Find(item => item.Id == id);
        if (bill is null)
            return;
        if (cart.Count > 0)
        {
            Ui.Notice("Hold or clear the current bill first.");
            return;
        }
        foreach (var item in bill.Items)
            cart.Add(item);
        held.Remove(bill);
        Refresh();
        input.Focus();
    }

    private void Add(Product item)
    {
        cart.Add(item);
        Refresh();
    }

    private void Refresh() => total.Text = $"Total   LKR {cart.Sum(item => item.Price):N2}     •     {cart.Count} items";
}
