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
        if(person.Active) { Item("Adjust Points", Star, ()=>ChangePoints(person,false)); Item("Redeem Non-cash Reward", Star, ()=>ChangePoints(person,true)); }
        menu.Items.Add(new Separator { Style = (Style)FindResource("ProductMenuSeparator") });
        Item(person.Active ? "Deactivate" : "Activate", People, () => ChangeStatus(person));
        var more = Action("", () => { }, "M 12,3 V 5 M 12,11 V 13 M 12,19 V 21");
        more.ToolTip = "More customer actions"; more.ContextMenu = menu;
        System.Windows.Automation.AutomationProperties.SetName(more, "More actions for " + person.Name);
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        edit.Margin = new Thickness(0, 0, 6, 0); remove.Margin = new Thickness(0, 0, 6, 0);
        return Horizontal(edit, remove, more);
    }

    private void ChangePoints(Customer person,bool reward)
    {
        var panel=new StackPanel();
        panel.Children.Add(Text($"Available points: {CustomerStore.CustomerBalance(store.Data,person.Id):N0}",16,true));
        panel.Children.Add(Text(reward?"Enter points for a non-cash reward already agreed with the customer. This does not change any bill.":"Enter a signed point amount (positive to add, negative to deduct).",13));
        var amount=new TextBox{Margin=new Thickness(0,10,0,10)};panel.Children.Add(amount);
        panel.Children.Add(Text("Reason / reward description (required)",14));
        var reason=new TextBox{MaxLength=250,Margin=new Thickness(0,5,0,10)};panel.Children.Add(reason);
        var feedback=Text("",13,color:Paint("#AD2325"));panel.Children.Add(feedback);
        var operation=Guid.NewGuid();
        CustomerModal(reward?"Redeem Non-cash Reward":"Adjust Loyalty Points",panel,"Confirm",()=>
        {
            if(!long.TryParse(amount.Text,out var points)||points==0||reward&&points<0){feedback.Text="Enter a valid point amount.";return false;}
            return TrySave(()=>store.AdjustPoints(person.Id,reward?-points:points,reason.Text,operation,reward));
        });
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
