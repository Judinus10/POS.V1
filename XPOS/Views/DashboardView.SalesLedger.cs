using Xpos.Application.Finance;
using Xpos.Application.Settings;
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
            var data=LocalPosStore.ReadDocument(d=>(Ledger:SalesManagementStore.From(d),Drawer:DrawerService.From(d),Zone:SettingsService.From(d).Zone()));var ledger=data.Ledger;if(App.Backend.DemoEnabled&&ledger.Receipts.Length==0&&data.Drawer.Sessions.Length==0&&data.Drawer.Movements.Length==0)return;
            var today=ReportingEngine.Local(DateTimeOffset.UtcNow,data.Zone).Date;var scope=ledger.Receipts.Where(s=>s.BranchId=="local"&&!ledger.IsVoided(s)).ToArray();
            var metrics=SalesReporting.Metrics(ledger,scope,today,today,data.Zone);
            StoreDate.Text=today.ToString("dd MMMM yyyy, dddd");Metrics.Children.Clear();
            AddMetric("Today's Sales",Money(metrics.Gross),DashboardIcons.Bag,"#EEF8E9","#176500");AddMetric("Transactions",metrics.Transactions.ToString(),DashboardIcons.Receipt,"#E8F0FF","#164CC4");AddMetric("Discounts",Money(metrics.Discounts),DashboardIcons.Tag,"#F3EDFC","#6840A9");AddMetric("Refunds",Money(metrics.Refunds),DashboardIcons.Refund,"#FBEDEF","#AC3645",false);
            actualReceipts=scope.Where(s=>ReportingEngine.Local(s.At,data.Zone).Date==today).OrderByDescending(s=>s.At).Select(s=>new ReceiptRow(s.Code,ReportingEngine.Local(s.At,data.Zone).ToString("hh:mm tt"),s.Pricing.Lines.Sum(l=>l.Quantity).ToString("0.###")+" units",s.Payment,s.Pricing.Total)).ToArray();
            DrawerRows.Children.Clear();
            var session=data.Drawer.Active??data.Drawer.ForDay(today);
            if(session!=null)
            {
                var t=data.Drawer.Totals(session);AddDrawerRow("Opening Cash",t.Opening);AddDrawerRow("Cash Sales",t.Sales);AddDrawerRow("Cash Refunds",t.Refunds);AddDrawerRow("Cash In / Out",t.In-t.Out);AddDrawerRow(session.ClosedAt!=null?"Expected at Close":"Expected Cash",session.ExpectedAtClose??t.Expected,true);
            }
            else
            {
                AddDrawerRow("Opening Cash",0);AddDrawerRow("Cash Sales",scope.Where(s=>ReportingEngine.Local(s.At,data.Zone).Date==today).Sum(s=>PaymentRules.Cash(s)));AddDrawerRow("Cash Refunds",SalesReporting.CashRefunds(ledger,today,data.Zone));AddDrawerRow("Cash In / Out",0);AddDrawerRow("Expected Cash",0,true);
                foreach(var index in new[]{0,3,4})if(DrawerRows.Children[index] is System.Windows.Controls.Border row&&row.Child is System.Windows.Controls.DockPanel dock&&dock.Children[0] is System.Windows.Controls.TextBlock value)value.Text=index==4?"No open drawer":"Not recorded";
            }
            UpdateReceipts();
        }
        catch(Exception e){actualReceipts=[];Metrics.Children.Clear();DrawerRows.Children.Clear();StoreDate.Text="Dashboard data unavailable";UpdateReceipts();Ui.Notice("Dashboard sales could not load: "+e.Message);}
    }
}
