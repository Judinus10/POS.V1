using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.IO;
using Xpos.Application.Checkout;
using Xpos.Application.Settings;
using Xpos.UI.Controls;
using Xpos.UI.Models;

namespace Xpos.UI.Views;

public partial class CheckoutView
{
    private static bool PaymentMethodAllowed(PosPreferences p,string method)=>method=="Mixed"?PaymentRules.SplitAllowed(p):p.PaymentAllowed(method);

    private bool TryCollectPayments(PosPreferences prefs,out SalePaymentSnapshot[] tender,out decimal? received)
    {
        tender=[]; received=null;
        try
        {
            if(payment=="Cash")
            {
                if(!decimal.TryParse(cashValue.Text,out var cash))throw new InvalidOperationException("Enter cash received.");
                received=cash; tender=[new("Cash",Total())];
            }
            else
            {
                var panel=new StackPanel(); panel.Children.Add(Label("Total: "+Money(Total()),16,true));
                panel.Children.Add(new TextBlock{Text="Record payments already collected. XPOS does not charge cards or verify external payments.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)});
                var fields=new List<(string Method,TextBox Amount,TextBox Reference)>();
                foreach(var method in new[]{"Cash","Card","Other"}.Where(m=>payment=="Mixed"?prefs.PaymentAllowed(m):m==payment))
                {
                    panel.Children.Add(Label(method+" amount (LKR)",13,true));
                    var amount=new TextBox{Text=payment=="Mixed"?"0":Total().ToString("0.00"),IsReadOnly=payment!="Mixed"};Field(amount,method+" amount");panel.Children.Add(amount);
                    var reference=new TextBox{MaxLength=100};
                    if(method!="Cash"){panel.Children.Add(Label(method+" reference (optional)",12));Field(reference,"Payment reference");panel.Children.Add(reference);}
                    fields.Add((method,amount,reference));
                }
                var cashBox=new TextBox{Text="0"};
                if(fields.Any(f=>f.Method=="Cash")){panel.Children.Add(Label("Cash actually received (LKR)",13,true));Field(cashBox,"Cash received");panel.Children.Add(cashBox);}
                if(!OpenDialog(payment=="Mixed"?"Split Payment":"Record Payment",panel,"Review"))return false;
                var parts=new List<SalePaymentSnapshot>();
                foreach(var f in fields)
                {
                    if(!decimal.TryParse(f.Amount.Text,out var amount)||!PaymentRules.IsMoney(amount))throw new InvalidOperationException("Enter valid amounts with at most two decimal places.");
                    if(amount>0||payment!="Mixed")parts.Add(new(f.Method,amount,string.IsNullOrWhiteSpace(f.Reference.Text)?null:f.Reference.Text.Trim()));
                }
                if(parts.Any(p=>p.Method=="Cash")){if(!decimal.TryParse(cashBox.Text,out var cash))throw new InvalidOperationException("Enter cash received.");received=cash;}
                tender=parts.ToArray();
            }
            _=PaymentRules.Validate(prefs,Total(),payment,tender,received);
            return true;
        }
        catch(InvalidOperationException error){Ui.Notice(error.Message);return false;}
    }

    private void OfferReceipt(Guid operation,int number)
    {
        try
        {
            var sale=PromotionStore.Receipts().Single(r=>r.OperationId==operation);
            var prefs=App.Settings.Read();
            var change=sale.ChangeGiven.HasValue?"\nChange: "+Money(sale.ChangeGiven.Value):"";
            if(MessageBox.Show(Window.GetWindow(this),$"Sale completed: {sale.Code}\nTotal: {Money(sale.Pricing.Total)}{change}\nPrint receipt?", "Sale completed",MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            var lines=ReceiptPreferences.Header(prefs).ToList();
            lines.Add(sale.Code); lines.Add(prefs.FormatDate(sale.At));
            if(prefs.Enabled("receipt_cashier",true))lines.Add("Cashier: "+sale.Operator);
            if(prefs.Enabled("receipt_customer",true)&&sale.CustomerName!=null)lines.Add("Customer: "+sale.CustomerName);
            foreach(var line in sale.Pricing.Lines)lines.Add($"{line.Quantity:0.###} {line.Unit} × {line.Name}\nUnit {Money(line.OriginalUnitPrice)} · Net {Money(PricingEngine.Refund(sale.Pricing,line.Key,line.Quantity))}");
            lines.Add("Subtotal: "+Money(sale.Pricing.Subtotal));
            if(prefs.Enabled("receipt_item_discount",true))lines.Add("Item discounts: "+Money(sale.Pricing.ItemDiscount));
            if(prefs.Enabled("receipt_bill_discount",true))lines.Add("Bill discounts: "+Money(sale.Pricing.BillDiscount));
            if(sale.TaxRate>0&&prefs.Enabled("receipt_tax",true))lines.Add($"{sale.TaxName} ({sale.TaxRate:0.##}% included): {Money(sale.Tax)}");
            lines.Add("Total: "+Money(sale.Pricing.Total));
            if(prefs.Enabled("receipt_payment",true))foreach(var part in sale.Payments)lines.Add(part.Method+": "+Money(part.Amount)+(part.Reference==null?"":" · Ref: "+part.Reference));
            if(prefs.Enabled("receipt_change",true)&&sale.CashReceived.HasValue)lines.Add("Cash received: "+Money(sale.CashReceived.Value)+" · Change: "+Money(sale.ChangeGiven??0));
            if(prefs.Enabled("receipt_loyalty")&&sale.LoyaltyPointsEarned.HasValue)lines.Add($"Points earned: {sale.LoyaltyPointsEarned:N0} · Balance at sale: {sale.LoyaltyBalanceAfter:N0}");
            lines.AddRange(ReceiptPreferences.Footer(prefs));
            ReceiptPrintJob.Print(prefs,sale.Code,lines,"Sale receipt");
        }
        catch(Exception error){Ui.Notice($"Sale RCP-{number:D6} is saved. Receipt could not be printed: {error.Message}. Reprint from Sales History.");}
    }
}
