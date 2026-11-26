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
        lines.Add("Subtotal: "+Money(sale.Pricing.Subtotal)); if(p.Enabled("receipt_item_discount",true)) lines.Add("Product Discounts: "+Money(sale.Pricing.ItemDiscount)); if(p.Enabled("receipt_bill_discount",true)) lines.Add("Bill Discounts: "+Money(sale.Pricing.BillDiscount)); lines.Add("Original Total: "+Money(sale.Pricing.Total)); if(p.Enabled("receipt_payment",true)) lines.Add("Payment: "+sale.Payment);
        if(p.Enabled("receipt_change",true)&&sale.CashReceived.HasValue)lines.Add("Cash Received: "+Money(sale.CashReceived.Value)+" · Change: "+Money(sale.ChangeGiven??0));
        lines.Add("Returns processed later: "+Money(ledger.Refunded(sale.OperationId)));lines.Add("Pending refunds: "+Money(ledger.Pending(sale.OperationId)));lines.AddRange(ReceiptPreferences.Footer(p)); PrintText(sale.Code+" Copy",lines);
    }
    private void PrintReturn(SaleReturn returned)
    {
        var prefs=App.Settings.Read(); var paid=ledger.Management.Payments.FirstOrDefault(p=>p.ReturnId==returned.Id);PrintText(returned.Reference,ReceiptPreferences.Header(prefs).Concat(new[]{previewMode?"PREVIEW RETURN RECEIPT":"RETURN RECEIPT",returned.Reference,$"Original: RCP-{returned.SaleNumber:D6}",returned.At.ToString("dd MMM yyyy, HH:mm"),"Operator: "+returned.Operator})
            .Concat(returned.Lines.Select(l=>$"{l.Quantity:0.###} {l.Unit} × {l.Name} · {Money(l.Amount)} · {l.Disposition}"))
            .Concat(["Return Amount: "+Money(returned.Amount),"Method: "+returned.RefundMethod,paid==null&&returned.Amount>0?"REFUND PENDING":"REFUND PROCESSED",returned.Reason,returned.Note]).Concat(ReceiptPreferences.Footer(prefs)));
    }
    private void PrintText(string title,IEnumerable<string> lines)
    {
        bool previous=modalOpen;modalOpen=true;
        try
        {
            var p=App.Settings.Read(); var dialog=new PrintDialog();
            if(!string.IsNullOrWhiteSpace(p.Printer)&&p.Printer!="System default") { using var server=new System.Printing.LocalPrintServer();dialog.PrintQueue=server.GetPrintQueue(p.Printer); }
            if(dialog.ShowDialog()!=true)return;
            if(dialog.PrintQueue==null||dialog.PrintQueue.IsOffline||dialog.PrintQueue.IsNotAvailable)throw new InvalidOperationException("The selected printer is unavailable. Check its connection and Printer Setup.");
            var width=Math.Min((p.Get("receipt_paper","80 mm")=="58 mm"?58:80)*96/25.4,dialog.PrintableAreaWidth);if(!double.IsFinite(width)||width<=40)throw new InvalidOperationException("The printer has no usable receipt width.");
            var document=new FlowDocument{FontFamily=FontFamily,FontSize=(double)p.Number("receipt_font",12),PagePadding=new Thickness(8),PageWidth=width,ColumnWidth=width-16};
            if(p.Enabled("receipt_logo",true)&&p.DisplayLogo&&!string.IsNullOrEmpty(p.Logo))
            {
                using var stream=new MemoryStream(Convert.FromBase64String(p.Logo)); var bitmap=new System.Windows.Media.Imaging.BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bitmap.StreamSource=stream; bitmap.DecodePixelWidth=240; bitmap.EndInit(); bitmap.Freeze();
                document.Blocks.Add(new BlockUIContainer(new Image { Source=bitmap, MaxWidth=width-16, MaxHeight=80 }));
            }
            foreach(var line in lines)document.Blocks.Add(new Paragraph(new Run(line)){Margin=new Thickness(0,0,0,5)});
            for(int i=0;i<(int)p.Number("receipt_copies",1);i++) dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,title);
        }
        catch(Exception error){Ui.Notice("Could not print: "+error.Message);}
        finally{modalOpen=previous;}
    }
}
