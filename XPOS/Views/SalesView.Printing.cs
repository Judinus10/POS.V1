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
        if(selected is not CompletedReceipt sale)return;var lines=new List<string>{"XPOS Grocery",previewMode?"UI PREVIEW · COPY":"REPRINT · COPY",sale.Code,sale.At.ToString("dd MMM yyyy, hh:mm tt"),"Cashier: "+sale.Operator};
        if(sale.CustomerName!=null)lines.Add("Customer: "+sale.CustomerName);
        foreach(var line in sale.Pricing.Lines)lines.Add($"{line.Quantity:0.###} {line.Unit} × {line.Name}\nUnit {Money(line.OriginalUnitPrice)} · Net {Money(PricingEngine.Refund(sale.Pricing,line.Key,line.Quantity))}");
        lines.AddRange(["Subtotal: "+Money(sale.Pricing.Subtotal),"Product Discounts: "+Money(sale.Pricing.ItemDiscount),"Bill Discounts: "+Money(sale.Pricing.BillDiscount),"Original Total: "+Money(sale.Pricing.Total),"Payment: "+sale.Payment]);
        if(sale.CashReceived.HasValue)lines.Add("Cash Received: "+Money(sale.CashReceived.Value)+" · Change: "+Money(sale.ChangeGiven??0));
        lines.Add("Returns processed later: "+Money(ledger.Refunded(sale.OperationId)));lines.Add("Pending refunds: "+Money(ledger.Pending(sale.OperationId)));PrintText(sale.Code+" Copy",lines);
    }
    private void PrintReturn(SaleReturn returned)
    {
        var paid=ledger.Management.Payments.FirstOrDefault(p=>p.ReturnId==returned.Id);PrintText(returned.Reference,new[]{"XPOS Grocery",previewMode?"PREVIEW RETURN RECEIPT":"RETURN RECEIPT",returned.Reference,$"Original: RCP-{returned.SaleNumber:D6}",returned.At.ToString("dd MMM yyyy, HH:mm"),"Operator: "+returned.Operator}
            .Concat(returned.Lines.Select(l=>$"{l.Quantity:0.###} {l.Unit} × {l.Name} · {Money(l.Amount)} · {l.Disposition}"))
            .Concat(["Return Amount: "+Money(returned.Amount),"Method: "+returned.RefundMethod,paid==null&&returned.Amount>0?"REFUND PENDING":"REFUND PROCESSED",returned.Reason,returned.Note]));
    }
    private void PrintText(string title,IEnumerable<string> lines)
    {
        bool previous=modalOpen;modalOpen=true;
        try
        {
            var dialog=new PrintDialog();var path=Path.Combine(LocalPosStore.DirectoryPath,"settings.json");
            if(File.Exists(path))
            {
                using var json=JsonDocument.Parse(File.ReadAllText(path));if(json.RootElement.TryGetProperty("Printer",out var name)&&name.GetString() is string printer&&printer.Length>0&&printer!="System default")
                {using var server=new System.Printing.LocalPrintServer();dialog.PrintQueue=server.GetPrintQueue(printer);}
            }
            if(dialog.ShowDialog()!=true)return;
            if(dialog.PrintQueue==null||dialog.PrintQueue.IsOffline||dialog.PrintQueue.IsNotAvailable)throw new InvalidOperationException("The selected printer is unavailable. Check its connection and Printer Setup.");
            var width=Math.Min(80*96/25.4,dialog.PrintableAreaWidth);if(!double.IsFinite(width)||width<=40)throw new InvalidOperationException("The printer has no usable receipt width.");
            var document=new FlowDocument{FontFamily=FontFamily,FontSize=11,PagePadding=new Thickness(8),PageWidth=width,ColumnWidth=width-16};
            foreach(var line in lines)document.Blocks.Add(new Paragraph(new Run(line)){Margin=new Thickness(0,0,0,5)});
            dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,title);
        }
        catch(Exception error){Ui.Notice("Could not print: "+error.Message);}
        finally{modalOpen=previous;}
    }
}
