using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private void RenderReceipt()
    {
        details.Children.Clear();printButton.IsEnabled=selected!=null;returnButton.IsEnabled=selected!=null&&!ledger.IsVoided(selected)&&ledger.Status(selected)!="Fully Returned"&&access.MayReturn(selected.BranchId)&&loadError==null;
        returnButton.ToolTip=selected!=null&&!access.MayReturn(selected.BranchId)?"An authorized manager and correct branch session are required.":null;
        if(selected is not CompletedReceipt sale){details.Children.Add(new Border{Child=Label("Select a transaction",15),Padding=new Thickness(16)});return;}
        var head=new DockPanel{Margin=new Thickness(12,10,12,12)};var badge=StatusBadge(ledger.Status(sale));DockPanel.SetDock(badge,Dock.Right);head.Children.Add(badge);var title=Heading("Receipt: "+sale.Code,DashboardIcons.Receipt,18);
        title.Children.Add(Label(sale.At.ToString("dd MMM yyyy, hh:mm tt")+" · Cashier: "+sale.Operator,12));
        if(sale.CustomerId!=null){title.Children.Add(Label("Customer: "+(sale.CustomerName??"Historical name not recorded"),12));if(!string.IsNullOrWhiteSpace(sale.CustomerPhone))title.Children.Add(Label(sale.CustomerPhone,12));}
        head.Children.Add(title);details.Children.Add(head);
        var copy=ProductsView.ActionButton("Copy Receipt Number",()=>{try{Clipboard.SetText(sale.Code);}catch(Exception e){Ui.Notice("Could not copy: "+e.Message);}});copy.Margin=new Thickness(10,0,10,10);details.Children.Add(copy);
        if(!previewMode&&returnButton.IsEnabled&&ledger.ReturnsFor(sale.OperationId).Length==0){var cancel=ProductsView.ActionButton("Cancel Completed Sale (Full Return)",()=>OpenReturn(true));cancel.Margin=new Thickness(10,0,10,10);details.Children.Add(cancel);}
        details.Children.Add(GridRow(LineWidths,["Product","Qty","Unit Price","Discount","Line Total"],32,true));
        foreach(var line in sale.Pricing.Lines)
        {
            decimal net=PricingEngine.Refund(sale.Pricing,line.Key,line.Quantity);decimal discount=PricingEngine.Money(line.OriginalUnitPrice*line.Quantity)-net;
            var row=GridRow(LineWidths,[line.Name,line.Quantity.ToString("0.###"),line.OriginalUnitPrice.ToString("N2"),discount.ToString("N2"),net.ToString("N2")],34);row.ToolTip=line.Name+" · "+line.Unit+(string.IsNullOrEmpty(line.OfferName)?"":" · "+line.OfferName);details.Children.Add(RowBorder(row));
        }
        details.Children.Add(DetailTotal("Subtotal",Money(sale.Pricing.Subtotal)));
        details.Children.Add(DetailTotal("Product Discounts",Money(sale.Pricing.ItemDiscount),discount:true));details.Children.Add(DetailTotal("Bill Discounts",Money(sale.Pricing.BillDiscount),discount:true));details.Children.Add(DetailTotal("Total Discount",Money(sale.Pricing.Discount),discount:true));
        if(sale.Tax>0)details.Children.Add(DetailTotal((sale.TaxName??"Tax")+" (included)",Money(sale.Tax)));
        details.Children.Add(DetailTotal("Original Sale Total",Money(sale.Pricing.Total),true));details.Children.Add(DetailTotal("Total Refunded",Money(ledger.Refunded(sale.OperationId))));
        if(ledger.Pending(sale.OperationId)>0)details.Children.Add(DetailTotal("Pending Refund",Money(ledger.Pending(sale.OperationId))));details.Children.Add(DetailTotal("Remaining Net Amount",Money(sale.Pricing.Total-ledger.Refunded(sale.OperationId)),true));
        details.Children.Add(DetailTotal("Payment Method",sale.Payment,paymentIcon:true));
        foreach(var paid in sale.Payments.Length==0?[new SalePaymentSnapshot(sale.Payment,sale.Pricing.Total)]:sale.Payments){details.Children.Add(DetailTotal("Amount Paid · "+paid.Method,Money(paid.Amount)));if(!string.IsNullOrWhiteSpace(paid.Reference))details.Children.Add(DetailTotal("Payment Reference",paid.Reference));}
        if(sale.Payment=="Cash"||sale.Payments.Any(p=>p.Method=="Cash")){details.Children.Add(DetailTotal("Cash Received",sale.CashReceived.HasValue?Money(sale.CashReceived.Value):"Not recorded"));details.Children.Add(DetailTotal("Change Given",sale.ChangeGiven.HasValue?Money(sale.ChangeGiven.Value):"Not recorded"));}
        if(sale.LoyaltyPointsEarned.HasValue){details.Children.Add(DetailTotal("Points Earned",$"{sale.LoyaltyPointsEarned:N0}"));details.Children.Add(DetailTotal("Points Balance at Sale",$"{sale.LoyaltyBalanceAfter:N0}"));}
        var history=ledger.ReturnsFor(sale.OperationId);if(history.Length==0)return;
        var heading=Label("Return History",17,true);heading.Margin=new Thickness(10,14,10,8);details.Children.Add(heading);
        foreach(var ret in history){var paid=ledger.Management.Payments.FirstOrDefault(p=>p.ReturnId==ret.Id);var text=$"{ret.Reference} · {ret.At:dd MMM yyyy, HH:mm}\n{Money(ret.Amount)} · {ret.RefundMethod} · {(paid==null&&ret.Amount>0?"Pending":"Processed")}\n{ret.Reason} · {ret.Operator}";text+="\n"+string.Join(" · ",ret.Lines.Select(l=>$"{l.Name} × {l.Quantity:0.###}"));var button=ProductsView.ActionButton(text,()=>ShowReturn(ret));var caption=Label(text,12);caption.TextWrapping=TextWrapping.Wrap;caption.TextTrimming=TextTrimming.None;button.Content=caption;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(10,3,10,3);details.Children.Add(button);}
    }
    private void ShowReturn(SaleReturn returned)
    {
        var panel=new StackPanel();panel.Children.Add(Label(returned.Reference+" · "+returned.At.ToString("dd MMM yyyy, HH:mm"),18,true));
        foreach(var line in returned.Lines)panel.Children.Add(Label($"{line.Quantity:0.###} {line.Unit} × {line.Name} · {Money(line.Amount)} · {line.Disposition}",13));
        foreach(var text in new[]{"Reason: "+returned.Reason,"Note: "+returned.Note,"Operator: "+returned.Operator,"Approval: "+(returned.ApprovedBy??"Not recorded (legacy)"),"Refund: "+returned.RefundMethod+" · "+Money(returned.Amount)}){var value=Label(text,13);value.TextWrapping=TextWrapping.Wrap;value.TextTrimming=TextTrimming.None;panel.Children.Add(value);}
        var paid=ledger.Management.Payments.FirstOrDefault(p=>p.ReturnId==returned.Id);panel.Children.Add(Label(paid==null&&returned.Amount>0?"Refund pending":returned.Amount==0?"No refund due":"Processed · "+paid?.Reference,13));
        foreach(var part in paid?.Tender??returned.Tender)panel.Children.Add(Label(part.Method+": "+Money(part.Amount),13));
        if(paid==null&&returned.Amount>0&&!previewMode&&access.MayReturn(returned.BranchId))
        {
            var input=Ui.Field(panel,"Reconciliation reference for all payments");var confirm=new CheckBox{Content="I confirmed every allocated payment, including cash, was completed",Margin=new Thickness(0,8,0,8)};panel.Children.Add(confirm);
            var operation=Guid.NewGuid();var settle=ProductsView.ActionButton("Record Completed Refund",()=>{});
            settle.Click+=(_,_)=>{settle.IsEnabled=false;try{SalesManagementStore.SettlePending(returned.Id,operation,input.Text,confirm.IsChecked==true,access);Search();confirm.IsEnabled=input.IsEnabled=false;panel.Children.Add(Label("Refund recorded. All allocated payments settled.",13));Ui.Notice("Refund recorded. No gateway request was sent.");}catch(Exception e){settle.IsEnabled=true;Ui.Notice(e.Message);}};
            panel.Children.Add(settle);
        }
        panel.Children.Add(ProductsView.ActionButton("Print Return Receipt",()=>PrintReturn(returned)));ShowModal("Return Details",panel,"Close",()=>true,620,500);
    }
}
