using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class CustomersView
{
    private bool deleting;
    private StackPanel CustomerActions(Customer person, Button edit, Button remove)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("ProductMenu"), FontFamily = FontFamily };
        menu.Resources.MergedDictionaries.Add(CustomerResources());
        void Item(string title, string icon, Action action)
        {
            var item = new MenuItem { Header = title, Icon = Icon(icon, 18) };
            item.Click += (_, _) => { menu.IsOpen = false; action(); }; menu.Items.Add(item);
        }
        Item("View Customer Details", People, () => ShowDetails(person, 0));
        Item("Purchase History", Cart, () => ShowDetails(person, 1));
        Item("Loyalty History", Star, () => ShowDetails(person, 2));
        menu.Items.Add(new Separator { Style = (Style)FindResource("ProductMenuSeparator") });
        Item(person.Active ? "Deactivate" : "Activate", People, () => ChangeStatus(person));
        var more = Action("", () => { }, "M 12,3 V 5 M 12,11 V 13 M 12,19 V 21");
        more.ToolTip = "More customer actions"; more.ContextMenu = menu;
        System.Windows.Automation.AutomationProperties.SetName(more, "More actions for " + person.Name);
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        edit.Margin = new Thickness(0, 0, 6, 0); remove.Margin = new Thickness(0, 0, 6, 0);
        return Horizontal(edit, remove, more);
    }

    private void ChangeStatus(Customer selected)
    {
        var person = store.Data.Customers.FirstOrDefault(p => p.Id == selected.Id);
        if (person == null) return;
        var action = person.Active ? "Deactivate" : "Activate";
        if (MessageBox.Show(Window.GetWindow(this), $"{action} {person.Name}? Purchase and loyalty history will be retained.",
            "Customer Status", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            TrySave(() => store.SetCustomerActive(person.Id, !person.Active));
    }

    private void DeleteCustomer(Customer person)
    {
        if (deleting) return; deleting = true;
        try
        {
            var snapshot = store.Data;
            if (snapshot.Purchases.Any(p => p.CustomerId == person.Id) || snapshot.LoyaltyHistory.Any(p => p.CustomerId == person.Id))
            {
                if (!person.Active) { Xpos.UI.Controls.Ui.Notice("This inactive customer is retained for purchase and loyalty history."); return; }
                if (MessageBox.Show(Window.GetWindow(this), "This customer has purchase or loyalty history. Deactivate the account instead?",
                    "Preserve Customer History", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    TrySave(() => store.SetCustomerActive(person.Id, false));
                return;
            }
            if (MessageBox.Show(Window.GetWindow(this), $"Permanently delete {person.Name}? This cannot be undone.", "Delete Customer",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) TrySave(() => store.DeleteCustomer(person.Id));
        }
        finally { deleting = false; }
    }

    private void ExportCsv()
    {
        var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "customers.csv" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        // All matching rows across every page, never just the visible page.
        TrySave(() =>
        {
            var lines = filtered.Select(row => FormattableString.Invariant(
                $"{CustomerRules.CsvCell(row.Person.Name)},{CustomerRules.CsvCell(row.Person.Phone)},{CustomerRules.CsvCell(row.Person.Email)},{row.Purchases},{row.Spent:0.00},{row.Points},{(row.Person.Active ? "Active" : "Inactive")}"));
            File.WriteAllLines(dialog.FileName, lines.Prepend("Customer Name,Phone,Email,Total Purchases,Total Spent (LKR),Points,Status"), new System.Text.UTF8Encoding(true));
        });
    }
}
