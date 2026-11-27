using Xpos.Application.Finance;
using Xpos.Application.Checkout;
using Xpos.UI.Models;
using Xpos.Application.Security;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.UI.Controls;

namespace Xpos.UI.Views;

public sealed partial class FinanceView : UserControl
{
    private const string Sale = "Sales", Expense = "Expense", CashIn = "Cash In", CashOut = "Cash Out";
    private static readonly DateTime PreviewDay = new(2026, 11, 15);
    private record Entry(DateTime At, string Type, string Description, decimal Amount);
    private record Drawer(decimal Opening, decimal Sales, decimal In, decimal Out)
    {
        public decimal Expected => Opening + Sales + In - Out;
    }

    private readonly List<Entry> entries =
    [
        Sample(8, 32, Sale, "Sale RCP-001241", 1980),
        Sample(8, 55, Sale, "Sale RCP-001242", 680),
        Sample(9, 20, Sale, "Sale RCP-001243", 2150),
        Sample(10, 15, Sale, "Sale RCP-001246", 5320),
        Sample(11, 5, Expense, "Delivery payment", -500),
        Sample(12, 30, CashIn, "Add change (float)", 500),
        Sample(14, 18, Sale, "Sale RCP-001247", 1245),
        Sample(16, 10, Sale, "Sale RCP-001248", 2580)
    ];
    private readonly TextBox counted = new();
    private TextBlock? dateCaption;
    private System.Windows.Controls.Calendar? dateCalendar;
    private bool updatingDate;
    private bool updatingCount;
    private Guid? displayedSession;
    private readonly StackPanel rows = new();
    private readonly Grid filters = Columns(.9, 1, 1, 1.05, 1.18);
    private readonly Grid cards = Columns(.99, 1.05, 1.07, 1.04);
    private readonly StackPanel summary = new();
    private readonly TextBlock difference = Text("", 19, true);
    private readonly Border differenceRow = new();
    private readonly TextBlock closingTitle = Text("Closing", 19, true);
    private readonly Button closeButton;
    private readonly List<Button> movementActions = [];
    private DateTime date = PreviewDay;
    private string filter = "All";

    public FinanceView()
    {
        RefreshActualLedger();
        date=drawerState.Active?.Day??(preview?PreviewDay:SalesReporting.Today);
        closeButton = FinanceButton("Close Day (F10)", CloseDay, Tick, primary: true);
        Content = Build();
        Focusable = true;
        Loaded += (_, _) => { RefreshActualLedger();ChooseDate(drawerState.Active?.Day??(preview?PreviewDay:SalesReporting.Today));Focus(); };
        counted.TextChanged += (_, _) =>
        {
            if(!updatingCount) UpdateDifference();
        };
        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.F7: AddMovement(Expense); break;
                case Key.F8: AddMovement(CashIn); break;
                case Key.F9: AddMovement(CashOut); break;
                case Key.F10: CloseDay(); break;
                default: return;
            }
            e.Handled = true;
        };
        Refresh();
    }

    private static Entry Sample(int hour, int minute, string type, string description, decimal amount) =>
        new(PreviewDay.AddHours(hour).AddMinutes(minute), type, description, amount);

    private Drawer DayTotals()
    {
        if(SelectedSession is DrawerSession session)
        {
            var t=drawerState.Totals(session);return new(t.Opening,t.Sales,t.In,t.Out+t.Refunds);
        }
        var movements=LedgerEntries().Where(e=>e.At.Date==date).ToArray();
        if(preview&&date==PreviewDay)return new(10000,12450,movements.Where(e=>e.Type==CashIn).Sum(e=>e.Amount),-movements.Where(e=>e.Type is Expense or CashOut).Sum(e=>e.Amount));
        return new(0,movements.Where(e=>e.Type==Sale).Sum(e=>e.Amount),0,-movements.Where(e=>e.Type==CashOut).Sum(e=>e.Amount));
    }

    private void ChooseDate(DateTime newDate)
    {
        date=newDate.Date;
        updatingDate=true;
        try { if(dateCaption!=null)dateCaption.Text=date.ToString("dd MMM yyyy",CultureInfo.InvariantCulture); if(dateCalendar!=null){dateCalendar.SelectedDate=date;dateCalendar.DisplayDate=date;} }
        finally { updatingDate=false; }
        displayedSession=null;
        Refresh();
    }

    private void AddMovement(string kind)
    {
        if(!AccessPolicy.Allows(App.Auth.Current,Permission.Finance)){Ui.Notice("Finance access denied.");return;}
        Refresh();
        if(SelectedSession is not DrawerSession session||session.ClosedAt!=null){Ui.Notice("Open or select the active drawer first.");return;}
        var form=new StackPanel();var description=Ui.Field(form,"Description / reason");var amountField=Ui.Field(form,"Amount (LKR)");var operation=Guid.NewGuid();
        ProductsView.Dialog(this,kind,form,"Save Transaction",()=>{
            if(!TryAmount(amountField.Text,out var amount)||amount<=0){Ui.Notice("Enter a positive amount with up to two decimal places.");return false;}
            try { DrawerService.Movement(session.Id,operation,kind,amount,description.Text);filter="All";Refresh();return true; }
            catch(Exception e){Ui.Notice(e.Message);return false;}
        });
    }

    private void CloseDay()
    {
        if(!AccessPolicy.Allows(App.Auth.Current,Permission.Finance)){Ui.Notice("Finance access denied.");return;}
        if(!ledgerReady)return;
        var session=SelectedSession;
        if(session==null)
        {
            if(drawerState.Active is DrawerSession active){ChooseDate(active.Day);return;}
            var today=SalesReporting.Today;if(date!=today&&!preview){Ui.Notice("Select today's business date to open a drawer.");return;}
            var form=new StackPanel();var opening=Ui.Field(form,"Opening cash (LKR)");opening.Text="0.00";
            ProductsView.Dialog(this,"Open Cash Drawer",form,"Open Drawer",()=>{
                if(!TryAmount(opening.Text,out var value)){Ui.Notice("Enter a valid opening amount.");return false;}
                try{var opened=DrawerService.Open(value);ChooseDate(opened.Day);return true;}catch(Exception e){Ui.Notice(e.Message);return false;}
            });return;
        }
        if(session.ClosedAt!=null)return;
        if(!TryAmount(counted.Text,out var amount)){Ui.Notice("Enter actual counted cash.");counted.Focus();return;}
        var balance=amount-DayTotals().Expected;
        var closeForm=new StackPanel();closeForm.Children.Add(Text("Expected: "+Money(DayTotals().Expected)+"  |  Difference: "+SignedMoney(balance),13,true));
        var reason=Ui.Field(closeForm,"Cash difference reason / closing note");
        ProductsView.Dialog(this,"Close Cash Drawer",closeForm,"Confirm Close",()=>{
            try{DrawerService.Close(session.Id,session.Revision,amount,reason.Text);Refresh();return true;}catch(Exception e){Ui.Notice(e.Message);Refresh();return false;}
        });
    }

    private void Refresh()
    {
        RefreshActualLedger();var session=SelectedSession;
        var isOpen=session!=null&&session.ClosedAt==null;
        var isClosed=session?.ClosedAt!=null;
        if(displayedSession!=session?.Id||isClosed||session==null)
        {
            updatingCount=true;try{counted.Text=isClosed?Number(session!.Counted!.Value):preview&&date==PreviewDay?"22,400.00":"";}finally{updatingCount=false;}
            displayedSession=session?.Id;
        }
        var totals=DayTotals();RenderCards(totals);RenderTransactions();RenderSummary(totals);
        counted.IsReadOnly=!isOpen;
        closeButton.IsEnabled=ledgerReady&&!isClosed&&(isOpen||drawerState.Active!=null||date==SalesReporting.Today||preview);
        closeButton.Content=Text(isOpen?"Close Drawer (F10)":drawerState.Active!=null?"View Active Drawer":"Open Drawer (F10)",14,true,System.Windows.Media.Brushes.White);
        closingTitle.Text=isClosed?"Drawer Closed":isOpen?"Drawer Open":preview&&date==PreviewDay?"Demo Preview":"No Open Drawer";
        closingTitle.ToolTip=session==null?null:$"Opened by {session.OpenedBy} at {session.OpenedAt:g} · Closed by {session.ClosedBy} at {session.ClosedAt:g} · Note: {session.DifferenceReason}";
        foreach(var action in movementActions)action.IsEnabled=ledgerReady&&isOpen;
        UpdateDifference();
    }

    private void UpdateDifference()
    {
        if(SelectedSession==null&&!(preview&&date==PreviewDay)){difference.Text="No drawer session";difference.Foreground=Ink;differenceRow.Background=Neutral;return;}
        if(!TryAmount(counted.Text,out var amount)){difference.Text="—";difference.Foreground=Ink;differenceRow.Background=Neutral;return;}
        var value=amount-(SelectedSession?.ExpectedAtClose??DayTotals().Expected);
        difference.Text=SignedMoney(value);difference.Foreground=value<0?Red:Green;differenceRow.Background=value<0?PaleRed:PaleGreen;
    }

    private static bool TryAmount(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value)
        && PaymentRules.IsMoney(value);

    private static string Number(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
    private static string Money(decimal value) => $"LKR {Number(value)}";
    private static string SignedMoney(decimal value) => (value < 0 ? "- " : value > 0 ? "+ " : "") + Money(Math.Abs(value));
}
