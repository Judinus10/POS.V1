using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Xpos.Application.Settings;
namespace Xpos.UI.Views;

internal static class ReceiptPrintJob
{
    internal static void Print(PosPreferences p,string title,IEnumerable<string> lines,string kind = "Receipt copy", bool track = true)
    {
        var dialog=new PrintDialog();
        using var server=new System.Printing.LocalPrintServer();
        if(!string.IsNullOrWhiteSpace(p.Printer)&&p.Printer!="System default")dialog.PrintQueue=server.GetPrintQueue(p.Printer);
        if(dialog.ShowDialog()!=true)return;
        if(dialog.PrintQueue==null)throw new InvalidOperationException("No printer selected.");
        WindowsHardware.Check(dialog.PrintQueue);
        var width=Math.Min((p.Get("receipt_paper","80 mm")=="58 mm"?58:80)*96/25.4,dialog.PrintableAreaWidth);
        if(!double.IsFinite(width)||width<=40)throw new InvalidOperationException("The printer has no usable receipt width.");
        var doc=new FlowDocument{FontSize=(double)p.Number("receipt_font",12),PagePadding=new Thickness(8),PageWidth=width,ColumnWidth=width-16};
        if(p.Enabled("receipt_logo",true)&&p.DisplayLogo&&!string.IsNullOrEmpty(p.Logo))
        {
            using var stream=new MemoryStream(Convert.FromBase64String(p.Logo));var bitmap=new System.Windows.Media.Imaging.BitmapImage();bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.DecodePixelWidth=240;bitmap.EndInit();bitmap.Freeze();
            doc.Blocks.Add(new BlockUIContainer(new Image{Source=bitmap,MaxWidth=width-16,MaxHeight=80}));
        }
        foreach(var line in lines)doc.Blocks.Add(new Paragraph(new Run(line)){Margin=new Thickness(0,0,0,5)});
        var copies = (int)p.Number("receipt_copies",1);
        // XPOS owns copy count; avoid multiplying by the print-dialog copy setting.
        if(dialog.PrintTicket!=null) dialog.PrintTicket.CopyCount=1;
        void Send() { for(int i=0;i<copies;i++)dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator,title); }
        if(track) WindowsHardware.Submit(kind,title,dialog.PrintQueue.FullName,copies,Send); else Send();
    }
}
