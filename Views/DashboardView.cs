using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public class DashboardView : UserControl
{
    public DashboardView(Action checkout, Action history)
    {
        var page = Ui.Page(this, "Store overview");
        page.Children.Add(Ui.Text(DateTime.Today.ToString("dddd, dd MMMM yyyy")));
        var actions = new Grid();
        actions.ColumnDefinitions.Add(new()); actions.ColumnDefinitions.Add(new());
        var sale = new StackPanel();
        sale.Children.Add(Ui.Text("Ready for the next customer",22));
        sale.Children.Add(Ui.Button("New Sale    F2", checkout,true));
        var primary = Ui.Card(sale);
        actions.Children.Add(primary);
        var held = new StackPanel();
        held.Children.Add(Ui.Text("Held bills",22));
        held.Children.Add(Ui.Text("No bills held in this preview"));
        held.Children.Add(Ui.Button("Open checkout",checkout));
        var heldCard = Ui.Card(held); Grid.SetColumn(heldCard,1); actions.Children.Add(heldCard);
        page.Children.Add(actions);
        page.Children.Add(Ui.Card(Ui.Text("Today’s sales    LKR 9,145.00         •         3 transactions",22)));
        page.Children.Add(Ui.Text("Recent sales",22));
        page.Children.Add(new DataGrid { ItemsSource = Samples.Sales, Height=210 });
        page.Children.Add(Ui.Button("Find receipt / View history",history));
    }
}
