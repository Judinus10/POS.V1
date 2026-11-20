using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class SalesView : UserControl
{
    private static readonly DateTime SampleDate=new(2026,11,15);
    private static readonly Brush Green=Paint("#166400"),BorderColor=Paint("#E1E5EA"),Selected=Paint("#ECF9E4");
    private static readonly double[] ReceiptWidths=[1.1,1.6,.55,.7,1.05,1.05],LineWidths=[1.8,.6,1,.9,1];
    private const string ReturnIcon="M 3,4 V 10 H 9 M 3,10 A 9,9 0 1 1 4,17";
    private const string CalendarIcon="M 3,5 H 21 V 22 H 3 Z M 3,10 H 21 M 8,2 V 7 M 16,2 V 7";
    private readonly Dictionary<string,Action<DateTime>> dateWriters=[];
    private readonly TextBox query=new();private DateTime from=SalesReporting.Today,to=SalesReporting.Today;
    private readonly ComboBox payment=new(){ItemsSource=new[]{"All Payments","Cash","Card","Other"},SelectedIndex=0},statuses=new(){ItemsSource=new[]{"All Statuses","Completed","Partially Returned","Fully Returned","Voided"},SelectedIndex=0},presets=new(){ItemsSource=new[]{"Today","Yesterday","Last 7 Days","This Month","Custom Range"},SelectedIndex=0},sort=new(){ItemsSource=new[]{"Newest First","Oldest First","Total: High to Low","Total: Low to High","Receipt: Descending","Receipt: Ascending"},SelectedIndex=0},perPage=new(){ItemsSource=new[]{8,16,24},SelectedIndex=0};
    private readonly StackPanel salesRows=new(),details=new(),navigation=new(){Orientation=Orientation.Horizontal};
    private readonly TextBlock pageLabel=Label("",13),scopeLabel=Label("",12),subtitle=Label("Find, view, reprint or return a past sale",15);
    private readonly TextBlock[] figures=[Label("",22,true),Label("",22,true),Label("",20,true),Label("",22,true)];
    private readonly Button printButton,returnButton;private readonly SalesAccess access;
    private SalesLedgerSnapshot ledger=new([],new(),new([],[],100,1249));private CompletedReceipt[] filtered=[],eligible=[];private CompletedReceipt? selected;private int page;private bool previewMode,settingDates,modalOpen;private string? loadError;
    private readonly DispatcherTimer debounce=new(){Interval=TimeSpan.FromMilliseconds(240)};
    public SalesView(PosPlan plan=PosPlan.Starter,bool isAdministrator=false)
    {
        var branch=Application.Current?.Properties["BranchId"] as string??"local";var authorized=Application.Current?.Properties["BranchAuthorized"] is true;
        access=new(plan,InventoryCatalog.CurrentOperator,isAdministrator,branch,authorized);
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Xpos.UI;component/Views/ProductsView.Resources.xaml",UriKind.Relative)});
        printButton=ProductsView.ActionButton("Reprint Receipt (F8)",Reprint,DashboardIcons.Printer);returnButton=ProductsView.ActionButton("Process Return",ProcessReturn,ReturnIcon);
        LoadSavedReceipts(true);Content=BuildLayout();
        debounce.Tick+=(_,_)=>{debounce.Stop();Search();};query.TextChanged+=(_,_)=>{debounce.Stop();debounce.Start();};
        payment.SelectionChanged+=(_,_)=>Search();statuses.SelectionChanged+=(_,_)=>Search();sort.SelectionChanged+=(_,_)=>Search();perPage.SelectionChanged+=(_,_)=>{page=0;RefreshList();};presets.SelectionChanged+=(_,_)=>ApplyPreset();
        Loaded+=(_,_)=>Search();Unloaded+=(_,_)=>debounce.Stop();
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.F8&&!modalOpen&&Window.GetWindow(this)?.IsActive==true){e.Handled=true;Reprint();}};
        query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Search();}};Search();
    }
    private void ApplyPreset()
    {
        if(settingDates||presets.SelectedItem as string=="Custom Range")return;var range=SalesReporting.Range(presets.SelectedItem as string??"Today",SalesReporting.Today);SetDates(range.From,range.To);Search();
    }
    private void SetDates(DateTime start,DateTime end)
    {settingDates=true;from=start.Date;to=end.Date;dateWriters.GetValueOrDefault("From date")?.Invoke(from);dateWriters.GetValueOrDefault("To date")?.Invoke(to);settingDates=false;}
    private void DateChanged(bool start,DateTime value)
    {if(start)from=value;else to=value;if(!settingDates){presets.SelectedIndex=4;Search();}}
    private void ClearFilters(){query.Clear();payment.SelectedIndex=statuses.SelectedIndex=sort.SelectedIndex=0;presets.SelectedIndex=0;ApplyPreset();}
    private void Search()
    {
        debounce.Stop();LoadSavedReceipts();if(from.Date>to.Date){scopeLabel.Text="End date must be on or after start date.";return;}
        var previous=selected?.OperationId;eligible=ledger.Receipts.Where(s=>access.Allows(s.BranchId)&&SalesReporting.Matches(ledger,s,query.Text,payment.SelectedItem as string??"All Payments",statuses.SelectedItem as string??"All Statuses")).ToArray();
        var values=eligible.Where(s=>s.At.Date>=from.Date&&s.At.Date<=to.Date);
        filtered=(sort.SelectedIndex switch{1=>values.OrderBy(s=>s.At),2=>values.OrderByDescending(s=>s.Pricing.Total),3=>values.OrderBy(s=>s.Pricing.Total),4=>values.OrderByDescending(s=>s.Number),5=>values.OrderBy(s=>s.Number),_=>values.OrderByDescending(s=>s.At)}).ToArray();
        selected=filtered.FirstOrDefault(s=>s.OperationId==previous)??filtered.FirstOrDefault();page=selected==null?0:Array.IndexOf(filtered,selected)/(int)(perPage.SelectedItem??8);RefreshList();
    }
    private void RefreshList()
    {
        int size=(int)(perPage.SelectedItem??8),pages=Math.Max(1,(filtered.Length+size-1)/size);page=Math.Clamp(page,0,pages-1);var visible=filtered.Skip(page*size).Take(size).ToArray();
        salesRows.Children.Clear();salesRows.Children.Add(GridRow(ReceiptWidths,["Receipt No.","Date & Time","Units","Payment","Total","Status"],44,true));
        foreach(var sale in visible)
        {
            var row=GridRow(ReceiptWidths,[sale.Code,sale.At.ToString("dd MMM yyyy, hh:mm tt"),sale.Pricing.Lines.Sum(l=>l.Quantity).ToString("0.###"),sale.Payment,Money(sale.Pricing.Total),""],44,active:selected?.OperationId==sale.OperationId);
            var badge=StatusBadge(ledger.Status(sale));Place(row,badge,5,new Thickness(3));
            foreach(var label in row.Children.OfType<TextBlock>())if(Grid.GetColumn(label) is 0 or 4)label.FontWeight=FontWeights.Bold;
            var hit=new Button{Content=row,Template=RowTemplate.Value,Background=Brushes.Transparent};hit.Click+=(_,_)=>{selected=sale;RefreshList();};salesRows.Children.Add(RowBorder(hit));
        }
        if(visible.Length==0)salesRows.Children.Add(new Border{Child=Label(loadError??"No transactions match these filters.",14),Padding=new Thickness(14)});
        var metrics=SalesReporting.Metrics(ledger,eligible,from,to);figures[0].Text=Money(metrics.Gross);figures[1].Text=metrics.Transactions.ToString();figures[2].Text=Money(metrics.Refunds);figures[3].Text=Money(metrics.Net);
        scopeLabel.Text=loadError??(previewMode?"UI Preview · transactions and returns are not saved. ":"")+"Sales: sale date · Refunds: payment-processing date (including older receipts).";
        pageLabel.Text=$"Showing {(visible.Length==0?0:page*size+1)} – {page*size+visible.Length} of {filtered.Length} transactions";
        navigation.Children.Clear();AddPage("«",0,page>0);AddPage("‹",page-1,page>0);int first=Math.Clamp(page-2,0,Math.Max(0,pages-5));for(int i=first;i<Math.Min(pages,first+5);i++)AddPage((i+1).ToString(),i,true);AddPage("›",page+1,page+1<pages);AddPage("»",pages-1,page+1<pages);RenderReceipt();
    }
    private void AddPage(string text,int index,bool enabled)
    {var button=ProductsView.ActionButton(text,()=>{page=index;RefreshList();},primary:enabled&&page==index);button.IsEnabled=enabled;button.MinWidth=30;button.Height=34;button.Padding=new Thickness(5);button.Margin=new Thickness(3,0,0,0);navigation.Children.Add(button);}
    private static Border StatusBadge(string status)=>new(){Child=Label(status,11,true,status=="Completed"?Green:Paint(status=="Partially Returned"?"#A96600":status=="Voided"?"#AD2325":"#7228C2")),Background=Paint(status=="Completed"?"#DFF4D5":status=="Partially Returned"?"#FFF1D4":status=="Voided"?"#FCE6E7":"#F1E8FA"),CornerRadius=new CornerRadius(7),Padding=new Thickness(6,4,6,4),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
}
