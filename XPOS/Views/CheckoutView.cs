using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public record HeldBill(Guid Id, DateTime HeldAt, IReadOnlyList<Product> Items)
{
    public string Summary => $"{HeldAt:h:mm tt}   |   {Items.Count} items   |   LKR {Items.Sum(p => p.Price):N2}";
}

public class CheckoutView : UserControl
{
    private readonly ObservableCollection<Product> cart = [];
    private readonly List<HeldBill> heldBills = [];
    private readonly TextBlock total = Ui.Text("Total   LKR 0.00", 24);
    private readonly TextBox input;

    public IReadOnlyList<HeldBill> HeldBills => heldBills;

    public CheckoutView()
    {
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
            var match = Samples.Products.FirstOrDefault(product => product.Barcode == input.Text.Trim());
            if (match is null)
                return;
            cart.Add(match);
            input.Clear();
            Refresh();
            e.Handled = true;
        };
        Loaded += (_, _) => input.Focus();
        page.Children.Add(results);
        page.Children.Add(Ui.Button("Add selected item", () =>
        {
            if (results.SelectedItem is Product product)
            {
                cart.Add(product);
                Refresh();
            }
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
        actions.Children.Add(Ui.Button("Hold bill", HoldBill));
        actions.Children.Add(Ui.Button("Resume oldest held bill", () =>
        {
            if (heldBills.Count == 0)
                Ui.Notice("No held bills.");
            else
                ResumeBill(heldBills[0].Id);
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

            var amountDue = cart.Sum(product => product.Price);
            if (!decimal.TryParse(cash.Text, out var received) || received < amountDue)
            {
                Ui.Notice("Enter enough cash to cover the total.");
                return;
            }

            Ui.Notice(string.Join(Environment.NewLine, "Payment preview", $"Total LKR {amountDue:N2}",
                $"Change LKR {received - amountDue:N2}", "No sale has been saved."));
        }, true));
    }

    public void ResumeBill(Guid id)
    {
        var bill = heldBills.Find(candidate => candidate.Id == id);
        if (bill is null)
            return;
        if (cart.Count > 0)
        {
            Ui.Notice("Hold or clear the current bill first.");
            return;
        }

        foreach (var product in bill.Items)
            cart.Add(product);
        heldBills.Remove(bill);
        Refresh();
        input.Focus();
    }

    private void HoldBill()
    {
        if (cart.Count == 0)
            return;
        heldBills.Add(new HeldBill(Guid.NewGuid(), DateTime.Now, cart.ToArray()));
        cart.Clear();
        Refresh();
    }

    private void Refresh() => total.Text = $"Total   LKR {cart.Sum(p => p.Price):N2}     •     {cart.Count} items";
}
