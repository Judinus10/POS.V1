namespace Xpos.UI.Models;

public record SaleProductSnapshot(int LineKey,string Barcode,string Sku)
{
    public decimal? UnitCost { get; init; }
}
public record SalePaymentSnapshot(string Method,decimal Amount,string? Reference=null);
public record SalesAccess(PosPlan Plan,string Operator,bool IsManager=false,string BranchId="local",bool BranchAuthorized=false)
{
    public bool Allows(string branch)=>!string.IsNullOrWhiteSpace(Operator)&&branch==BranchId&&(Plan!=PosPlan.Advanced||BranchAuthorized);
    public bool MayReturn(string branch)=>Allows(branch)&&(Plan==PosPlan.Starter||IsManager);
}
public enum StockDisposition { Sellable, Unsellable, DoNotRestock }
public enum RefundHandling { CashPaid, Pending, ExternalConfirmed }
public record ReturnSelection(int LineKey,decimal Quantity,StockDisposition Disposition);
public record ReturnRequest(Guid OperationId,Guid SaleId,ReturnSelection[] Lines,string Reason,string Note,string RefundMethod,
    RefundHandling Handling,string Reference,long ExpectedRevision,bool ExternalConfirmation=false);
public record ReturnedLine(int LineKey,Guid? ProductId,string Name,string Unit,decimal Quantity,decimal Amount,StockDisposition Disposition,bool Restocked);
public record SaleReturn(Guid Id,Guid OperationId,Guid SaleId,int SaleNumber,string Reference,DateTimeOffset At,string Operator,string BranchId,
    ReturnedLine[] Lines,string Reason,string Note,string RefundMethod,RefundHandling Handling,string PaymentReference,string? ApprovedBy,string Fingerprint)
{
    public decimal Amount=>Lines.Sum(l=>l.Amount);
    public SalePaymentSnapshot[] Allocations {get;init;}=[];
    [System.Text.Json.Serialization.JsonIgnore]
    public SalePaymentSnapshot[] Tender => Allocations.Length>0?Allocations:Amount==0?[]:[new(RefundMethod,Amount)];
}
public record RefundPayment(Guid Id,Guid ReturnId,DateTimeOffset At,string Method,decimal Amount,string Reference,string Operator,string BranchId,Guid OperationId)
{
    public SalePaymentSnapshot[] Allocations {get;init;}=[];
    [System.Text.Json.Serialization.JsonIgnore]
    public SalePaymentSnapshot[] Tender => Allocations.Length>0?Allocations:Amount==0?[]:[new(Method,Amount)];
    public decimal CashAmount()=>Tender.Where(p=>p.Method=="Cash").Sum(p=>p.Amount);
}
public record SaleVoid(Guid SaleId,DateTimeOffset At,string Operator,string Reason,string BranchId);
public record SalesManagementData
{
    public long Revision {get;init;}
    public int NextReturn {get;init;}=1;
    public SaleReturn[] Returns {get;init;}=[];
    public RefundPayment[] Payments {get;init;}=[];
    public SaleVoid[] Voids {get;init;}=[];
}
public record SalesLedgerSnapshot(CompletedReceipt[] Receipts,SalesManagementData Management,CustomerData Customers)
{
    public bool IsVoided(CompletedReceipt sale)=>sale.Voided||Management.Voids.Any(v=>v.SaleId==sale.OperationId);
    public SaleReturn[] ReturnsFor(Guid sale)=>Management.Returns.Where(r=>r.SaleId==sale).OrderByDescending(r=>r.At).ToArray();
    public decimal Returned(Guid sale,int key)=>Management.Returns.Where(r=>r.SaleId==sale).SelectMany(r=>r.Lines).Where(l=>l.LineKey==key).Sum(l=>l.Quantity);
    public decimal Refunded(Guid sale)=>Management.Payments.Where(p=>Management.Returns.Any(r=>r.Id==p.ReturnId&&r.SaleId==sale)).Sum(p=>p.Amount);
    public decimal Pending(Guid sale)=>ReturnsFor(sale).Sum(r=>r.Amount)-Refunded(sale);
    public string Status(CompletedReceipt sale)=>IsVoided(sale)?"Voided":ReturnsFor(sale.OperationId).Length==0?"Completed":
        sale.Pricing.Lines.All(l=>Returned(sale.OperationId,l.Key)>=l.Quantity)?"Fully Returned":"Partially Returned";
}
public record SalesMetrics(decimal Gross,int Transactions,decimal Refunds,decimal Net,decimal Discounts);
