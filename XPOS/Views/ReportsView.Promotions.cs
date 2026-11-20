using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private bool actualReport;private CompletedReceipt[] completed=[];private SalesLedgerSnapshot? salesLedger;private CompletedReceipt[] reportScope=[];
    private bool LoadCompletedReport()
    {
        try
        {
            salesLedger=SalesManagementStore.Read();actualReport=salesLedger.Receipts.Length>0;if(!actualReport)return false;
            reportScope=salesLedger.Receipts.Where(r=>r.BranchId=="local"&&!salesLedger.IsVoided(r)&&(payment.SelectedIndex<=0||r.Payment==payment.SelectedItem as string)).ToArray();
            completed=reportScope.Where(r=>r.At.Date>=start.Date&&r.At.Date<=end.Date).ToArray();
            report=reportScope.Select(r=>r.Payment).Distinct().Select(method=>
            {var metrics=SalesReporting.Metrics(salesLedger,reportScope.Where(s=>s.Payment==method),start,end);return new Payment(method,metrics.Transactions,metrics.Net,metrics.Discounts,metrics.Refunds,method=="Cash"?"#165E08":method=="Card"?"#70C907":"#C4F4A7"){FinalSaleBasis=true};}).Where(p=>p.Count>0||p.Refund>0).ToArray();return true;
        }
        catch(Exception error){actualReport=true;salesLedger=null;reportScope=[];completed=[];report=[];Ui.Notice("Sales report could not load: "+error.Message);return true;}
    }
    private string[][] ActualBreakdown(decimal net)
    {
        var lines=salesLedger==null?[]:SalesReporting.ActivityLines(salesLedger,reportScope,start,end);
        return selectedReport switch
        {
            1=>lines.GroupBy(l=>l.ProductId?.ToString()??l.Barcode).OrderByDescending(g=>g.Sum(l=>l.Quantity)).Select(g=>new[]{g.First().Name,g.Sum(l=>l.Quantity).ToString("0.###"),Number(g.Sum(l=>l.Net))}).ToArray(),
            2=>lines.GroupBy(l=>l.Category).Select(g=>new[]{g.Key,Share(g.Sum(l=>l.Net),net),Number(g.Sum(l=>l.Net))}).ToArray(),
            3=>lines.GroupBy(l=>l.At.Date).OrderBy(g=>g.Key).Select(g=>new[]{g.Key.ToString("dd MMM yyyy"),completed.Count(r=>r.At.Date==g.Key).ToString(),Number(g.Sum(l=>l.Net))}).ToArray(),
            _=>lines.GroupBy(l=>l.Operator).Select(g=>new[]{g.Key,completed.Count(r=>r.Operator==g.Key).ToString(),Number(g.Sum(l=>l.Net))}).ToArray()
        };
    }
}
