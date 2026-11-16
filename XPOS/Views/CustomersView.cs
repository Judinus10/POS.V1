using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public sealed class CustomersView : UserControl
{
    private readonly CustomerStore store;
    private readonly TextBox search = new();
    private readonly DataGrid people = new() { AutoGenerateColumns = false, Height = 240 };
    private readonly DataGrid history = new() { AutoGenerateColumns = false, Height = 240 };
    private readonly TextBlock summary = Ui.Text("Select a customer to see purchase history.");

    public CustomersView(CustomerStore store)
    {
        this.store = store;
        var page = Ui.Page(this, "Customers");
        var actions = new WrapPanel();
        actions.Children.Add(ProductsView.ActionButton("Add Customer", () => Edit(null), primary: true));
        actions.Children.Add(ProductsView.ActionButton("Edit Customer", () =>
        {
            if (people.SelectedItem is Customer customer)
                Edit(customer);
            else
                Ui.Notice("Select a customer to edit.");
        }));
        actions.Children.Add(ProductsView.ActionButton("Loyalty Settings", EditLoyalty));
        page.Children.Add(actions);
        page.Children.Add(Ui.Text("Search customers by name or phone"));
        page.Children.Add(search);

        AddColumn(people, "Name", nameof(Customer.Name));
        AddColumn(people, "Phone", nameof(Customer.Phone));
        AddColumn(people, "Email", nameof(Customer.Email));
        page.Children.Add(people);
        page.Children.Add(Ui.Text("Purchase History", 21));
        page.Children.Add(summary);

        AddColumn(history, "Receipt", nameof(CustomerPurchase.Receipt));
        AddColumn(history, "Date", nameof(CustomerPurchase.At), "{}{0:dd MMM yyyy HH:mm}");
        AddColumn(history, "Items", nameof(CustomerPurchase.Items));
        AddColumn(history, "Total (LKR)", nameof(CustomerPurchase.Total), "{}{0:N2}");
        AddColumn(history, "Points", nameof(CustomerPurchase.Points));
        page.Children.Add(history);

        search.TextChanged += (_, _) => Refresh();
        people.SelectionChanged += (_, _) => ShowHistory();
        Loaded += (_, _) => Refresh();
        store.Changed += Refresh;
    }

    private void Refresh()
    {
        var id = (people.SelectedItem as Customer)?.Id;
        var query = search.Text.Trim();
        var digits = CustomerStore.Digits(query);
        var results = store.Data.Customers.Where(item =>
            item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            (digits.Length > 0 && CustomerStore.Digits(item.Phone).Contains(digits))).OrderBy(item => item.Name).ToArray();
        people.ItemsSource = results;
        people.SelectedItem = results.FirstOrDefault(item => item.Id == id) ?? results.FirstOrDefault();
        ShowHistory();
    }

    private void ShowHistory()
    {
        var person = people.SelectedItem as Customer;
        var purchases = person is null ? Array.Empty<CustomerPurchase>() : store.Data.Purchases
            .Where(purchase => purchase.CustomerId == person.Id).OrderByDescending(purchase => purchase.At).ToArray();
        history.ItemsSource = purchases;
        summary.Text = !store.IsAvailable ? "Customer data could not be loaded."
            : person is null ? "Select a customer to see purchase history."
            : $"{person.Name}   |   {purchases.Length} purchases   |   LKR {purchases.Sum(item => item.Total):N2}   |   {purchases.Sum(item => (long)item.Points):N0} points";
    }

    private void Edit(Customer? existing)
    {
        var panel = new StackPanel();
        var name = Ui.Field(panel, "Name", existing?.Name ?? "");
        var phone = Ui.Field(panel, "Phone with country code, e.g. +94771234567", existing?.Phone ?? "");
        var email = Ui.Field(panel, "Email (optional)", existing?.Email ?? "");
        var notes = Ui.Field(panel, "Notes (optional)", existing?.Notes ?? "");
        var consent = new CheckBox
        {
            Content = "Customer agrees to receive messages", IsChecked = existing?.AllowMessages == true,
            Margin = new Thickness(0, 0, 0, 12)
        };
        panel.Children.Add(consent);
        ProductsView.Dialog(this, existing is null ? "Add Customer" : "Edit Customer", panel, "Save Customer", () =>
        {
            var number = CustomerStore.Digits(phone.Text);
            if (name.Text.Trim().Length == 0 || !phone.Text.Trim().StartsWith('+') ||
                number.Length is < 7 or > 15 || number.StartsWith('0') ||
                phone.Text.Trim().Skip(1).Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '-' or '(' or ')')))
            {
                Ui.Notice("Enter a name and a phone number with its country code.");
                return false;
            }

            var customer = new Customer(existing?.Id ?? Guid.NewGuid(), name.Text.Trim(), "+" + number,
                email.Text.Trim(), notes.Text.Trim(), consent.IsChecked == true);
            if (!TrySave(() => store.SaveCustomer(customer)))
                return false;
            search.Clear();
            people.SelectedItem = store.Data.Customers.First(item => item.Id == customer.Id);
            return true;
        });
    }

    private void EditLoyalty()
    {
        var form = new StackPanel();
        var field = Ui.Field(form, "LKR spent to earn one point", store.Data.SpendPerPoint.ToString(CultureInfo.CurrentCulture));
        form.Children.Add(Ui.Text("Points are awarded on the final sale amount. Enter 0 to pause earning.", 13));
        ProductsView.Dialog(this, "Loyalty Settings", form, "Save Settings", () =>
        {
            if (!decimal.TryParse(field.Text, out var amount) || amount < 0 ||
                decimal.Round(amount, 2) != amount || amount > 1000000)
            {
                Ui.Notice("Enter an amount from LKR 0.00 to LKR 1,000,000.00.");
                return false;
            }
            return TrySave(() => store.SetSpendPerPoint(amount));
        });
    }

    private static bool TrySave(Action save)
    {
        try
        {
            save();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Ui.Notice(error.Message);
            return false;
        }
    }

    private static void AddColumn(DataGrid grid, string title, string property, string? format = null) =>
        grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(property) { StringFormat = format } });
}
