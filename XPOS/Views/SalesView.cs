using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public class SalesView : UserControl
{
    public SalesView()
    {
        var page=Ui.Page(this,"Sales history");
        var search=Ui.Field(page,"Find receipt");
        var grid=new DataGrid { ItemsSource=Samples.Sales, Height=320 };
        search.TextChanged+=(_,_)=>grid.ItemsSource=Samples.Sales.Where(s=>s.Receipt.Contains(search.Text,StringComparison.OrdinalIgnoreCase)).ToList();
        page.Children.Add(grid);
        page.Children.Add(Ui.Button("View selected receipt",()=>{
            if (grid.SelectedItem is Sale sale) Ui.Notice($"{sale.Receipt}\n{sale.Time}\n{sale.Payment}\nTotal LKR {sale.Total:N2}\nSample receipt summary");
            else Ui.Notice("Select a receipt.");
        }));
    }
}
