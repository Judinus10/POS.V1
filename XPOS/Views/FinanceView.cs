using System.Collections.ObjectModel;
using System.Windows.Controls;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public record CashEntry(string Type,string Reason,decimal Amount);
public class FinanceView : UserControl
{
    public FinanceView()
    {
        var page=Ui.Page(this,"Finance");
        page.Children.Add(Ui.Text("Cash drawer preview • All entries below affect cash"));
        var entries=new ObservableCollection<CashEntry>();
        var kind=new ComboBox { ItemsSource=new[]{"Expense","Cash added","Cash withdrawn"}, SelectedIndex=0 };
        page.Children.Add(Ui.Text("Movement type"));page.Children.Add(kind);
        var reason=Ui.Field(page,"Reason");
        var amount=Ui.Field(page,"Amount (LKR)");
        var expected=Ui.Text("Expected cash    LKR 1,245.00",24);
        page.Children.Add(Ui.Button("Add preview entry",()=>{
            if(string.IsNullOrWhiteSpace(reason.Text)||!decimal.TryParse(amount.Text,out var value)||value<=0) { Ui.Notice("Enter a reason and positive amount."); return; }
            entries.Add(new(kind.SelectedItem.ToString()!,reason.Text,value));
            expected.Text=$"Expected cash    LKR {1245m+entries.Sum(e=>e.Type=="Cash added"?e.Amount:-e.Amount):N2}";
            reason.Clear();amount.Clear();
        },true));
        page.Children.Add(new DataGrid {ItemsSource=entries,Height=180});
        page.Children.Add(Ui.Text("Opening cash LKR 0.00 + sample cash sales LKR 1,245.00"));
        page.Children.Add(expected);
        var counted=Ui.Field(page,"Counted cash (LKR)");
        page.Children.Add(Ui.Button("Compare cash",()=>{
            if(!decimal.TryParse(counted.Text,out var value)||value<0) { Ui.Notice("Enter a valid cash count.");return; }
            var balance=1245m+entries.Sum(e=>e.Type=="Cash added"?e.Amount:-e.Amount);
            Ui.Notice($"Cash difference LKR {value - balance:N2}\nPositive means extra cash. Negative means a shortage.");
        }));
    }
}
