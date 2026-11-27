using Xpos.Application.Checkout;
using Xpos.Application.Finance;
using Xpos.UI.Models;
using Xpos.UI.Controls;
namespace Xpos.UI.Views;
public sealed partial class FinanceView
{
    private SalesLedgerSnapshot? actualLedger;
    private DrawerState drawerState = new([],[]);
    private bool ledgerReady;
    private bool preview;
    private DrawerSession? SelectedSession => drawerState.ForDay(date);
    private void RefreshActualLedger()
    {
        try
        {
            var data = LocalPosStore.ReadDocument(d=>(Ledger:SalesManagementStore.From(d),Drawer:DrawerService.From(d)));
            actualLedger=data.Ledger;drawerState=data.Drawer;ledgerReady=true;
            preview=App.Backend.DemoEnabled&&data.Ledger.Receipts.Length==0&&data.Drawer.Sessions.Length==0&&data.Drawer.Movements.Length==0;
        }
        catch(Exception e){ledgerReady=false;preview=false;actualLedger=null;drawerState=new([],[]);Ui.Notice("Finance data could not load: "+e.Message);}
    }
    private Entry[] LedgerEntries()
    {
        if(preview&&date==PreviewDay)return entries.ToArray();
        if(!ledgerReady||actualLedger==null)return [];
        if(SelectedSession is DrawerSession session)
            return drawerState.Movements.Where(m=>m.SessionId==session.Id).Select(m=>new Entry(m.At.DateTime,m.Kind=="Cash Refund"?CashOut:m.Kind,m.Description+" · "+m.Operator,m.Amount)).ToArray();
        var real=actualLedger.Receipts.Where(s=>s.BranchId=="local"&&PaymentRules.Cash(s)>0&&!actualLedger.IsVoided(s)).Select(s=>new Entry(s.At.DateTime,Sale,"Sale "+s.Code,PaymentRules.Cash(s)));
        var refunds=actualLedger.Management.Payments.Where(p=>p.BranchId=="local"&&p.CashAmount()>0).Select(p=>new Entry(p.At.DateTime,CashOut,"Cash refund "+(actualLedger.Management.Returns.FirstOrDefault(r=>r.Id==p.ReturnId)?.Reference??p.ReturnId.ToString()),-p.CashAmount()));
        return [..real,..refunds];
    }
    private void ShowReconciliation()
    {
        Refresh();
        if(!ledgerReady||actualLedger==null)return;
        var sales=actualLedger.Receipts.Where(s=>s.BranchId=="local"&&!actualLedger.IsVoided(s)&&s.At.Date==date).ToArray();
        var refunds=actualLedger.Management.Payments.Where(p=>p.BranchId=="local"&&p.At.Date==date).ToArray();
        var payments=sales.SelectMany(s=>s.Payments.Length==0?new[]{new SalePaymentSnapshot(s.Payment,s.Pricing.Total)}:s.Payments).ToArray();
        var settled=refunds.SelectMany(p=>p.Tender).ToArray();
        var methods=payments.Concat(settled).Select(p=>p.Method).Concat(new[]{"Cash","Card","Other"}).Distinct().ToArray();
        var lines=methods.Select(m=>$"{m}: sales {Money(payments.Where(p=>p.Method==m).Sum(p=>p.Amount))}  |  refunds {Money(settled.Where(p=>p.Method==m).Sum(p=>p.Amount))}");
        var expenses=-drawerState.Movements.Where(m=>m.Kind=="Expense"&&m.At.Date==date).Sum(m=>m.Amount);
        var unassigned=drawerState.Movements.Where(m=>m.SessionId==null&&m.At.Date==date).Sum(m=>m.Amount);
        var summary=$"{date:dd MMM yyyy} · Recorded activity (not a profit report)\n\n"+string.Join("\n",lines)+$"\n\nGross sales: {Money(sales.Sum(s=>s.Pricing.Total))}\nSettled refunds: {Money(refunds.Sum(p=>p.Amount))}\nCash expenses: {Money(expenses)}\nNet cash recorded outside sessions (since Phase 9): {Money(unassigned)}\n\nIncludes daily recorded activity even outside the selected drawer session. Historical cost and non-cash expense accounting are not included.";
        System.Windows.MessageBox.Show(System.Windows.Window.GetWindow(this),summary,"Daily Reconciliation");
    }
}
