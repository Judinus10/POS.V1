using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class SalesView
{
    private bool datesInitialized;private SalesLedgerSnapshot? previewLedger;
    private void LoadSavedReceipts(bool initial=false)
    {
        try
        {
            var current=SalesManagementStore.Read();previewMode=App.Backend.DemoEnabled&&current.Receipts.Length==0;
            ledger=previewMode?previewLedger??=BuildPreview():current;loadError=null;
            if(!datesInitialized){datesInitialized=true;var latest=ledger.Receipts.OrderByDescending(s=>s.At).FirstOrDefault();if(latest!=null){from=to=latest.At.Date;if(previewMode)presets.SelectedIndex=4;}}
            subtitle.Text=previewMode?"UI Preview · linked sample receipts · returns stay in memory":"Find, view, reprint or return a past sale";
            if(ledger.Receipts.Any(s=>s.Payments.Length>1)&&payment.ItemsSource is string[] choices&&!choices.Contains("Mixed Payments"))payment.ItemsSource=choices.Append("Mixed Payments").ToArray();
        }
        catch(Exception error){loadError="Sales data could not be loaded: "+error.Message;ledger=new([],new(),new([],[],100,1249));previewMode=false;}
    }
    private static SalesLedgerSnapshot BuildPreview()
    {
        var snapshots=new List<CompletedReceipt>();
        void Add(int number,int hour,int minute,string method,(string Name,decimal Qty,decimal Price)[] items,decimal bill=0)
        {
            var inputs=items.Select((i,k)=>new PricingInput(k,null,"PREVIEW-"+k,i.Name,"Preview",i.Qty,i.Price)).ToArray();var quote=PricingEngine.Quote(inputs,bill,new([],[]),new([],TimeZoneInfo.Local.Id),DateTimeOffset.Now);
            snapshots.Add(new(number,Guid.NewGuid(),new DateTimeOffset(SampleDate.AddHours(hour).AddMinutes(minute)),null,method,"Preview Operator",quote){Payments=[new(method,quote.Total)]});
        }
        Add(1248,10,42,"Card",[("Milk Powder 400 g",1,1250),("Bread (Loaf)",2,220),("Eggs (Pack of 10)",1,680),("Rice (White) 1 kg",1,320),("Cooking Oil 1 L",1,1180),("Tea Leaves 200 g",1,560)],350);
        decimal[] totals=[1245,5320,980,3760,2150,680,1980];for(int i=0;i<7;i++)Add(1247-i,10-i/3,28-i*3,i%2==0?"Cash":"Card",[("Preview Grocery Item",1,totals[i])]);
        for(int i=0;i<30;i++)Add(1240-i,8,Math.Max(0,24-i%8*3),i%2==0?"Cash":"Card",[("Preview Grocery Item",1,200)]);
        return new(snapshots.ToArray(),new(),new([],[],100,1249));
    }
}
