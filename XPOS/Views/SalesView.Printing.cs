using Xpos.Application.Settings;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private void Reprint()
    {
        if(selected is not CompletedReceipt sale)return;var p=App.Settings.Read(); var lines=ReceiptPreferences.Header(p).ToList();
        if(previewMode || p.Enabled("receipt_duplicate")) lines.Add(previewMode?"UI PREVIEW · COPY":"REPRINT · COPY"); lines.Add(sale.Code); lines.Add(p.FormatDate(sale.At)); if(p.Enabled("receipt_cashier",true)) lines.Add("Cashier: "+sale.Operator);
        if(p.Enabled("receipt_customer",true)&&sale.CustomerName!=null)lines.Add("Customer: "+sale.CustomerName);
        foreach(var line in sale.Pricing.Lines)lines.Add($"{line.Quantity:0.###} {line.Unit} × {line.Name}\nUnit {Money(line.OriginalUnitPrice)} · Net {Money(PricingEngine.Refund(sale.Pricing,line.Key,line.Quantity))}");
        lines.Add("Subtotal: "+Money(sale.Pricing.Subtotal)); if(p.Enabled("receipt_item_discount",true)) lines.Add("Product Discounts: "+Money(sale.Pricing.ItemDiscount)); if(p.Enabled("receipt_bill_discount",true)) lines.Add("Bill Discounts: "+Money(sale.Pricing.BillDiscount)); lines.Add("Original Total: "+Money(sale.Pricing.Total)); if(p.Enabled("receipt_payment",true)) { lines.Add("Payment: "+sale.Payment); foreach(var part in sale.Payments)lines.Add(part.Method+": "+Money(part.Amount)+(part.Reference==null?"":" · Ref: "+part.Reference)); }
        if(sale.TaxRate>0&&p.Enabled("receipt_tax",true))lines.Add($"{sale.TaxName} ({sale.TaxRate:0.##}% included): {Money(sale.Tax)}");
        if(p.Enabled("receipt_change",true)&&sale.CashReceived.HasValue)lines.Add("Cash Received: "+Money(sale.CashReceived.Value)+" · Change: "+Money(sale.ChangeGiven??0));
        if(p.Enabled("receipt_loyalty")&&sale.LoyaltyPointsEarned.HasValue)lines.Add($"Points earned: {sale.LoyaltyPointsEarned:N0} · Balance at sale: {sale.LoyaltyBalanceAfter:N0}");
        lines.Add("Returns processed later: "+Money(ledger.Refunded(sale.OperationId)));lines.Add("Pending refunds: "+Money(ledger.Pending(sale.OperationId)));lines.AddRange(ReceiptPreferences.Footer(p)); PrintText(sale.Code+" Copy",lines,"Receipt copy");
    }
    private void PrintReturn(SaleReturn returned)
    {
        var prefs=App.Settings.Read(); var paid=ledger.Management.Payments.FirstOrDefault(p=>p.ReturnId==returned.Id);PrintText(returned.Reference,ReceiptPreferences.Header(prefs).Concat(new[]{previewMode?"PREVIEW RETURN RECEIPT":"RETURN RECEIPT",returned.Reference,$"Original: RCP-{returned.SaleNumber:D6}",returned.At.ToString("dd MMM yyyy, HH:mm"),"Operator: "+returned.Operator})
            .Concat(returned.Lines.Select(l=>$"{l.Quantity:0.###} {l.Unit} × {l.Name} · {Money(l.Amount)} · {l.Disposition}"))
            .Concat(["Return Amount: "+Money(returned.Amount),"Method: "+returned.RefundMethod,paid==null&&returned.Amount>0?"REFUND PENDING":returned.Amount==0?"NO REFUND DUE":"REFUND PROCESSED",returned.Reason,returned.Note])
            .Concat((paid?.Tender??returned.Tender).Select(p=>p.Method+": "+Money(p.Amount))).Concat(paid==null?Array.Empty<string>():["Settlement reference: "+paid.Reference]).Concat(ReceiptPreferences.Footer(prefs)),"Return receipt");
    }
    private void PrintText(string title,IEnumerable<string> lines,string kind)
    {
        bool previous=modalOpen;modalOpen=true;
        try
        {
            ReceiptPrintJob.Print(App.Settings.Read(),title,lines,kind,!previewMode);
        }
        catch(Exception error){Ui.Notice("Could not print: "+error.Message);}
        finally{modalOpen=previous;}
    }
}
