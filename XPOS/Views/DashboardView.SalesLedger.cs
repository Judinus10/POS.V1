using Xpos.Application.Checkout;
using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public partial class DashboardView
{
    private ReceiptRow[]? actualReceipts;
    private void RefreshActualSales()
    {
        try
        {
            var ledger=SalesManagementStore.Read();if(App.Backend.DemoEnabled&&ledger.Receipts.Length==0)return;
            var today=SalesReporting.Today;var scope=ledger.Receipts.Where(s=>s.BranchId=="local"&&!ledger.IsVoided(s)).ToArray();var metrics=SalesReporting.Metrics(ledger,scope,today,today);
            StoreDate.Text=today.ToString("dd MMMM yyyy, dddd");Metrics.Children.Clear();
            AddMetric("Today's Sales",Money(metrics.Gross),DashboardIcons.Bag,"#EEF8E9","#176500");AddMetric("Transactions",metrics.Transactions.ToString(),DashboardIcons.Receipt,"#E8F0FF","#164CC4");AddMetric("Discounts",Money(metrics.Discounts),DashboardIcons.Tag,"#F3EDFC","#6840A9");AddMetric("Refunds",Money(metrics.Refunds),DashboardIcons.Refund,"#FBEDEF","#AC3645",false);
            actualReceipts=scope.Where(s=>s.At.Date==today).OrderByDescending(s=>s.At).Take(5).Select(s=>new ReceiptRow(s.Code,s.At.ToString("hh:mm tt"),s.Pricing.Lines.Sum(l=>l.Quantity).ToString("0.###")+" units",s.Payment,s.Pricing.Total)).ToArray();
            DrawerRows.Children.Clear();AddDrawerRow("Opening Cash",0);AddDrawerRow("Cash Sales",scope.Where(s=>s.At.Date==today).Sum(s=>PaymentRules.Cash(s)));AddDrawerRow("Cash Refunds",SalesReporting.CashRefunds(ledger,today));AddDrawerRow("Cash In / Out",0);AddDrawerRow("Expected Cash",0,true);
            // Opening float and manual movement persistence are not connected in the current app: never present a made-up expected balance.
            foreach(var index in new[]{0,3,4})if(DrawerRows.Children[index] is System.Windows.Controls.Border row&&row.Child is System.Windows.Controls.DockPanel dock&&dock.Children[0] is System.Windows.Controls.TextBlock value)value.Text=index==4?"Unavailable":"Not recorded";
            UpdateReceipts();
        }
        catch(Exception e){Ui.Notice("Dashboard sales could not load: "+e.Message);}
    }
}
