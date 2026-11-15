using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public class ProductsView : UserControl
{
    public ProductsView()
    {
        var page=Ui.Page(this,"Products");
        var search=Ui.Field(page,"Search name or barcode");
        var grid=new DataGrid { ItemsSource=Samples.Products, Height=320 };
        search.TextChanged+=(_,_)=>grid.ItemsSource=Samples.Products.Where(p=>p.Name.Contains(search.Text,StringComparison.OrdinalIgnoreCase)||p.Barcode.Contains(search.Text)).ToList();
        page.Children.Add(grid);
        var name=Ui.Field(page,"Product name");
        var barcode=Ui.Field(page,"Barcode");
        var price=Ui.Field(page,"Selling price (LKR)");
        page.Children.Add(Ui.Button("Add sample product",()=>{
            if(string.IsNullOrWhiteSpace(name.Text)||string.IsNullOrWhiteSpace(barcode.Text)||!decimal.TryParse(price.Text,out var amount)||amount<0) { Ui.Notice("Enter a name, barcode, and valid price."); return; }
            if(Samples.Products.Any(p=>p.Barcode==barcode.Text)) { Ui.Notice("That barcode already exists."); return; }
            Samples.Products.Add(new(barcode.Text,name.Text,"Grocery",amount));
            grid.ItemsSource=Samples.Products.ToList();
            name.Clear();barcode.Clear();price.Clear();
        },true));
    }
}
