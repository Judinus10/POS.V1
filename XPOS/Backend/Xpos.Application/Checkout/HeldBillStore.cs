using Xpos.Application.Security;
using Xpos.Application.Settings;
using Xpos.UI.Models;
namespace Xpos.Application.Checkout;

public sealed record HeldLine(int Key, Guid? ProductId, string Barcode, string Name, string Category, decimal Price, decimal Quantity);
public sealed record HeldCart(Guid Id, Guid OperationId, string Operator, DateTimeOffset HeldAt, HeldLine[] Lines, Dictionary<int,decimal> Discounts, decimal BillDiscount, Guid? CustomerId, string[] Coupons, decimal Total, long Version=1);

public static class HeldBillStore
{
    private const string Section="held-bills-v1";
    private static HeldCart[] From(PosDocument doc)=>doc.Get(Section,()=>Array.Empty<HeldCart>());
    public static HeldCart[] Read(string actor)
    {
        OperationAccess.Require(Permission.Checkout); OperationAccess.RequireActor(actor);
        return LocalPosStore.ReadDocument(d=>From(d).Where(b=>b.Operator==actor).OrderByDescending(b=>b.HeldAt).ToArray());
    }
    public static HeldCart Save(HeldCart cart,long? expectedVersion=null)
    {
        OperationAccess.Require(Permission.Checkout); OperationAccess.RequireActor(cart.Operator);
        if(cart.Id==Guid.Empty||cart.OperationId==Guid.Empty||cart.Lines.Length==0||cart.Lines.Length>500||cart.Lines.Select(l=>l.Key).Distinct().Count()!=cart.Lines.Length||cart.Lines.Any(l=>l.Quantity<=0||l.Price<0)) throw new InvalidOperationException("Invalid held bill.");
        return LocalPosStore.Update(d=> {
            if(!SettingsService.From(d).Enabled("hold_bill",true)) throw new InvalidOperationException("Hold Bill is disabled.");
            if(d.Get("receipts",()=>Array.Empty<CompletedReceipt>()).Any(r=>r.OperationId==cart.OperationId)) throw new InvalidOperationException("This bill was already completed.");
            var all=From(d); var old=all.FirstOrDefault(b=>b.Id==cart.Id);
            if(old!=null&&(old.Operator!=cart.Operator||old.OperationId!=cart.OperationId||old.Version!=expectedVersion)||old==null&&expectedVersion.HasValue) throw new InvalidOperationException("This held bill changed. Reopen Checkout.");
            if(all.Any(b=>b.Id!=cart.Id&&b.OperationId==cart.OperationId)) throw new InvalidOperationException("This operation is already held.");
            var saved=cart with { Version=checked((old?.Version??0)+1) };
            d.Set(Section,all.Where(b=>b.Id!=cart.Id).Append(saved).ToArray()); return saved;
        });
    }
    public static void Discard(Guid id,long version,string actor)
    {
        OperationAccess.Require(Permission.Checkout); OperationAccess.RequireActor(actor);
        LocalPosStore.Update(d=>{var all=From(d); var bill=all.FirstOrDefault(b=>b.Id==id); if(bill==null||bill.Operator!=actor||bill.Version!=version) throw new InvalidOperationException("Held bill changed or is unavailable."); d.Set(Section,all.Where(b=>b.Id!=id).ToArray());return true;});
    }
    internal static void Consume(PosDocument d,Guid operation,Guid? id,long? version,string actor)
    {
        var all=From(d); var bill=all.FirstOrDefault(b=>b.OperationId==operation);
        if(bill==null && !id.HasValue)return;
        if(bill==null||bill.Id!=id||bill.Version!=version||bill.Operator!=actor)throw new InvalidOperationException("Held bill changed or is unavailable.");
        d.Set(Section,all.Where(b=>b.Id!=bill.Id).ToArray());
    }
}
