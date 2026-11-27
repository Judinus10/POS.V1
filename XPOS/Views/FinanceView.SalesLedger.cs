using Xpos.Application.Checkout;
using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public sealed partial class FinanceView
{
    private SalesLedgerSnapshot? actualLedger;private bool actualDateSet;
    private void RefreshActualLedger()
    {
        try{var state=SalesManagementStore.Read();actualLedger=App.Backend.DemoEnabled&&state.Receipts.Length==0?null:state;}
        catch(Exception e){Ui.Notice("Finance sales/refunds could not load: "+e.Message);actualLedger=new([],new(),new([],[],100,1249));}
    }
    private Entry[] LedgerEntries()
    {
        if(actualLedger==null)return entries.ToArray();
        var real=actualLedger.Receipts.Where(s=>s.BranchId=="local"&&PaymentRules.Cash(s)>0&&!actualLedger.IsVoided(s)).Select(s=>new Entry(s.At.DateTime,Sale,"Sale "+s.Code,PaymentRules.Cash(s)));
        var refunds=actualLedger.Management.Payments.Where(p=>p.BranchId=="local"&&p.CashAmount()>0).Select(p=>new Entry(p.At.DateTime,CashOut,"Cash refund "+actualLedger.Management.Returns.First(r=>r.Id==p.ReturnId).Reference,-p.CashAmount()));
        return [..real,..refunds,..entries.Skip(App.Backend.DemoEnabled?8:0)];
    }
}
