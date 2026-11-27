using Xpos.Application.Settings;
using Xpos.Application.Checkout;
using Xpos.Application.Security;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
namespace Xpos.UI.Models;

internal static class SalesManagementStore
{
    internal static event Action? Changed;
    internal static SalesLedgerSnapshot From(PosDocument d)=>new(d.Get("receipts",()=>Array.Empty<CompletedReceipt>()),d.Get("sales-management",()=>new SalesManagementData()),d.Get("customers",()=>new CustomerData([],[],100,1249)));
    internal static SalesLedgerSnapshot Read()=>LocalPosStore.ReadDocument(From);
    internal static string Fingerprint(ReturnRequest r)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(r with{Lines=r.Lines.OrderBy(l=>l.LineKey).ToArray(),ExpectedRevision=0}))));
    internal static ReturnedLine[] Quote(SalesLedgerSnapshot state,CompletedReceipt sale,ReturnSelection[] selection,SalesAccess access)
    {
        if(!access.MayReturn(sale.BranchId))throw new InvalidOperationException("This return requires an authorized manager and the correct branch session.");
        if(state.IsVoided(sale))throw new InvalidOperationException("Voided sales cannot be returned.");
        if(selection.Length==0||selection.Select(l=>l.LineKey).Distinct().Count()!=selection.Length)throw new InvalidOperationException("Select products once and enter return quantities.");
        return selection.Select(s=>
        {
            var line=sale.Pricing.Lines.SingleOrDefault(l=>l.Key==s.LineKey)??throw new InvalidOperationException("A selected product does not belong to this receipt.");
            if(!Enum.IsDefined(s.Disposition)||!QuantityRules.Valid(s.Quantity,line.Unit)||s.Quantity+state.Returned(sale.OperationId,line.Key)>line.Quantity)throw new InvalidOperationException("Return quantity exceeds the remaining quantity or is invalid for "+line.Name+".");
            var amount=PricingEngine.Refund(sale.Pricing,line.Key,s.Quantity,state.Returned(sale.OperationId,line.Key));
            return new ReturnedLine(line.Key,line.ProductId,line.Name,line.Unit,s.Quantity,amount,s.Disposition,false);
        }).ToArray();
    }
    internal static SaleReturn Process(ReturnRequest request,SalesAccess access)
    {
        OperationAccess.Require(Permission.Refund); OperationAccess.RequireActor(access.Operator);
        var result=LocalPosStore.Update(d=>
        {
            var state=From(d);var data=state.Management;var fingerprint=Fingerprint(request);
            var repeated=data.Returns.FirstOrDefault(r=>r.OperationId==request.OperationId);
            if(repeated!=null){if(repeated.Fingerprint!=fingerprint||repeated.Operator!=access.Operator||!access.MayReturn(repeated.BranchId))throw new InvalidOperationException("This return operation was already used for different values or another branch.");return repeated;}
            if(state.Receipts.Any(s=>s.OperationId==request.OperationId)||data.Payments.Any(p=>p.OperationId==request.OperationId))throw new InvalidOperationException("This operation identifier is already in use.");
            var sale=state.Receipts.SingleOrDefault(s=>s.OperationId==request.SaleId)??throw new InvalidOperationException("Original sale was not found.");
            if(data.Revision!=request.ExpectedRevision)throw new InvalidOperationException("Return history changed. Reopen this dialog and review remaining quantities.");
            if (d.Contains(SettingsService.Section))
            {
                var settings=SettingsService.From(d);
                if (!settings.Enabled("returns_enabled",true)) throw new InvalidOperationException("Returns are disabled in Settings.");
                if (DateTimeOffset.UtcNow > sale.At.AddDays((double)settings.Number("return_days",7))) throw new InvalidOperationException("The configured return period has expired.");
                if (!settings.Enabled("restore_stock",true) && request.Lines.Any(l=>l.Disposition==StockDisposition.Sellable)) throw new InvalidOperationException("Stock restoration is disabled; select Do Not Restock.");
            }
            var lines=Quote(state,sale,request.Lines,access);
            ValidateRequest(request,sale);
            var returnedAmount=lines.Sum(l=>l.Amount);
            var allocations=RefundRules.Allocate(state,sale,returnedAmount);
            var method=RefundRules.Method(allocations);
            if(request.RefundMethod!="Original"&&request.RefundMethod!=method&&returnedAmount>0)throw new InvalidOperationException("Refund must follow the remaining original payment methods.");
            RefundRules.Validate(allocations,request.Handling,request.Reference,request.ExternalConfirmation);
            if(request.Reason=="Sale Cancellation"&&(state.ReturnsFor(sale.OperationId).Length!=0||!sale.Pricing.Lines.All(l=>lines.Any(r=>r.LineKey==l.Key&&r.Quantity==l.Quantity))))
                throw new InvalidOperationException("Cancellation requires a full return of an untouched sale.");
            if(returnedAmount+state.ReturnsFor(sale.OperationId).Sum(r=>r.Amount)>sale.Pricing.Total)throw new InvalidOperationException("Refund exceeds the remaining original payable amount.");
            var at=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,PromotionStore.Zone(d.Get("promotions",PromotionStore.Empty)));
            var id=Guid.NewGuid();var reference=$"RTN-{data.NextReturn:D6}";
            var catalog=d.Get("products",()=>new ProductCatalog([],[]));var products=catalog.Products.ToDictionary(p=>p.Id);var moves=new List<StockMovement>();
            for(int i=0;i<lines.Length;i++)if(lines[i].Disposition==StockDisposition.Sellable)
            {
                var line=lines[i];if(line.ProductId is not Guid productId||!products.TryGetValue(productId,out var product))throw new InvalidOperationException("This product cannot be restocked. Choose Do Not Restock.");
                var originallyDeducted=-catalog.Movements.Where(m=>m.ProductId==productId&&m.OperationId==sale.OperationId&&m.Operation=="Sale").Sum(m=>m.QuantityChange);
                var priorRestock=state.ReturnsFor(sale.OperationId).SelectMany(r=>r.Lines).Where(l=>l.ProductId==productId&&l.Restocked).Sum(l=>l.Quantity);
                var requestedRestock=lines.Where(l=>l.ProductId==productId&&l.Disposition==StockDisposition.Sellable).Sum(l=>l.Quantity);
                if(originallyDeducted<priorRestock+requestedRestock||!product.TrackInventory)throw new InvalidOperationException("No matching original stock deduction is available for restocking "+product.Name+". Choose Do Not Restock.");
                var next=checked(product.Stock+line.Quantity);moves.Add(InventoryCatalog.Movement(product,"Return",next,request.Reason,reference+" / "+sale.Code,access.Operator,request.OperationId));products[productId]=product with{Stock=next};lines[i]=line with{Restocked=true};
            }
            if(moves.Count>0)d.Set("products",catalog with{Products=catalog.Products.Select(p=>products[p.Id]).ToArray(),Movements=[..catalog.Movements,..moves],Revision=checked(catalog.Revision+1)});
            var record=new SaleReturn(id,request.OperationId,sale.OperationId,sale.Number,reference,at,access.Operator,sale.BranchId,lines,request.Reason.Trim(),request.Note.Trim(),method,request.Handling,request.Reference.Trim(),access.Operator,fingerprint){Allocations=allocations};
            var payments=data.Payments;
            if(returnedAmount>0&&request.Handling!=RefundHandling.Pending)payments=[..payments,new RefundPayment(Guid.NewGuid(),id,at,method,returnedAmount,request.Reference.Trim(),access.Operator,sale.BranchId,request.OperationId){Allocations=allocations}];
            if(returnedAmount>0&&request.Handling!=RefundHandling.Pending) Xpos.Application.Finance.DrawerService.RecordCash(d,request.OperationId,"Cash Refund",allocations.Where(p=>p.Method=="Cash").Sum(p=>p.Amount),"Cash refund "+reference);
            ReversePoints(d,state,sale,record);
            d.Set("sales-management",data with{Returns=[..data.Returns,record],Payments=payments,NextReturn=checked(data.NextReturn+1),Revision=checked(data.Revision+1)});return record;
        });
        Changed?.Invoke();return result;
    }
    private static void ValidateRequest(ReturnRequest request,CompletedReceipt sale)
    {
        string[] reasons=["Damaged Product","Expired Product","Wrong Product","Customer Changed Mind","Quality Issue","Other","Sale Cancellation"];
        if(request.OperationId==Guid.Empty||!reasons.Contains(request.Reason)||request.Note.Length>2000||request.Reason=="Other"&&string.IsNullOrWhiteSpace(request.Note))throw new InvalidOperationException("Choose a return reason; Other requires an explanation.");
        if(request.RefundMethod is not ("Original" or "Cash" or "Card" or "Other" or "Mixed"))throw new InvalidOperationException("Choose the original payment methods.");
    }
    private static void ReversePoints(PosDocument d,SalesLedgerSnapshot state,CompletedReceipt sale,SaleReturn returned)
    {
        if(sale.CustomerId is not Guid id)return;var purchase=state.Customers.Purchases.FirstOrDefault(p=>p.CustomerId==id&&p.Receipt==sale.Code);if(purchase==null||purchase.Points<=0)return;
        var cumulative=state.ReturnsFor(sale.OperationId).Sum(r=>r.Amount)+returned.Amount;
        var allReturned=sale.Pricing.Lines.All(l=>state.Returned(sale.OperationId,l.Key)+returned.Lines.Where(x=>x.LineKey==l.Key).Sum(x=>x.Quantity)>=l.Quantity);
        var target=allReturned?purchase.Points:sale.Pricing.Total==0?0:(long)decimal.Floor(purchase.Points*cumulative/sale.Pricing.Total);
        var already=-state.Customers.LoyaltyHistory.Where(l=>l.CustomerId==id&&l.Operation=="Return adjustment"&&l.SaleOperationId==sale.OperationId).Sum(l=>l.Change);
        var balance=CustomerStore.CustomerBalance(state.Customers,id,DateTime.Now);var reverse=Math.Min(Math.Max(0,target-already),Math.Max(0,balance));if(reverse==0)return;
        var ledger=new LoyaltyTransaction(Guid.NewGuid(),id,DateTime.Now,returned.Reference,"Return adjustment",-reverse,balance-reverse,sale.OperationId) { Operator = LocalPosStore.CurrentOperator, Reason = "Return " + returned.Reference };
        d.Set("customers",state.Customers with{LoyaltyHistory=[..state.Customers.LoyaltyHistory,ledger]});
    }
    internal static RefundPayment SettlePending(Guid returnId,Guid operation,string reference,bool externallyConfirmed,SalesAccess access)
    {
        OperationAccess.Require(Permission.Refund); OperationAccess.RequireActor(access.Operator);
        var payment=LocalPosStore.Update(d=>
        {
            var state=From(d);var data=state.Management;var returned=data.Returns.SingleOrDefault(r=>r.Id==returnId)??throw new InvalidOperationException("Return not found.");
            if(!access.MayReturn(returned.BranchId))throw new InvalidOperationException("An authorized manager/branch session is required.");
            var existing=data.Payments.FirstOrDefault(p=>p.ReturnId==returnId);
            if(existing!=null){if(existing.OperationId==operation&&existing.Reference==reference.Trim()&&existing.Operator==access.Operator)return existing;throw new InvalidOperationException("This return was already refunded.");}
            if(operation==Guid.Empty||state.Receipts.Any(s=>s.OperationId==operation)||data.Payments.Any(p=>p.OperationId==operation)||data.Returns.Any(r=>r.OperationId==operation))throw new InvalidOperationException("Use a new refund operation identifier.");
            if(returned.Handling!=RefundHandling.Pending||!externallyConfirmed||string.IsNullOrWhiteSpace(reference)||reference.Length>100||returned.Amount<=0)throw new InvalidOperationException("Confirm the externally completed refund and enter a reference.");
            var paid=new RefundPayment(Guid.NewGuid(),returnId,TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,PromotionStore.Zone(d.Get("promotions",PromotionStore.Empty))),returned.RefundMethod,returned.Amount,reference.Trim(),access.Operator,returned.BranchId,operation){Allocations=returned.Allocations};
            Xpos.Application.Finance.DrawerService.RecordCash(d,operation,"Cash Refund",paid.CashAmount(),"Cash refund "+returned.Reference);
            d.Set("sales-management",data with{Payments=[..data.Payments,paid],Revision=checked(data.Revision+1)});return paid;
        });Changed?.Invoke();return payment;
    }
}
