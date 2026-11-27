namespace Xpos.UI.Models;
internal static class SalesReporting
{
    internal static DateTime Today=>TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,PromotionStore.StoreTimeZone()).Date;
    internal static (DateTime From,DateTime To) Range(string preset,DateTime today)=>preset switch
    {"Yesterday"=>(today.Date.AddDays(-1),today.Date.AddDays(-1)),"Last 7 Days"=>(today.Date.AddDays(-6),today.Date),"This Month"=>(new(today.Year,today.Month,1),today.Date),_=>(today.Date,today.Date)};
    internal static bool Matches(SalesLedgerSnapshot state,CompletedReceipt sale,string query,string payment,string status)
    {
        var customer=state.Customers.Customers.FirstOrDefault(c=>c.Id==sale.CustomerId);
        string[] text=[sale.Code,sale.Operator,sale.CustomerName??customer?.Name??"",sale.CustomerPhone??customer?.Phone??""];
        var key=query.Trim();return (payment=="All Payments"||payment==sale.Payment||sale.Payments.Any(p=>p.Method==payment)||payment=="Mixed Payments"&&sale.Payments.Length>1)&&
            (status=="All Statuses"||state.Status(sale)==status)&&(key.Length==0||text.Any(s=>s.Contains(key,StringComparison.OrdinalIgnoreCase))||
                sale.Pricing.Lines.Any(l=>l.Name.Contains(key,StringComparison.OrdinalIgnoreCase)||l.Barcode.Contains(key,StringComparison.OrdinalIgnoreCase))||sale.Products.Any(p=>p.Sku.Contains(key,StringComparison.OrdinalIgnoreCase)||p.Barcode.Contains(key,StringComparison.OrdinalIgnoreCase)));
    }
    internal static SalesMetrics Metrics(SalesLedgerSnapshot state,IEnumerable<CompletedReceipt> eligible,DateTime from,DateTime to,TimeZoneInfo? zone=null)
    {
        DateTime Day(DateTimeOffset at)=>zone==null?at.Date:ReportingEngine.Local(at,zone).Date;
        var scope=eligible.Where(s=>!state.IsVoided(s)).ToArray();var ids=scope.Select(s=>s.OperationId).ToHashSet();
        var sales=scope.Where(s=>Day(s.At)>=from.Date&&Day(s.At)<=to.Date).ToArray();
        var returnIds=state.Management.Returns.Where(r=>ids.Contains(r.SaleId)).Select(r=>r.Id).ToHashSet();
        var refunds=state.Management.Payments.Where(p=>returnIds.Contains(p.ReturnId)&&Day(p.At)>=from.Date&&Day(p.At)<=to.Date).Sum(p=>p.Amount);
        var gross=sales.Sum(s=>s.Pricing.Total);return new(gross,sales.Length,refunds,gross-refunds,sales.Sum(s=>s.Pricing.Discount));
    }
    internal static decimal CashRefunds(SalesLedgerSnapshot state,DateTime day,TimeZoneInfo? zone=null)=>state.Management.Payments.Where(p=>p.BranchId=="local"&&(zone==null?p.At.Date:ReportingEngine.Local(p.At,zone).Date)==day.Date).Sum(p=>p.CashAmount());
    internal static ReportSaleLine[] ActivityLines(SalesLedgerSnapshot state,CompletedReceipt[] eligible,DateTime from,DateTime to)
    {
        var active=eligible.Where(s=>!state.IsVoided(s)).ToDictionary(s=>s.OperationId);
        var positive=SaleJournal.Lines(active.Values.Where(s=>s.At.Date>=from.Date&&s.At.Date<=to.Date).ToArray());
        var refunds=state.Management.Payments.Where(p=>p.At.Date>=from.Date&&p.At.Date<=to.Date).SelectMany(p=>
        {
            var ret=state.Management.Returns.FirstOrDefault(r=>r.Id==p.ReturnId);if(ret==null||!active.TryGetValue(ret.SaleId,out var sale))return Array.Empty<ReportSaleLine>();
            return ret.Lines.Select(l=>new ReportSaleLine(l.ProductId,sale.Pricing.Lines.Single(x=>x.Key==l.LineKey).Barcode,l.Name,sale.Pricing.Lines.Single(x=>x.Key==l.LineKey).Category,-l.Quantity,-l.Amount,p.At,p.Operator,sale.Payment)).ToArray();
        });return [..positive,..refunds];
    }
}
