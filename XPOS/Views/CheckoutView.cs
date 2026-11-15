using System.Collections.ObjectModel;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public class CheckoutView : UserControl
{
    private readonly ObservableCollection<Product> cart = [];
    private readonly List<List<Product>> held = [];
    private readonly TextBlock total = Ui.Text("Total   LKR 0.00",24);
    public CheckoutView()
    {
        var page = Ui.Page(this,"Checkout");
        var input = Ui.Field(page,"Scan barcode or search product");
        var results = new ListBox { ItemsSource=Samples.Products, DisplayMemberPath="Name", Height=125 };
        input.TextChanged += (_,_) => results.ItemsSource = Samples.Products.Where(p => p.Name.Contains(input.Text,StringComparison.OrdinalIgnoreCase) || p.Barcode.Contains(input.Text)).ToList();
        page.Children.Add(results);
        page.Children.Add(Ui.Button("Add selected item",() => { if(results.SelectedItem is Product p) { cart.Add(p); Refresh(); } }));
        var grid = new DataGrid { ItemsSource=cart, Height=200 }; page.Children.Add(grid);
        var actions = new WrapPanel();
        actions.Children.Add(Ui.Button("Remove selected",() => { if(grid.SelectedItem is Product p) { cart.Remove(p); Refresh(); } }));
        actions.Children.Add(Ui.Button("Hold bill",() => { if(cart.Count==0) return; held.Add(cart.ToList()); cart.Clear(); Refresh(); }));
        actions.Children.Add(Ui.Button("Resume oldest held bill",() => {
            if(cart.Count>0) { Ui.Notice("Hold or clear the current bill first."); return; }
            if(held.Count==0) { Ui.Notice("No held bills."); return; }
            foreach(var item in held[0]) cart.Add(item); held.RemoveAt(0); Refresh();
        }));
        actions.Children.Add(Ui.Button("Clear bill",() => { cart.Clear(); Refresh(); }));
        page.Children.Add(actions); page.Children.Add(total);
        var cash = Ui.Field(page,"Cash received (LKR)");
        page.Children.Add(Ui.Button("Preview cash payment",() => {
            if(cart.Count==0) { Ui.Notice("Add an item first."); return; }
            if(!decimal.TryParse(cash.Text,out var received) || received<cart.Sum(p=>p.Price)) { Ui.Notice("Enter enough cash to cover the total."); return; }
            Ui.Notice($"Payment preview\nTotal LKR {cart.Sum(p => p.Price):N2}\nChange LKR {received - cart.Sum(p => p.Price):N2}\nNo sale has been saved.");
        },true));
    }
    private void Refresh() => total.Text=$"Total   LKR {cart.Sum(p=>p.Price):N2}     •     {cart.Count} items";
}
