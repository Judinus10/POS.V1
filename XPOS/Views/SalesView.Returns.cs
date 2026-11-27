using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private void ProcessReturn()=>OpenReturn(false);
    private void OpenReturn(bool cancellation)
    {
        if(selected is not CompletedReceipt sale||!access.MayReturn(sale.BranchId)||ledger.IsVoided(sale)||cancellation&&ledger.ReturnsFor(sale.OperationId).Length>0)return;
        var state=ledger;var panel=new StackPanel();panel.Children.Add(Label(sale.Code+" · Original Total "+Money(sale.Pricing.Total),18,true));
        if(previewMode)panel.Children.Add(Label("UI Preview only · no payment, stock or database changes",13));
        panel.Children.Add(GridRow([2,1,1,1,1,1],["Product","Bought","Returned","Available","Return Qty","Refund"],36,true));
        var quantities=new Dictionary<int,TextBox>();var refunds=new Dictionary<int,TextBlock>();
        foreach(var line in sale.Pricing.Lines)
        {
            var previous=state.Returned(sale.OperationId,line.Key);var available=line.Quantity-previous;var row=GridOf(2,1,1,1,1,1);row.Margin=new Thickness(0,4,0,4);
            Place(row,Label(line.Name,13),0);Place(row,Label(line.Quantity.ToString("0.###"),13),1);Place(row,Label(previous.ToString("0.###"),13),2);Place(row,Label(available.ToString("0.###"),13),3);
            var input=new TextBox{Text=cancellation?available.ToString("0.###",CultureInfo.CurrentCulture):"",MinHeight=36,IsEnabled=available>0&&!cancellation,ToolTip="Blank means not selected"};quantities[line.Key]=input;Place(row,input,4,new Thickness(3));var refund=Label("—",13,true);refunds[line.Key]=refund;Place(row,refund,5,new Thickness(6));panel.Children.Add(row);
        }
        var disposition=new ComboBox{ItemsSource=new[]{"Do Not Restock","Return to Sellable Stock","Damaged / Unsellable"},SelectedIndex=0,MinHeight=40};var method=Label("Original tender only · Cash, then Card, then Other",13); var allocation=Label("",13,true);allocation.TextWrapping=TextWrapping.Wrap;
        var processing=new ComboBox{ItemsSource=new[]{"Pending (nothing paid yet)","All refund payments completed"},SelectedIndex=0,MinHeight=40};
        var reason=new ComboBox{ItemsSource=cancellation?new[]{"Sale Cancellation"}:new[]{"Damaged Product","Expired Product","Wrong Product","Customer Changed Mind","Quality Issue","Other"},SelectedIndex=cancellation?0:-1,MinHeight=40};
        void Field(string caption,FrameworkElement control){panel.Children.Add(Label(caption,13));control.Margin=new Thickness(0,4,0,9);panel.Children.Add(control);}
        Field("Return Stock Option",disposition);Field("Refund Method",method);panel.Children.Add(allocation);Field("Refund Handling (external or mixed)",processing);
        var reference=Ui.Field(panel,"Reconciliation reference (all external payments)");var confirmed=new CheckBox{Content="I verified all allocated payments, including any cash, were completed",Margin=new Thickness(0,6,0,8)};panel.Children.Add(confirmed);
        Field("Return Reason *",reason);var other=Ui.Field(panel,"Other reason (required for Other)");other.Visibility=Visibility.Collapsed;reason.SelectionChanged+=(_,_)=>other.Visibility=reason.SelectedItem as string=="Other"?Visibility.Visible:Visibility.Collapsed;
        var notes=Ui.Field(panel,"Optional return note");var total=Label("Refund Amount: LKR 0.00",20,true);total.Margin=new Thickness(0,10,0,10);panel.Children.Add(total);var error=Label("",13,color:Paint("#AD2325"));error.TextWrapping=TextWrapping.Wrap;panel.Children.Add(error);
        ReturnSelection[] Selection()=>sale.Pricing.Lines.Where(l=>!string.IsNullOrWhiteSpace(quantities[l.Key].Text)).Select(l=>
        {if(!decimal.TryParse(quantities[l.Key].Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var qty))throw new InvalidOperationException("Enter a valid quantity for "+l.Name);return new ReturnSelection(l.Key,qty,disposition.SelectedIndex switch{1=>StockDisposition.Sellable,2=>StockDisposition.Unsellable,_=>StockDisposition.DoNotRestock});}).ToArray();
        void Preview()
        {
            try{foreach(var f in refunds.Values)f.Text="—";var selectedLines=Selection();if(selectedLines.Length==0){total.Text="Refund Amount: LKR 0.00";allocation.Text="";error.Text="";processing.IsEnabled=reference.IsEnabled=confirmed.IsEnabled=false;return;}var lines=SalesManagementStore.Quote(state,sale,selectedLines,access);var parts=Xpos.Application.Checkout.RefundRules.Allocate(state,sale,lines.Sum(l=>l.Amount));foreach(var line in lines)refunds[line.LineKey].Text=line.Amount.ToString("N2");total.Text="Refund Amount: "+Money(lines.Sum(l=>l.Amount));allocation.Text=string.Join(" · ",parts.Select(p=>p.Method+": "+Money(p.Amount)));bool external=parts.Any(p=>p.Method!="Cash");processing.IsEnabled=reference.IsEnabled=confirmed.IsEnabled=external;error.Text="";}catch(Exception e){error.Text=e.Message;total.Text="Refund Amount: —";allocation.Text="";}
        }
        foreach(var input in quantities.Values)input.TextChanged+=(_,_)=>Preview();
        disposition.SelectionChanged+=(_,_)=>Preview();Preview();var operation=Guid.NewGuid();
        ShowModal(cancellation?"Cancel Completed Sale (Full Return)":"Process Return",panel,"Review Return",()=>
        {
            try
            {
                if(reason.SelectedIndex<0)throw new InvalidOperationException("Choose a return reason.");if(reason.SelectedItem as string=="Other"&&string.IsNullOrWhiteSpace(other.Text))throw new InvalidOperationException("Explain the Other reason.");
                var selection=Selection();if(previewMode&&selection.Any(l=>l.Disposition!=StockDisposition.DoNotRestock))throw new InvalidOperationException("Preview returns support Do Not Restock only. No real inventory is connected to sample receipts.");
                var lines=SalesManagementStore.Quote(state,sale,selection,access);var amount=lines.Sum(l=>l.Amount);var parts=Xpos.Application.Checkout.RefundRules.Allocate(state,sale,amount);var refundMethod=Xpos.Application.Checkout.RefundRules.Method(parts);var handling=parts.All(p=>p.Method=="Cash")?RefundHandling.CashPaid:processing.SelectedIndex==1?RefundHandling.ExternalConfirmed:RefundHandling.Pending;
                if(handling==RefundHandling.ExternalConfirmed&&(!confirmed.IsChecked.GetValueOrDefault()||string.IsNullOrWhiteSpace(reference.Text)))throw new InvalidOperationException("Confirm the external refund and enter a reference.");
                var request=new ReturnRequest(operation,sale.OperationId,selection,(string)reason.SelectedItem,string.Join(" · ",new[]{other.Visibility==Visibility.Visible?other.Text:"",notes.Text}.Where(s=>!string.IsNullOrWhiteSpace(s))),"Original",handling,reference.Text,state.Management.Revision,confirmed.IsChecked==true);
                if(!ConfirmReturn(sale,lines.Length,amount,string.Join(" · ",parts.Select(p=>p.Method+": "+Money(p.Amount))),handling))return false;
                SaleReturn saved;
                if(previewMode)
                {
                    saved=new(Guid.NewGuid(),operation,sale.OperationId,sale.Number,"PREVIEW-RTN-"+state.Management.NextReturn,DateTimeOffset.Now,"Preview Operator",sale.BranchId,lines,request.Reason,request.Note,refundMethod,handling,reference.Text,null,SalesManagementStore.Fingerprint(request)){Allocations=parts};
                    var data=state.Management;var payments=handling==RefundHandling.Pending||amount==0?data.Payments:data.Payments.Append(new RefundPayment(Guid.NewGuid(),saved.Id,saved.At,refundMethod,amount,reference.Text,"Preview Operator",sale.BranchId,operation){Allocations=parts}).ToArray();
                    previewLedger=ledger=state with{Management=data with{Returns=[..data.Returns,saved],Payments=payments,Revision=data.Revision+1,NextReturn=data.NextReturn+1}};
                }
                else saved=SalesManagementStore.Process(request,access);
                Search();Ui.Notice(previewMode?"Preview return recorded in memory only.":amount==0?"Return saved. No refund due.":handling==RefundHandling.Pending?"Return saved. Refund is pending; no payment was recorded.":"Return and refund saved.");
                if(MessageBox.Show(Window.GetWindow(this),"Print the return receipt?","Return Saved",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)PrintReturn(saved);return true;
            }
            catch(Exception e){error.Text=e.Message;return false;}
        },960,760);
    }
    private bool ConfirmReturn(CompletedReceipt sale,int count,decimal amount,string method,RefundHandling handling)
    {
        var panel=new StackPanel();foreach(var text in new[]{"Receipt: "+sale.Code,"Products: "+count,"Refund Amount: "+Money(amount),"Refund Method: "+method,"Processing: "+handling,(previewMode?"PREVIEW ONLY":handling==RefundHandling.CashPaid?"Confirm that the cash refund is being paid from the drawer.":handling==RefundHandling.Pending?"Do not pay any tender yet. Record all payments together when completed.":"Confirm all allocated payments have already been made. No gateway request will be sent.")})panel.Children.Add(Label(text,15));
        return ShowModal("Confirm Return",panel,"Confirm Return",()=>true,480,350);
    }
    private bool ShowModal(string title,FrameworkElement body,string confirm,Func<bool> save,int width=760,int height=600)
    {
        var owner=Window.GetWindow(this);var area=SystemParameters.WorkArea;var window=new Window{Owner=owner,Title=title,Width=Math.Min(width,area.Width-24),Height=Math.Min(height,area.Height-24),MaxHeight=area.Height-12,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,Background=Paint("#FAFBFC"),ShowInTaskbar=false};window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Xpos.UI;component/Views/ProductsView.Resources.xaml",UriKind.Relative)});
        var root=new DockPanel{Margin=new Thickness(18)};var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};var accept=ProductsView.ActionButton(confirm,()=>{},primary:true);bool busy=false;
        accept.Click+=(_,_)=>{if(busy)return;busy=true;accept.IsEnabled=false;try{if(save())window.DialogResult=true;}finally{busy=false;accept.IsEnabled=true;}};var cancel=ProductsView.ActionButton("Cancel",()=>window.DialogResult=false);cancel.IsCancel=true;footer.Children.Add(cancel);footer.Children.Add(accept);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(Scroll(body));window.Content=root;
        var wasModal=modalOpen;modalOpen=true;try{return window.ShowDialog()==true;}finally{modalOpen=wasModal;}
    }
}
