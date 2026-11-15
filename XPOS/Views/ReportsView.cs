using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public class ReportsView : UserControl
{
    public ReportsView()
    {
        var page=Ui.Page(this,"Reports");
        page.Children.Add(Ui.Text("Sample daily summary"));
        foreach(var group in Samples.Sales.GroupBy(s=>s.Payment))
            page.Children.Add(Ui.Card(Ui.Text($"{group.Key} sales    LKR {group.Sum(s=>s.Total):N2}    •    {group.Count()} transactions",22)));
        page.Children.Add(Ui.Card(Ui.Text($"Total sales    LKR {Samples.Sales.Sum(s=>s.Total):N2}",24)));
        page.Children.Add(Ui.Text("Figures reflect the sample receipts. Preview checkout does not post transactions."));
    }
}
