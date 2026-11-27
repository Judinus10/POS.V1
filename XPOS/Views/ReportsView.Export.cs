using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private ReportTable? ExportTable()=>table==null?null:table with{Rows=visibleRows};
    private void Export()
    {
        var selected=ExportTable();if(selected==null||data==null||data.Source.IsPreview)return;
        var name=ReportingEngine.Names[selectedReport].Replace(" ","");var dialog=new SaveFileDialog{Filter="CSV files (*.csv)|*.csv",FileName=$"XPOS_{name}_{data.Filter.From:yyyy-MM-dd}_{data.Filter.To:yyyy-MM-dd}.csv",AddExtension=true};if(dialog.ShowDialog()!=true)return;
        try{File.WriteAllText(dialog.FileName,ReportingEngine.Csv(selected)+"\r\n\r\n"+CustomerRules.CsvCell($"Report period: {data.Filter.From:yyyy-MM-dd} to {data.Filter.To:yyyy-MM-dd}; Zone: {data.Source.Zone.Id}; Payment: {data.Filter.Payment}; Cashier: {data.Filter.Cashier}; Category: {data.Filter.Category}; Status: {data.Filter.Status}; Search: {data.Filter.Search}; Stock: {data.Filter.Stock}; Offer: {data.Filter.OfferType}; Estimate: {data.Filter.EstimateCosts}")+"\r\n"+CustomerRules.CsvCell(selected.Note),new UTF8Encoding(false));}catch(Exception e){Ui.Notice("Could not export: "+e.Message);}
    }
    private void Print()
    {
        var selected=ExportTable();if(selected==null||data==null||data.Source.IsPreview)return;
        try
        {
            var dialog=new PrintDialog();if(selected.Headers.Length>=6){var ticket=dialog.PrintTicket??new System.Printing.PrintTicket();ticket.PageOrientation=System.Printing.PageOrientation.Landscape;dialog.PrintTicket=ticket;}if(dialog.ShowDialog()!=true)return;
            if(dialog.PrintableAreaWidth<400)throw new InvalidOperationException("Select an A4/Letter printer or Microsoft Print to PDF for reports, rather than an 80 mm receipt printer.");
            if(dialog.PrintQueue==null||dialog.PrintQueue.IsOffline)throw new InvalidOperationException("The selected report printer is unavailable.");
            string shop=data.Source.ShopName;
            var f=data.Filter;string metadata=$"{f.From:dd MMM yyyy} – {f.To:dd MMM yyyy} · Generated {ReportingEngine.Local(DateTimeOffset.UtcNow,data.Source.Zone):dd MMM yyyy HH:mm} ({data.Source.Zone.Id})\nPayment: {f.Payment}; Cashier: {f.Cashier}; Category: {f.Category}; Status: {f.Status}; Branch: {f.Branch}; Product: {f.Search}; Stock: {f.Stock}; Offer: {f.OfferType}; Cost estimate: {f.EstimateCosts}\nGross {Money(data.Totals.Gross)} · Discounts {Money(data.Totals.Discounts)} · Paid refunds {Money(data.Totals.Refunds)} · Net period activity {Money(data.Totals.Net)}\n{selected.Note}";
            var paginator=new ReportPaginator(selected,shop+" · "+ReportingEngine.Names[selectedReport],metadata,new Size(dialog.PrintableAreaWidth,dialog.PrintableAreaHeight),FontFamily);
            dialog.PrintDocument(paginator,"XPOS "+ReportingEngine.Names[selectedReport]);
        }
        catch(Exception e){Ui.Notice("Could not print report: "+e.Message);}
    }
    private sealed class ReportPaginator:DocumentPaginator
    {
        private readonly List<DrawingVisual> pages=[];private Size size;
        public ReportPaginator(ReportTable table,string title,string metadata,Size pageSize,FontFamily font)
        {
            size=pageSize;var face=new Typeface(font,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);var strong=new Typeface(font,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);const double margin=24,lineHeight=13;
            FormattedText TextAt(string text,double width,bool bold=false,double fontSize=10)=>new(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,bold?strong:face,fontSize,Brushes.Black,1){MaxTextWidth=Math.Max(10,width)};
            var column=(size.Width-2*margin)/table.Headers.Length;
            double Measure(string text)=>new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,10,Brushes.Black,1).WidthIncludingTrailingWhitespace;
            List<string> Wrap(string raw,double width)
            {
                var output=new List<string>();foreach(var paragraph in raw.Split('\n')){string current="";foreach(var word in paragraph.Split(' ')){var token=word;while(Measure(token)>width&&token.Length>1){int n=Math.Max(1,token.Length/2);while(n>1&&Measure(token[..n])>width)n--;if(current.Length>0){output.Add(current);current="";}output.Add(token[..n]);token=token[n..];}var next=current.Length==0?token:current+" "+token;if(Measure(next)>width&&current.Length>0){output.Add(current);current=token;}else current=next;}output.Add(current);}return output;
            }
            // Split oversized rows into readable continuation bands; never clip long notes/products.
            var bands=new List<string[][]>();foreach(var row in table.Rows.Concat(table.Totals==null?[]:new[]{table.Totals})){var cells=row.Select((v,i)=>Wrap(v is decimal m?m.ToString(table.Headers[i].Contains("Units")||table.Headers[i] is "Qty" or "Stock"?"0.###":"N2",CultureInfo.InvariantCulture):v.ToString()??"",column-10)).ToArray();int max=cells.Max(c=>c.Count);for(int i=0;i<max;i+=6)bands.Add(cells.Select(c=>c.Skip(i).Take(6).ToArray()).ToArray());}
            var titleText=TextAt(title,size.Width-2*margin,true,14);var metaText=TextAt(metadata,size.Width-2*margin,false,9);double firstY=margin+titleText.Height+8+metaText.Height+12;var headerHeight=Math.Max(32,table.Headers.Max(h=>TextAt(h,column-8,true).Height)+10);
            if(firstY+headerHeight+100>size.Height-margin)throw new InvalidOperationException("Report header cannot fit this paper size. Choose larger paper or landscape.");
            var chunks=new List<List<string[][]>>();var chunk=new List<string[][]>();double used=firstY+headerHeight;
            foreach(var band in bands){double h=Math.Max(25,band.Max(c=>c.Length)*lineHeight+10);if(used+h>size.Height-45&&chunk.Count>0){chunks.Add(chunk);chunk=[];used=firstY+headerHeight;}chunk.Add(band);used+=h;}chunks.Add(chunk);
            for(int page=0;page<chunks.Count;page++)
            {
                var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
                {
                    dc.DrawText(titleText,new(margin,margin));dc.DrawText(metaText,new(margin,margin+titleText.Height+8));double y=firstY;dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(237,249,228)),null,new Rect(margin,y,size.Width-2*margin,headerHeight));for(int col=0;col<table.Headers.Length;col++)dc.DrawText(TextAt(table.Headers[col],column-8,true),new(margin+col*column+4,y+5));y+=headerHeight;
                    foreach(var band in chunks[page]){double h=Math.Max(25,band.Max(c=>c.Length)*lineHeight+10);for(int col=0;col<band.Length;col++){for(int l=0;l<band[col].Length;l++){var text=TextAt(band[col][l],column-10);var x=margin+col*column+5;if(table.Numeric.Contains(col))x+=Math.Max(0,column-10-text.Width);dc.DrawText(text,new(x,y+5+l*lineHeight));}}y+=h;dc.DrawLine(new Pen(Brushes.LightGray,.5),new(margin,y),new(size.Width-margin,y));}
                    dc.DrawText(TextAt($"Page {page+1} of {chunks.Count}",size.Width-2*margin),new(margin,size.Height-28));
                }pages.Add(visual);
            }
        }
        public override bool IsPageCountValid=>true;public override int PageCount=>pages.Count;public override Size PageSize{get=>size;set=>size=value;}public override IDocumentPaginatorSource? Source=>null;public override DocumentPage GetPage(int number)=>number>=0&&number<pages.Count?new DocumentPage(pages[number],size,new Rect(size),new Rect(size)):DocumentPage.Missing;
    }
}
