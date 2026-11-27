using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;

public sealed partial class ReportsView : UserControl
{
    private static readonly Brush Green=Paint("#176400"),PaleGreen=Paint("#EDF9E4");
    private const string ExportIcon="M 3,16 V 22 H 21 V 16 M 12,2 V 17 M 6,11 L 12,17 L 18,11",ReturnIcon="M 3,4 V 10 H 9 M 3,10 A 9,9 0 1 1 4,17",TrendIcon="M 2,21 H 22 M 3,17 L 8,12 L 12,15 L 21,4 M 16,4 H 21 V 9",PersonIcon="M 16,7 A 4,4 0 1 1 8,7 A 4,4 0 1 1 16,7 M 4,21 V 18 A 8,5 0 0 1 20,18 V 21 Z";
    private readonly SalesAccess access;
    private DateTime start=SalesReporting.Today,end=SalesReporting.Today;
    private readonly Dictionary<string,Action<DateTime>> dateSetters=[];
    private readonly ComboBox preset=Choice(["Today","Yesterday","Last 7 Days","This Month","Last Month","This Year","Custom Range"]),payment=Choice(["All","Cash","Card","Other","Mixed"]),cashier=Choice(["All"]),category=Choice(["All"]),status=Choice(["All","Completed","Partially Returned","Fully Returned","Voided"]),branch=Choice(["local"]),stock=Choice(["All","In Stock","Low Stock","Out of Stock","Inactive"]),offerType=Choice(["All"]),trendMetric=Choice(["Net Sales","Gross Sales","Transactions"]),trendGrouping=Choice(["Auto","Hourly","Daily","Weekly","Monthly"]),pageSize=Choice(["10","25","50"]);
    private readonly ComboBox grouping=Choice(["Product","Category"]);
    private readonly CheckBox estimate=new(){Content="Estimate missing costs using CURRENT cost",VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBox productSearch=new(){MinWidth=180,MinHeight=34,Padding=new Thickness(8,4,8,4),ToolTip="Search product name, SKU or barcode"};
    private readonly Grid cards=Columns(1.05,1,.96,1.06,.77),charts=Columns(1.22,1);
    private readonly Border trend=Panel(),donut=Panel();private readonly StackPanel tabs=new(){Orientation=Orientation.Horizontal},extraFilters=new(){Orientation=Orientation.Horizontal};
    private readonly DockPanel tableHost=new();private readonly TextBlock notice=Text("",12),pagination=Text("",12),previewBadge=Text("Preview Data",11,true,Paint("#805500"));private readonly Button exportButton,printButton,generateButton;
    private ReportData? data;private ReportTable? table;private object[][] visibleRows=[];private int selectedReport,page,sortColumn=-1,generation;private bool descending,settingRange,changingChoices,changingTrendOptions;private string? error;
    public ReportsView(PosPlan plan=PosPlan.Starter,bool isAdministrator=false)
    {
        var branchId=Application.Current?.Properties["BranchId"] as string??"local";access=new(plan,InventoryCatalog.CurrentOperator,isAdministrator,branchId,Application.Current?.Properties["BranchAuthorized"] is true);branch.ItemsSource=new[]{branchId};branch.SelectedIndex=0;
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Xpos.UI;component/Views/ProductsView.Resources.xaml",UriKind.Relative)});
        exportButton=ProductsView.ActionButton("Export (CSV)",Export,ExportIcon);printButton=ProductsView.ActionButton("Print (PDF)",Print,DashboardIcons.Printer);generateButton=ProductsView.ActionButton("Generate Report",Generate,DashboardIcons.Search,true);
        var layout=Build();var viewport=new ScrollViewer{Content=layout,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Content=viewport;
        void Fit(){bool narrow=ActualWidth<760;layout.Height=Math.Max(narrow?820:620,ActualHeight-4);charts.ColumnDefinitions.Clear();charts.RowDefinitions.Clear();if(narrow){charts.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});charts.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});charts.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});Grid.SetColumn(trend,0);Grid.SetRow(trend,0);Grid.SetColumn(donut,0);Grid.SetRow(donut,1);}else{charts.ColumnDefinitions.Add(new(){Width=new GridLength(1.22,GridUnitType.Star)});charts.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});Grid.SetColumn(trend,0);Grid.SetRow(trend,0);Grid.SetColumn(donut,1);Grid.SetRow(donut,0);}}
        SizeChanged+=(_,_)=>Fit();Fit();preset.SelectionChanged+=(_,_)=>ApplyPreset();trendMetric.SelectionChanged+=(_,_)=>RenderCharts();trendGrouping.SelectionChanged+=(_,_)=>{if(!changingTrendOptions)Generate();};pageSize.SelectionChanged+=(_,_)=>{page=0;RenderTable();};
        foreach(var c in new[]{payment,cashier,category,status,branch,stock,offerType,grouping})c.SelectionChanged+=(_,_)=>{if(!changingChoices)Generate();};
        estimate.Checked+=(_,_)=>Generate();estimate.Unchecked+=(_,_)=>Generate();productSearch.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter)Generate();};
        Loaded+=(_,_)=>Generate();Unloaded+=(_,_)=>generation++;
    }

    private static ReportSnapshot PreviewSnapshot(ReportSnapshot current)
    {
        var now=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,current.Zone);var names=new[]{("Milk Powder 400 g","8901234560012","8901234560012","Dairy"),("Bread (Loaf)","8901234560013","8901234560013","Bakery"),("Eggs (Pack of 10)","8901234560014","8901234560014","Grocery"),("Rice (White) 1 kg","8901234560015","8901234560015","Grocery"),("Cooking Oil 1 L","8901234560016","8901234560016","Grocery"),("Tea Leaves 200 g","8901234560017","8901234560017","Beverages")};
        var ids=Enumerable.Range(0,38).Select(_=>Guid.NewGuid()).ToArray();var receipts=new List<CompletedReceipt>();
        for(int i=0;i<38;i++)
        {
            var at=now.AddTicks(-now.TimeOfDay.Ticks*i/38);var gross=i==37?3030m:600m;var discount=i==0?310m:i==1?40m:0m;var item=names[i%names.Length];var input=new PricingInput(1,null,item.Item2,item.Item1,item.Item4,1,gross);var quote=PricingEngine.Quote([input],discount,new([],[]),new([],current.Zone.Id),at);var method=i==0?"Cash":i==1?"Other":i%2==0?"Card":"Cash";
            receipts.Add(new(i+1,ids[i],at,null,method,"Operator",quote){Products=[new(1,item.Item2,item.Item3)],Payments=[new(method,quote.Total)]});
        }
        var returnSale=receipts[1];var returnedLine=returnSale.Pricing.Lines.Single();var retId=Guid.NewGuid();var ret=new SaleReturn(Guid.NewGuid(),Guid.NewGuid(),returnSale.OperationId,returnSale.Number,"RTN-PREVIEW-001",now,"Operator","local",[new(1,null,returnedLine.Name,returnedLine.Unit,1,560,StockDisposition.DoNotRestock,false)],"Customer Changed Mind","Preview example","Other",RefundHandling.ExternalConfirmed,"PREVIEW-REF",null,"");var payment=new RefundPayment(Guid.NewGuid(),ret.Id,now,"Other",560,"PREVIEW-REF","Operator","local",Guid.NewGuid());
        var catalog=current.Inventory.Products.Length>0?current.Inventory:new ProductCatalog(names.Select((x,i)=>new ProductRecord(x.Item1,x.Item2,x.Item3,x.Item4,"Piece",x.Item1.Contains("Milk")?1050:200,x.Item1.Contains("Milk")?1250:300,20,true){Id=Guid.NewGuid()}).ToArray(),names.Select(x=>x.Item4).Distinct().ToArray());
        return current with{Ledger=new(receipts.ToArray(),new SalesManagementData{Returns=[ret],Payments=[payment]},new CustomerData([],[],100,1249)),Inventory=catalog,IsPreview=true};
    }
    private static ComboBox Choice(string[] values)=>new(){ItemsSource=values,SelectedIndex=0,MinHeight=34,MinWidth=105};
    private static string Value(ComboBox c)=>c.SelectedItem as string??"All";
    private void SetRange(DateTime from,DateTime to){settingRange=true;start=from.Date;end=to.Date;dateSetters.GetValueOrDefault("From date")?.Invoke(start);dateSetters.GetValueOrDefault("To date")?.Invoke(end);settingRange=false;}
    private void ApplyPreset(){if(Value(preset)=="Custom Range")return;var dates=ReportingEngine.Dates(Value(preset),SalesReporting.Today);SetRange(dates.From,dates.To);Generate();}
    private void Clear(){changingChoices=true;changingTrendOptions=true;foreach(var c in new[]{payment,cashier,category,status,stock,offerType})c.SelectedIndex=0;trendGrouping.SelectedIndex=0;productSearch.Clear();estimate.IsChecked=false;changingChoices=false;changingTrendOptions=false;preset.SelectedIndex=0;var dates=ReportingEngine.Dates(Value(preset),SalesReporting.Today);SetRange(dates.From,dates.To);Generate();}
    private ReportFilter Filter()=>new(start,end,selectedReport==6?"All":Value(payment),selectedReport is 4 or 8?Value(cashier):"All",Value(category),selectedReport==6?"All":Value(status),access.BranchId,productSearch.Text.Trim(),Value(stock),Value(offerType),estimate.IsChecked==true&&access.Plan!=PosPlan.Starter&&access.IsManager,Value(grouping),Value(trendGrouping));
    private void Generate()=>_ = GenerateAsync();
    private async Task GenerateAsync()
    {
        if(changingChoices)return;int token=++generation;var filter=Filter();var kind=selectedReport;notice.Text="";exportButton.IsEnabled=printButton.IsEnabled=false;tableHost.Children.Clear();var loading=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};loading.Children.Add(new ProgressBar{IsIndeterminate=true,Width=110,Height=5,Margin=new Thickness(0,0,12,0)});loading.Children.Add(Text("Generating report…",14,false,Paint("#47515C")));tableHost.Children.Add(loading);
        try
        {
            var calculated=await Task.Run(()=>{var snapshot=ReportingEngine.Read();if(App.Backend.DemoEnabled&&snapshot.Ledger.Receipts.Length==0&&snapshot.Drawer.Sessions.Length==0&&snapshot.Drawer.Movements.Length==0)snapshot=PreviewSnapshot(snapshot);var report=ReportingEngine.Calculate(snapshot,filter,access);return (Report:report,Table:ReportingEngine.Table(report,kind));});
            if(token!=generation)return;data=calculated.Report;table=calculated.Table;error=null;page=0;sortColumn=-1;
            UpdateChoices(data.Source);Refresh();
        }
        catch(Exception e){if(token!=generation)return;error=e.Message;data=null;table=null;cards.Children.Clear();trend.Child=Text("Report unavailable",14);donut.Child=Text("Report unavailable",14);notice.Text=e.Message;RenderTable();}
        finally{if(token==generation){var hasRows=table!=null&&table.Rows.Length>0&&data?.Source.IsPreview!=true;exportButton.IsEnabled=printButton.IsEnabled=hasRows&&ReportingEngine.Allowed(selectedReport,access);}}
    }
    private void UpdateChoices(ReportSnapshot source)
    {
        changingChoices=true;
        void Update(ComboBox control,IEnumerable<string> values){var old=Value(control);var items=new[]{"All"}.Concat(values.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().Order()).ToArray();control.ItemsSource=items;control.SelectedItem=items.Contains(old)?old:"All";}
        var receipts=source.Ledger.Receipts.Where(s=>s.BranchId==access.BranchId).ToArray();Update(cashier,receipts.Select(s=>s.Operator).Concat(source.Ledger.Management.Payments.Where(p=>p.BranchId==access.BranchId).Select(p=>p.Operator)));Update(category,receipts.SelectMany(s=>s.Pricing.Lines.Select(l=>string.IsNullOrWhiteSpace(l.Category)?"Uncategorized":l.Category)).Concat(source.Inventory.Products.Select(p=>p.Category)));Update(offerType,receipts.SelectMany(s=>s.Pricing.Applied.Select(a=>a.Definition==null?"Recorded offer":PromotionRules.For(a.Definition).Scope.ToString())).Append("Manual / unclassified"));changingChoices=false;
    }
    private void Refresh()
    {
        if(data==null)return;var t=data.Totals;cards.Children.Clear();var metrics=new[]{("Gross Sales",Money(t.Gross),DashboardIcons.Cart,"#EFF9E8","#176500","Sale line value before discounts."),("Discounts",Money(t.Discounts),DashboardIcons.Tag,"#ECF3FC","#1249D5","Recorded product and bill discounts."),("Refunds",Money(t.Refunds),ReturnIcon,"#F5EEFC","#6D2DB8","Paid refunds processed during the selected period."),("Net Sales",Money(t.Net),DashboardIcons.Receipt,"#FCF6E6","#BA7100","Gross sales minus discounts and paid refunds."),("Transactions",t.Transactions.ToString(),DashboardIcons.Coins,"#EFF9E8","#176500","Completed sales in the selected period.")};
        for(int i=0;i<metrics.Length;i++){var m=metrics[i];Place(cards,Metric(m.Item1,m.Item2,m.Item3,m.Item4,m.Item5,m.Item6),i,new Thickness(0,0,i==4?0:12,0));}
        previewBadge.Visibility=data.Source.IsPreview?Visibility.Visible:Visibility.Collapsed;
        notice.Text=data.Source.IsPreview?"Preview only — export and printing disabled.":selectedReport==6?"Inventory report uses the current local stock snapshot.":selectedReport is 17 or 18 or 20?"Ledger uses date range; charts above show sales activity.":selectedReport==10?"Recorded receipt tax only; refund tax is not recorded.":"";notice.FontSize=12;notice.Foreground=Paint("#47515C");RenderCharts();RenderTable();
    }
    private static string Money(decimal value)=>"LKR "+Number(value);private static string Number(decimal value)=>value.ToString("N2",CultureInfo.InvariantCulture);
    private static string Share(decimal part,decimal total)=>total==0?"0.0%":(part/total).ToString("0.0%",CultureInfo.InvariantCulture);
}
