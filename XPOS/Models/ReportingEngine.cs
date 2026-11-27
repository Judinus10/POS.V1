using System.Globalization;
using Xpos.Application.Finance;
using Xpos.Application.Settings;
namespace Xpos.UI.Models;

internal record ReportFilter(DateTime From,DateTime To,string Payment="All",string Cashier="All",string Category="All",string Status="All",string Branch="local",string Search="",string Stock="All",string OfferType="All",bool EstimateCosts=false,string GroupBy="Product",string TrendGrouping="Auto");
internal record ReportLine(CompletedReceipt Sale,PricedLine Line,string Sku,decimal Gross,decimal Discount,decimal Net);
internal record ReportRefund(SaleReturn Return,RefundPayment? Payment,ReturnedLine Line,CompletedReceipt Sale);
internal record ReportTotals(decimal Gross,decimal Discounts,decimal Refunds,decimal Net,int Transactions,decimal Units,decimal Average,int Voided);
internal record ReportCollection(string Method,decimal Collected,decimal Refunded,int Transactions);
internal record ReportPoint(DateTime At,DateTime Through,string Label,decimal Gross,decimal Discounts,decimal Refunds,decimal Net,int Transactions);
internal record ReportTable(string[] Headers,object[][] Rows,string Note,int[] Numeric,object[]? Totals=null);
internal record ReportSnapshot(SalesLedgerSnapshot Ledger,ProductCatalog Inventory,TimeZoneInfo Zone){internal bool IsPreview{get;init;} internal DrawerState Drawer{get;init;}=new([],[]); internal string ShopName{get;init;}="XPOS Grocery";}
internal record ReportData(ReportFilter Filter,ReportTotals Totals,ReportLine[] Lines,ReportRefund[] Refunds,ReportCollection[] Collections,ReportPoint[] Trend,ReportSnapshot Source,SalesAccess Access);

internal static class ReportingEngine
{
    internal static readonly string[] Names=["Sales Summary","Top Selling Items","Category Sales","Daily Sales","Cashier Sales","Profit Report","Stock Report","Discount Report","Refund Report","Payment Reconciliation","Tax Report","Branch Sales","Branch Comparison","Consolidated Sales","Branch Profit","Branch Stock","Branch Payment Reconciliation","Cash Activity","Stock Movements","Customer Sales","Loyalty Activity"];
    internal static ReportSnapshot Read()=>LocalPosStore.ReadDocument<ReportSnapshot>(d=>new ReportSnapshot(SalesManagementStore.From(d),d.Get("products",()=>new ProductCatalog([],[])),(d.Contains(SettingsService.Section)?SettingsService.From(d).Zone():PromotionStore.Zone(d.Get("promotions",PromotionStore.Empty)))){Drawer=DrawerService.From(d),ShopName=SettingsService.From(d).Name});
    internal static (DateTime From,DateTime To) Dates(string preset,DateTime today)=>preset switch
    {"Yesterday"=>(today.AddDays(-1),today.AddDays(-1)),"Last 7 Days"=>(today.AddDays(-6),today),"This Month"=>(new(today.Year,today.Month,1),today),"Last Month"=>(new DateTime(today.Year,today.Month,1).AddMonths(-1),new DateTime(today.Year,today.Month,1).AddDays(-1)),"This Year"=>(new DateTime(today.Year,1,1),today),_=>(today,today)};
    internal static bool Allowed(int report,SalesAccess access,bool taxConfigured=false)=>report switch
    {10 or 17 or 18=>access.IsManager,4 or 5 or 7 or 19 or 20=>access.Plan!=PosPlan.Starter&&access.IsManager,>=11=>false,_=>true};
    internal static DateTime Local(DateTimeOffset at,TimeZoneInfo zone)=>TimeZoneInfo.ConvertTime(at,zone).DateTime;
    private static string Category(PricedLine l)=>string.IsNullOrWhiteSpace(l.Category)?"Uncategorized":l.Category;
    private static string ProductKey(ReportLine l)=>l.Line.ProductId?.ToString()??l.Line.Barcode+"|"+l.Line.Name;
    internal static SalePaymentSnapshot[] Payments(CompletedReceipt s)=>s.Payments.Length>0?s.Payments:[new(s.Payment,s.Pricing.Total)];
    internal static ReportData Calculate(ReportSnapshot snapshot,ReportFilter filter,SalesAccess access)
    {
        if(filter.To.Date<filter.From.Date)throw new InvalidOperationException("End date must be on or after start date.");
        if((filter.To-filter.From).TotalDays>3660)throw new InvalidOperationException("Choose a range of at most ten years.");
        if(!access.Allows(filter.Branch))throw new InvalidOperationException("A verified session for this branch is required.");
        if(filter.EstimateCosts&&(access.Plan==PosPlan.Starter||!access.IsManager||filter.Branch!="local"))throw new InvalidOperationException("Cost estimates require manager access.");
        var ledger=snapshot.Ledger;var zone=snapshot.Zone;
        bool In(DateTimeOffset at){var date=Local(at,zone).Date;return date>=filter.From.Date&&date<=filter.To.Date;}
        bool Cat(PricedLine l)=>filter.Category=="All"||Category(l)==filter.Category;
        bool Search(CompletedReceipt s,PricedLine l)=>filter.Search.Length==0||string.Join(" ",l.Name,l.Barcode,s.Products.FirstOrDefault(p=>p.LineKey==l.Key)?.Sku??"").Contains(filter.Search,StringComparison.OrdinalIgnoreCase);
        bool Payment(CompletedReceipt s)=>filter.Payment=="All"||filter.Payment=="Mixed"&&Payments(s).Length>1||Payments(s).Any(p=>p.Method==filter.Payment&&p.Amount>0);
        var scope=ledger.Receipts.Where(s=>s.BranchId==filter.Branch&&Payment(s)&&(filter.Status=="All"||ledger.Status(s)==filter.Status)&&s.Pricing.Lines.Any(l=>Cat(l)&&Search(s,l))).ToArray();
        var active=scope.Where(s=>!ledger.IsVoided(s)).ToDictionary(s=>s.OperationId);
        var sales=active.Values.Where(s=>In(s.At)&&(filter.Cashier=="All"||s.Operator==filter.Cashier)).ToArray();
        var lines=sales.SelectMany(s=>s.Pricing.Lines.Where(l=>Cat(l)&&Search(s,l)).Select(l=>
        {var gross=PricingEngine.Money(l.OriginalUnitPrice*l.Quantity);var net=PricingEngine.Refund(s.Pricing,l.Key,l.Quantity);return new ReportLine(s,l,s.Products.FirstOrDefault(p=>p.LineKey==l.Key)?.Sku??"",gross,gross-net,net);})).ToArray();
        var refundList=new List<ReportRefund>();
        var payByReturn=ledger.Management.Payments.GroupBy(p=>p.ReturnId).ToDictionary(g=>g.Key,g=>g.ToArray());
        foreach(var ret in ledger.Management.Returns)
        {
            if(!active.TryGetValue(ret.SaleId,out var sale))continue;
            if(payByReturn.TryGetValue(ret.Id,out var payments))
            {
                if(payments.Length!=1||payments[0].Amount!=ret.Amount||payments[0].Tender.Sum(p=>p.Amount)!=ret.Amount)throw new InvalidOperationException("Refund payment allocations require reconciliation: "+ret.Reference);
                var paid=payments[0];if(paid.Amount<0||ret.Lines.Any(l=>l.Quantity<=0||l.Amount<0))throw new InvalidOperationException("Invalid refund values: "+ret.Reference);if(In(paid.At)&&(filter.Cashier=="All"||paid.Operator==filter.Cashier))foreach(var l in ret.Lines.Where(l=>{var original=sale.Pricing.Lines.Single(p=>p.Key==l.LineKey);return Cat(original)&&Search(sale,original);}))refundList.Add(new(ret,paid,l,sale));
            }
            else if(In(ret.At)&&(filter.Cashier=="All"||ret.Operator==filter.Cashier))foreach(var l in ret.Lines.Where(l=>{var original=sale.Pricing.Lines.Single(p=>p.Key==l.LineKey);return Cat(original)&&Search(sale,original);}))refundList.Add(new(ret,null,l,sale));
        }
        var refunds=refundList.ToArray();var paidRefunds=refunds.Where(r=>r.Payment!=null).ToArray();var grossTotal=lines.Sum(l=>l.Gross);var discount=lines.Sum(l=>l.Discount);var refunded=paidRefunds.Sum(r=>r.Line.Amount);var netTotal=grossTotal-discount-refunded;
        var totals=new ReportTotals(grossTotal,discount,refunded,netTotal,sales.Length,lines.Sum(l=>l.Line.Quantity)-paidRefunds.Sum(r=>r.Line.Quantity),sales.Length==0?0:PricingEngine.Money(lines.Sum(l=>l.Net)/sales.Length),scope.Count(s=>ledger.IsVoided(s)&&In(s.At)));
        // Collections are original full-receipt allocations, never fabricated product-level tender splits.
        var collected=sales.SelectMany(s=>Payments(s).Select(p=>(s.OperationId,p.Method,p.Amount))).ToArray();
        foreach(var s in sales)if(Payments(s).Any(p=>p.Amount<0)||Payments(s).Sum(p=>p.Amount)!=s.Pricing.Total)throw new InvalidOperationException("Payment allocations do not reconcile: "+s.Code);
        var fullPaid=paidRefunds.DistinctBy(r=>r.Return.Id).SelectMany(r=>r.Payment!.Tender).ToArray();
        var methods=collected.Select(p=>p.Method).Concat(fullPaid.Select(p=>p.Method)).Distinct().Order().ToArray();
        var collections=methods.Select(m=>new ReportCollection(m,collected.Where(p=>p.Method==m).Sum(p=>p.Amount),fullPaid.Where(p=>p.Method==m).Sum(p=>p.Amount),collected.Where(p=>p.Method==m).Select(p=>p.OperationId).Distinct().Count())).ToArray();
        var days=(filter.To.Date-filter.From.Date).Days+1;
        var grouping=filter.TrendGrouping switch
        {
            "Hourly" when days==1=>"Hourly",
            "Daily" when days<=31=>"Daily",
            "Weekly" when days>=8=>"Weekly",
            "Monthly" when days>90=>"Monthly",
            _=>days==1?"Hourly":days<=31?"Daily":days<=90?"Weekly":"Monthly"
        };
        DateTime WeekStart(DateTime at)=>at.Date.AddDays(-((int)at.DayOfWeek+6)%7);
        DateTime Bucket(DateTime at)=>grouping switch{"Hourly"=>at.Date.AddHours(at.Hour),"Daily"=>at.Date,"Weekly"=>WeekStart(at),_=>new(at.Year,at.Month,1)};
        var lineBuckets=lines.GroupBy(l=>Bucket(Local(l.Sale.At,zone))).ToDictionary(g=>g.Key,g=>(Gross:g.Sum(l=>l.Gross),Net:g.Sum(l=>l.Net),Count:g.Select(l=>l.Sale.OperationId).Distinct().Count()));
        var returnBuckets=paidRefunds.GroupBy(r=>Bucket(Local(r.Payment!.At,zone))).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Line.Amount));
        var points=new List<ReportPoint>();var at=Bucket(filter.From.Date);var last=Bucket(filter.To.Date.AddDays(1).AddTicks(-1));
        while(at<=last)
        {
            lineBuckets.TryGetValue(at,out var a);returnBuckets.TryGetValue(at,out var b);
            var through=grouping switch{"Hourly"=>at.AddHours(1).AddTicks(-1),"Daily"=>at.Date.AddDays(1).AddTicks(-1),"Weekly"=>at.AddDays(7).AddTicks(-1),_=>at.AddMonths(1).AddTicks(-1)};
            var label=grouping switch{"Hourly"=>at.ToString("hh tt",CultureInfo.InvariantCulture),"Daily" when days<=7=>at.ToString("ddd",CultureInfo.InvariantCulture),"Daily"=>at.ToString("dd MMM",CultureInfo.InvariantCulture),"Weekly"=>$"Week {((at.Date-WeekStart(filter.From.Date)).Days/7)+1}",_=>at.ToString("MMM yy",CultureInfo.InvariantCulture)};
            points.Add(new(at,through,label,a.Gross,a.Gross-a.Net,b,a.Net-b,a.Count));
            at=grouping switch{"Hourly"=>at.AddHours(1),"Daily"=>at.AddDays(1),"Weekly"=>at.AddDays(7),_=>at.AddMonths(1)};
        }
        return new(filter,totals,lines,refunds,collections,points.ToArray(),snapshot,access);
    }
    internal static ReportTable Table(ReportData d,int kind)
    {
        if(!Allowed(kind,d.Access))return new(["Status"],[["Unavailable under this edition/session or missing configured integration."]],"No protected or unsupported report data was exposed.",[]);
        if(kind==6&&d.Filter.Branch!="local")return new(["Status"],[["Branch inventory storage is not connected."]],"Local inventory cannot be presented as another branch stock.",[]);
        var f=d.Filter;var t=d.Totals;var paid=d.Refunds.Where(r=>r.Payment!=null).ToArray();
        const string basis="Gross before discounts; Net = Gross − Discounts − paid refunds. Sales use sale dates; paid refunds use processing dates, including older sales. Tender filters select whole receipts containing the method, not inferred product/tender splits. This is period activity, not a revenue-recognition statement.";
        if(kind==0||kind==13)return new(["Description","Value"],[["Gross Sales (LKR)",t.Gross],["Discounts (LKR)",t.Discounts],["Paid Refunds (LKR)",t.Refunds],["Net Period Activity (LKR)",t.Net],["Transactions",t.Transactions],["Average Original Final Sale (LKR)",t.Average],["Net Units (settled returns deducted)",t.Units],["Voided Transactions",t.Voided],..d.Collections.Select(p=>new object[]{p.Method+" collections (LKR)",p.Collected})],basis,[1]);
        if(kind is 1 or 2 or 5 or 14)
        {
            var profit=kind is 5 or 14;var category=kind==2||profit&&f.GroupBy=="Category";var groups=d.Lines.GroupBy(l=>category?Category(l.Line):ProductKey(l)).ToDictionary(g=>g.Key,g=>g.ToArray());
            // Include refund-only products even if their original sale is outside this period.
            foreach(var r in paid){var line=r.Sale.Pricing.Lines.Single(l=>l.Key==r.Line.LineKey);var key=category?Category(line):line.ProductId?.ToString()??line.Barcode+"|"+line.Name;if(!groups.ContainsKey(key))groups[key]=[];}
            var rows=new List<object[]>();int rank=0;
            string ReturnKey(ReportRefund r){var l=r.Sale.Pricing.Lines.Single(l=>l.Key==r.Line.LineKey);return category?Category(l):l.ProductId?.ToString()??l.Barcode+"|"+l.Name;}
            var returnsByGroup=paid.GroupBy(ReturnKey).ToDictionary(g=>g.Key,g=>g.ToArray());
            foreach(var (key,items) in groups.OrderByDescending(g=>g.Value.Sum(l=>l.Net)-(returnsByGroup.TryGetValue(g.Key,out var rr)?rr.Sum(r=>r.Line.Amount):0)))
            {
                var returned=returnsByGroup.GetValueOrDefault(key)??Array.Empty<ReportRefund>();
                var first=items.FirstOrDefault();var old=returned.FirstOrDefault();var original=first?.Line??old!.Sale.Pricing.Lines.Single(l=>l.Key==old.Line.LineKey);var name=category?key:original.Name;var savedSku=first?.Sku??old?.Sale.Products.FirstOrDefault(p=>p.LineKey==original.Key)?.Sku??"";
                var qty=items.Sum(l=>l.Line.Quantity)-returned.Sum(r=>r.Line.Quantity);var gross=items.Sum(l=>l.Gross);var discount=items.Sum(l=>l.Discount);var refund=returned.Sum(r=>r.Line.Amount);var net=items.Sum(l=>l.Net)-refund;
                // Lines and returns were already filtered before grouping; do not filter the group label again.
                if(profit)
                {
                    decimal? Cost(CompletedReceipt sale,int key,Guid? id)=>sale.Products.FirstOrDefault(p=>p.LineKey==key)?.UnitCost??(f.EstimateCosts?d.Source.Inventory.Products.FirstOrDefault(p=>p.Id==id)?.Cost:null);
                    var soldCosts=items.Select(l=>(Cost:Cost(l.Sale,l.Line.Key,l.Line.ProductId),Qty:l.Line.Quantity)).ToArray();
                    var restoredCosts=returned.Where(r=>r.Line.Restocked).Select(r=>(Cost:Cost(r.Sale,r.Line.LineKey,r.Line.ProductId),Qty:r.Line.Quantity)).ToArray();
                    bool available=soldCosts.All(l=>l.Cost.HasValue)&&restoredCosts.All(l=>l.Cost.HasValue);
                    decimal? cogs=available?PricingEngine.Money(soldCosts.Sum(l=>l.Cost!.Value*l.Qty)-restoredCosts.Sum(l=>l.Cost!.Value*l.Qty)):null;
                    var gain=cogs.HasValue?net-cogs.Value:(decimal?)null;
                    rows.Add([name,qty,net,cogs.HasValue?cogs.Value:"Not recorded",gain.HasValue?gain.Value:"Unavailable",gain.HasValue&&net!=0?gain.Value/net*100:"—"]);
                }
                else if(category)rows.Add([name,items.Select(ProductKey).Concat(returned.Select(r=>{var historical=r.Sale.Pricing.Lines.Single(l=>l.Key==r.Line.LineKey);return historical.ProductId?.ToString()??historical.Barcode+"|"+historical.Name;})).Distinct().Count(),qty,gross,discount,refund,net,t.Net==0?0:net/t.Net*100]);
                else rows.Add([++rank,name,savedSku.Length>0?savedSku:original.Barcode,Category(original),qty,gross,discount,refund,net]);
            }
            return profit?new([category?"Category":"Product","Net Units","Net Revenue (LKR)","COGS (LKR)","Trading Margin (LKR)","Margin (%)"],rows.ToArray(),f.EstimateCosts?"ESTIMATE: saved cost at sale where available, current catalog cost otherwise. Missing cost remains unavailable. Trading margin includes tax and excludes operating expenses; only settled stock-restored returns reverse cost.":"Saved unit cost at sale; older receipts without cost are unavailable. Trading margin includes tax and excludes operating expenses; only settled stock-restored returns reverse cost. This is not statutory profit or an inventory valuation statement.",[1,2,3,4,5]):category?new(["Category","Products","Net Units","Gross (LKR)","Discounts (LKR)","Refunds (LKR)","Net (LKR)","Contribution (%)"],rows.ToArray(),basis,[1,2,3,4,5,6,7],["Total",rows.Sum(r=>Convert.ToInt32(r[1])),rows.Sum(r=>Convert.ToDecimal(r[2])),rows.Sum(r=>Convert.ToDecimal(r[3])),rows.Sum(r=>Convert.ToDecimal(r[4])),rows.Sum(r=>Convert.ToDecimal(r[5])),rows.Sum(r=>Convert.ToDecimal(r[6])),rows.Sum(r=>Convert.ToDecimal(r[7]))==0?0:100]):new(["Rank","Product","SKU / Barcode","Category","Net Units","Gross (LKR)","Discounts (LKR)","Refunds (LKR)","Net (LKR)"],rows.ToArray(),basis,[0,4,5,6,7,8],["Total","","","",rows.Sum(r=>Convert.ToDecimal(r[4])),rows.Sum(r=>Convert.ToDecimal(r[5])),rows.Sum(r=>Convert.ToDecimal(r[6])),rows.Sum(r=>Convert.ToDecimal(r[7])),rows.Sum(r=>Convert.ToDecimal(r[8]))]);
        }
        if(kind is 3 or 4)
        {
            var daily=kind==3;var zone=d.Source.Zone;var keys=daily?Enumerable.Range(0,(f.To.Date-f.From.Date).Days+1).Select(i=>f.From.Date.AddDays(i).ToString("yyyy-MM-dd")):d.Lines.Select(l=>l.Sale.Operator).Concat(paid.Select(r=>r.Payment!.Operator)).Distinct();
            var rows=keys.Select(k=>{var lines=d.Lines.Where(l=>(daily?Local(l.Sale.At,zone).ToString("yyyy-MM-dd"):l.Sale.Operator)==k).ToArray();var returns=paid.Where(r=>(daily?Local(r.Payment!.At,zone).ToString("yyyy-MM-dd"):r.Payment!.Operator)==k).ToArray();var count=lines.Select(l=>l.Sale.OperationId).Distinct().Count();var gross=lines.Sum(l=>l.Gross);var discount=lines.Sum(l=>l.Discount);var refund=returns.Sum(r=>r.Line.Amount);return daily?new object[]{k,count,gross,discount,refund,gross-discount-refund,count==0?0:PricingEngine.Money(lines.Sum(l=>l.Net)/count)}:new object[]{k,count,lines.Sum(l=>l.Line.Quantity),gross,discount,refund,gross-discount-refund,count==0?0:PricingEngine.Money(lines.Sum(l=>l.Net)/count)};}).ToArray();
            return new(daily?["Date","Transactions","Gross (LKR)","Discounts (LKR)","Refunds (LKR)","Net (LKR)","Avg Sale (LKR)"]:["Cashier","Transactions","Units Sold","Gross (LKR)","Discounts (LKR)","Refunds Processed","Net Activity (LKR)","Avg Sale (LKR)"],rows,basis+" Refunds belong to the processing operator.",daily?[1,2,3,4,5,6]:[1,2,3,4,5,6,7],daily?["Total",t.Transactions,t.Gross,t.Discounts,t.Refunds,t.Net,t.Average]:["Total",t.Transactions,d.Lines.Sum(l=>l.Line.Quantity),t.Gross,t.Discounts,t.Refunds,t.Net,t.Average]);
        }
        if(kind is 6 or 15)
        {
            var products=d.Source.Inventory.Products.Where(p=>(f.Category=="All"||(string.IsNullOrWhiteSpace(p.Category)?"Uncategorized":p.Category)==f.Category)&&(f.Stock=="All"||(f.Stock=="Inactive"?!p.Active:p.Active&&InventoryCatalog.StockState(p)==f.Stock))&&string.Join(" ",p.Name,p.Sku,p.Barcode).Contains(f.Search,StringComparison.OrdinalIgnoreCase)).ToArray();
            var showCost=f.EstimateCosts;var rows=products.Select(p=>showCost?new object[]{p.Name,p.Sku.Length>0?p.Sku:p.Barcode,p.Category,p.TrackInventory?p.Stock:"Not tracked",p.MinimumStock,!p.Active?"Inactive":InventoryCatalog.StockState(p),p.Cost,p.TrackInventory?PricingEngine.Money(p.Stock*p.Cost):"—"}:new object[]{p.Name,p.Sku.Length>0?p.Sku:p.Barcode,p.Category,p.TrackInventory?p.Stock:"Not tracked",p.MinimumStock,!p.Active?"Inactive":InventoryCatalog.StockState(p)}).ToArray();
            return new(showCost?["Product","SKU / Barcode","Category","Stock","Minimum","Status","Current Cost (LKR)","Estimated Value (LKR)"]:["Product","SKU / Barcode","Category","Stock","Minimum","Status"],rows,"CURRENT local inventory snapshot, independent of selected sales dates. No inventory valuation method is configured; any value shown is a current-cost estimate. Branch inventory storage is not available.",showCost?[3,4,6,7]:[3,4],showCost?["Total","","","","","","",products.Where(p=>p.TrackInventory).Sum(p=>PricingEngine.Money(p.Stock*p.Cost))]:null);
        }
        if(kind==7)return Discounts(d);
        if(kind==8)return new(["Return","Original Receipt","Activity Date","Product","Qty","Amount (LKR)","Method","State","Reason","Processed By"],d.Refunds.Select(r=>new object[]{r.Return.Reference,r.Sale.Code,Local(r.Payment?.At??r.Return.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm"),r.Line.Name,r.Line.Quantity,r.Line.Amount,r.Payment?.Method??r.Return.RefundMethod,r.Payment!=null?"Completed":r.Return.Amount==0?"No refund due":"Pending",r.Return.Reason,r.Payment?.Operator??r.Return.Operator}).ToArray(),"Completed uses refund PAYMENT date; Pending uses return creation date and is excluded from paid totals.",[4,5],["Paid Total","","","","",t.Refunds,"","","",""]);
        if(kind is 9 or 16)
        {
            var rows=d.Collections.Select(p=>new object[]{p.Method,p.Collected,p.Refunded,p.Collected-p.Refunded,p.Transactions}).ToList();
            if(d.Access.IsManager && f.Branch=="local" && f.Payment=="All" && f.Category=="All" && f.Search.Length==0 && f.Status=="All" && f.Cashier=="All")
            {
                var sessions=d.Source.Drawer.Sessions.Where(s=>s.Day.Date>=f.From.Date&&s.Day.Date<=f.To.Date).OrderBy(s=>s.Day).ToArray();
                if(sessions.Length==0)rows.Add(["Cash drawer · Expected Cash","Unavailable","","",""]);
                foreach(var session in sessions)
                {
                    var totals=d.Source.Drawer.Totals(session);var prefix=$"Drawer {session.Day:yyyy-MM-dd} · ";
                    var expected=session.ExpectedAtClose??totals.Expected;
                    rows.Add([prefix+"Opening",session.Opening,"","",""]);
                    rows.Add([prefix+"Cash sales / refunds",totals.Sales,totals.Refunds,totals.Sales-totals.Refunds,""]);
                    rows.Add([prefix+"Manual cash in / out (incl. expenses)",totals.In,totals.Out,totals.In-totals.Out,""]);
                    rows.Add([prefix+(session.ClosedAt.HasValue?"Expected at close":"Expected (open)"),expected,"","",""]);
                    rows.Add([prefix+"Counted",session.Counted.HasValue?(object)session.Counted.Value:"Not closed","","",""]);
                    rows.Add([prefix+"Difference",session.Counted.HasValue?(object)(session.Counted.Value-expected):"Not closed","","",""]);
                }
                var outside=d.Source.Drawer.Movements.Where(m=>m.SessionId==null&&Local(m.At,d.Source.Zone).Date>=f.From.Date&&Local(m.At,d.Source.Zone).Date<=f.To.Date).ToArray();
                rows.Add(["Cash outside drawer sessions (recorded)",outside.Where(m=>m.Kind=="Sales").Sum(m=>m.Amount),-outside.Where(m=>m.Kind=="Cash Refund").Sum(m=>m.Amount),outside.Sum(m=>m.Amount),""]);
            }
            return new(["Payment Method","Sales Collections (LKR)","Refund Payments (LKR)","Net Collections (LKR)","Transactions"],rows.ToArray(),"Actual full-receipt tender allocations; tender filters select whole receipts containing that method. Mixed receipts split without duplicating money. Drawer details are contextual full sessions by opening business date, only for an unfiltered local manager report. They are not added to the collections totals. Older cash activity may predate drawer recording. Counts are per method; mixed receipts can appear in multiple method counts.",[1,2,3,4],["Total",d.Collections.Sum(p=>p.Collected),d.Collections.Sum(p=>p.Refunded),d.Collections.Sum(p=>p.Collected-p.Refunded),t.Transactions]);
        }
        if(kind is 17 or 18 or 20)
        {
            // Operational ledgers use their own recorded event dates, not the receipt filters.
            if(f.Branch!="local"||f.Payment!="All"||f.Status!="All"||f.Category!="All"||f.Search.Length>0||f.Cashier!="All")return new(["Status"],[["Clear receipt filters for this operational ledger."]],"Only the date range applies to this ledger.",[]);
            bool InPeriod(DateTimeOffset at)=>Local(at,d.Source.Zone).Date>=f.From.Date&&Local(at,d.Source.Zone).Date<=f.To.Date;
            if(kind==17)
            {
                var moves=d.Source.Drawer.Movements.Where(m=>InPeriod(m.At)).OrderByDescending(m=>m.At).ToArray();
                var rows=moves.Select(m=>new object[]{Local(m.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm"),m.Kind,m.Description,m.Operator,m.SessionId?.ToString()??"Outside drawer",m.Amount}).ToArray();
                return new(["Date","Type","Description","Operator","Session","Cash Change (LKR)"],rows,"Recorded local drawer movements only. Opening floats and closing counts are not cash movements; pre-Phase-9 activity may be absent. Expenses appear as negative cash movements.",[5],["Total movement","","","","",moves.Sum(m=>m.Amount)]);
            }
            if(kind==18)
            {
                var rows=d.Source.Inventory.Movements.Where(m=>InPeriod(m.At)).OrderByDescending(m=>m.At).Select(m=>new object[]{Local(m.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm"),d.Source.Inventory.Products.FirstOrDefault(p=>p.Id==m.ProductId)?.Name??m.ProductId.ToString(),m.Operation,m.QuantityChange,m.PreviousStock,m.NewStock,m.Reference,m.Operator}).ToArray();
                return new(["Date","Product","Operation","Change","Previous","New","Reference","Operator"],rows,"Recorded stock movements; product name uses current catalog. Do not sum quantities across different units.",[3,4,5]);
            }
            var history=d.Source.Ledger.Customers.LoyaltyHistory.Where(l=>l.At.Date>=f.From.Date&&l.At.Date<=f.To.Date).OrderByDescending(l=>l.At).ToArray();
            return new(["Recorded Date","Customer","Operation","Reference","Points Change","Recorded Balance"],history.Select(l=>new object[]{l.At.ToString("yyyy-MM-dd HH:mm"),d.Source.Ledger.Customers.Customers.FirstOrDefault(c=>c.Id==l.CustomerId)?.Name??l.CustomerId.ToString(),l.Operation,l.Reference,l.Change,l.BalanceAfter}).ToArray(),"Recorded loyalty transactions only. Legacy timestamps are local wall time; dynamically expired points are not separate ledger events. Recorded balance is not current available points.",[4,5],["Net recorded change","","","",history.Sum(l=>l.Change),""]);
        }
        if(kind==19)
        {
            var ids=d.Lines.Select(l=>l.Sale.CustomerId).Concat(paid.Select(r=>r.Sale.CustomerId)).Distinct().ToArray();
            var rows=ids.Select(id=>{var lines=d.Lines.Where(l=>l.Sale.CustomerId==id).ToArray();var returns=paid.Where(r=>r.Sale.CustomerId==id).ToArray();var name=id==null?"Walk-in":d.Source.Ledger.Customers.Customers.FirstOrDefault(c=>c.Id==id)?.Name??lines.FirstOrDefault()?.Sale.CustomerName??returns.FirstOrDefault()?.Sale.CustomerName??id.ToString();var collected=lines.Sum(l=>l.Net);var refunded=returns.Sum(r=>r.Line.Amount);return new object[]{name,lines.Select(l=>l.Sale.OperationId).Distinct().Count(),collected,refunded,collected-refunded};}).OrderByDescending(r=>(decimal)r[4]).ToArray();
            return new(["Customer","Transactions","Sales after Discounts (LKR)","Paid Refunds (LKR)","Net Activity (LKR)"],rows,basis,[1,2,3,4],["Total",t.Transactions,t.Gross-t.Discounts,t.Refunds,t.Net]);
        }
        if(kind==10)
        {
            // Tax is stored per receipt, never inferred from the current rate or allocated to individual products.
            if(f.Category!="All"||f.Search.Length>0)return new(["Status"],[["Clear product and category filters for receipt-level tax reporting."]],"Tax is stored per receipt, not per product.",[]);
            var sales=d.Lines.Select(l=>l.Sale).DistinctBy(s=>s.OperationId).ToArray();
            var rows=sales.GroupBy(s=>(s.TaxName,s.TaxRate)).OrderBy(g=>g.Key.TaxName).ThenBy(g=>g.Key.TaxRate).Select(g=>new object[]{g.Key.TaxName??"Not recorded",g.Key.TaxRate.HasValue?(object)g.Key.TaxRate.Value:"Unknown",g.Count(),g.Sum(s=>s.Pricing.Total),g.Key.TaxRate.HasValue?(object)g.Sum(s=>s.Tax):"Not recorded"}).ToArray();
            return new(["Tax Name","Rate (%)","Receipts","Tax-inclusive Sales (LKR)","Recorded Tax (LKR)"],rows,"Original receipt tax only; refund tax allocations are not stored. Not a net tax liability or tax filing report. Unknown historical tax is not treated as zero.",[1,2,3,4]);
        }
        return new(["Status"],[["Unavailable: required tax or verified cross-branch integrations are not configured."]],"No unsupported backend or historical values have been fabricated.",[]);
    }
    private static ReportTable Discounts(ReportData d)
    {
        var rows=new List<object[]>();
        foreach(var group in d.Lines.GroupBy(l=>l.Sale.OperationId))
        {
            var sale=group.First().Sale;var keys=group.Select(l=>l.Line.Key).ToHashSet();decimal assigned=0;
            foreach(var applied in sale.Pricing.Applied)
            {
                var amount=applied.Allocations.Where(a=>keys.Contains(a.LineKey)).Sum(a=>a.Amount);if(amount<=0)continue;assigned+=amount;
                var type=applied.Definition==null?"Recorded offer":PromotionRules.For(applied.Definition).Scope.ToString();if(d.Filter.OfferType!="All"&&d.Filter.OfferType!=type)continue;
                rows.Add([applied.Name,type,string.Join("; ",group.Where(l=>applied.Allocations.Any(a=>a.LineKey==l.Line.Key)).Select(l=>l.Line.Name)),applied.Uses,amount,sale.Code,Local(sale.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm")]);
            }
            var item=group.Sum(l=>l.Gross-l.Line.FinalLineTotal)-assigned;var bill=group.Sum(l=>l.Line.FinalLineTotal-l.Net);
            if(d.Filter.OfferType=="All"||d.Filter.OfferType=="Manual / unclassified")
            {
                if(item>0)rows.Add(["Manual / legacy product discount","Product residual",string.Join("; ",group.Select(l=>l.Line.Name)),1,item,sale.Code,Local(sale.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm")]);
                if(bill>0)rows.Add(["Manual bill discount","Bill",string.Join("; ",group.Select(l=>l.Line.Name)),1,bill,sale.Code,Local(sale.At,d.Source.Zone).ToString("yyyy-MM-dd HH:mm")]);
            }
        }
        return new(["Offer","Type","Products / Categories","Uses","Discount (LKR)","Related Sale","Period"],rows.ToArray(),"Saved applied allocations only. Residual manual/legacy discounts are listed once; current scheduled offers are never counted.",[3,4],["Total","","","",rows.Sum(r=>(decimal)r[4]),"",""]);
    }
    internal static string Csv(ReportTable table)=>"\uFEFF"+string.Join("\r\n",new[]{table.Headers.Select(h=>(object)h).ToArray()}.Concat(table.Rows).Concat(table.Totals==null?[]:new[]{table.Totals}).Select(row=>string.Join(",",row.Select(Cell))));
    private static string Cell(object value)=>value is decimal money?money.ToString("0.############################",CultureInfo.InvariantCulture):value is int or long?Convert.ToString(value,CultureInfo.InvariantCulture)!:CustomerRules.CsvCell(Convert.ToString(value,CultureInfo.InvariantCulture)??"");
}
