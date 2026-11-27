using Xpos.Application.Security;
using System.IO;
using System.Text.Json;

namespace Xpos.UI.Models;

public sealed partial class CustomerStore
{
    // Legacy earnings come from purchases. Earned rows provide metadata, not a second credit.
    private sealed record PointEvent(DateTime At, long Change, DateTime? Expiry, int Order);
    private sealed class PointLot(long remaining, DateTime? expiry)
    { public long Remaining = remaining; public DateTime? Expiry = expiry; }
    public static long CustomerBalance(CustomerData data, Guid customerId) => CustomerBalance(data, customerId, DateTime.Now);
    public static long CustomerBalance(CustomerData data, Guid customerId, DateTime at) => CalculatePoints(data, customerId, at).Balance;
    public static long ExpiredPoints(CustomerData data, Guid customerId) => CalculatePoints(data, customerId, DateTime.Now).Expired;
    private static (long Balance, long Expired) CalculatePoints(CustomerData data, Guid id, DateTime at)
    {
        var ledger = data.LoyaltyHistory.Where(l=>l.CustomerId==id).ToArray();
        var events = data.Purchases.Where(p=>p.CustomerId==id && !p.Receipt.StartsWith("DEMO-", StringComparison.OrdinalIgnoreCase))
            .Select(p=>new PointEvent(p.At, p.Points, ledger.FirstOrDefault(l=>l.Operation=="Earned" && l.Reference==p.Receipt)?.ExpiresAt, 0))
            .Concat(ledger.Where(l=>l.Operation!="Earned" && !l.Reference.StartsWith("DEMO-", StringComparison.OrdinalIgnoreCase))
                .Select((l,i)=>new PointEvent(l.At,l.Change,l.ExpiresAt,i+1)))
            .Where(e=>e.At<=at).OrderBy(e=>e.At).ThenBy(e=>e.Order);
        var lots = new List<PointLot>(); long expired=0, debt=0;
        void Expire(DateTime when)
        {
            foreach(var lot in lots.Where(l=>l.Expiry.HasValue && l.Expiry.Value<=when && l.Remaining>0))
            { expired=checked(expired+lot.Remaining); lot.Remaining=0; }
        }
        foreach(var e in events)
        {
            Expire(e.At);
            if(e.Change>0)
            {
                var repay=Math.Min(debt,e.Change); debt-=repay;
                lots.Add(new(e.Change-repay,e.Expiry));
            }
            else if(e.Change<0)
            {
                var need=checked(-e.Change);
                foreach(var lot in lots)
                { var take=Math.Min(need,lot.Remaining);lot.Remaining-=take;need-=take;if(need==0)break; }
                debt=checked(debt+need);
            }
        }
        Expire(at);
        return (checked(lots.Sum(l=>l.Remaining)-debt),expired);
    }

    public static CustomerGroup[] Groups(CustomerData data) => data.Customers.Where(c=>c.Active)
        .SelectMany(c=>c.Groups.Select(g=>(Name:g,Id:c.Id)))
        .GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).OrderBy(g=>g.Key,StringComparer.OrdinalIgnoreCase)
        .Select(g=>new CustomerGroup(g.Key,g.Select(x=>x.Id).Distinct().ToArray())).ToArray();

    // A redemption here records a non-cash reward handed over outside the sale, not a bill discount.
    public void AdjustPoints(Guid id, long change, string reason, Guid operation, bool reward = false)
    {
        OperationAccess.Require(Permission.Customers);
        if(operation==Guid.Empty || change==0 || change < -1_000_000 || change>1_000_000 || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length>250 || (reward && change>=0))
            throw new InvalidOperationException("Enter a valid point amount, reason and operation identifier.");
        var kind=reward ? "Redeemed" : "Manual adjustment";
        Change(current=>
        {
            var prior=current.LoyaltyHistory.FirstOrDefault(l=>l.Id==operation);
            if(prior!=null)
            {
                if(prior.CustomerId!=id || prior.Change!=change || prior.Operation!=kind || prior.Reason!=reason.Trim() || prior.Operator!=LocalPosStore.CurrentOperator)
                    throw new InvalidOperationException("This loyalty operation identifier is already used.");
                return current;
            }
            if(!current.LoyaltyEnabled || !current.Customers.Any(c=>c.Id==id&&c.Active)) throw new InvalidOperationException("Loyalty and an active customer are required.");
            var at=DateTime.Now; var balance=CustomerBalance(current,id,at);
            var next=checked(balance+change);
            if(next<0)throw new InvalidOperationException("Insufficient available loyalty points.");
            var row=new LoyaltyTransaction(operation,id,at,"LOY-"+operation.ToString("N"),kind,change,next,Guid.Empty)
            { Operator=LocalPosStore.CurrentOperator,Reason=reason.Trim(),ExpiresAt=change>0&&current.PointsExpiryDays>0?at.AddDays(current.PointsExpiryDays):null };
            return current with{LoyaltyHistory=[..current.LoyaltyHistory,row]};
        });
    }

    // Draft only; provider sending and edition activation are intentionally not enabled here.
    internal PreparedCustomerMessage PrepareMessage(Guid id, string channel, string template)
    {
        OperationAccess.Require(Permission.Messaging);
        if(channel is not ("WhatsApp" or "SMS") || string.IsNullOrWhiteSpace(template) || template.Length>500)
            throw new InvalidOperationException("Enter a message of up to 500 characters and a valid channel.");
        PreparedCustomerMessage? prepared=null;
        Change(current=>
        {
            var person=current.Customers.FirstOrDefault(c=>c.Id==id && c.Active && c.AllowMessages) ?? throw new InvalidOperationException("Customer is inactive or has not opted in.");
            string phone;
            try { phone=CustomerRules.NormalizePhone(person.Phone); } catch(ArgumentException) { throw new InvalidOperationException("Customer phone is invalid."); }
            if(phone.Length==0)throw new InvalidOperationException("Customer phone is required.");
            var content=System.Text.RegularExpressions.Regex.Replace(template.Trim(), @"\{\{(name|points)\}\}", m=>m.Groups[1].Value=="name"?person.Name:CustomerBalance(current,id).ToString("N0"));
            if(content.Length>1000)throw new InvalidOperationException("Personalized message exceeds 1,000 characters.");
            prepared=new(phone,content);
            return current with{MessageDrafts=[..current.MessageDrafts,new CustomerMessageDraft(DateTime.Now,channel,person.Name){CustomerId=id,Operator=LocalPosStore.CurrentOperator}]};
        });
        return prepared!;
    }

    public void SetCustomerActive(Guid id, bool active) => Change(current =>
    {
        OperationAccess.Require(Permission.Customers);
        if (!current.Customers.Any(p => p.Id == id)) throw new InvalidOperationException("This customer no longer exists.");
        return current with { Customers = current.Customers.Select(p => p.Id == id ? p with { Active = active } : p).ToArray() };
    });

    public void DeleteCustomer(Guid id)
    {
        OperationAccess.Require(Permission.Customers);
        EnsureLoaded();
        data=LocalPosStore.Update(doc=>
        {
        var current=doc.Get("customers",()=>data);
        var offers=doc.Get("promotions",()=>new PromotionCatalog([],TimeZoneInfo.Local.Id));
        if(offers.Offers.Any(o=>PromotionRules.For(o).Customers.Contains(id)||PromotionRules.For(o).Groups.Any(g=>g.Members.Contains(id))) ||
            doc.Get("promotion-identities",()=>Array.Empty<PromotionIdentity>()).Any(i=>i.CustomerId==id) ||
            doc.Get("promotion-redemptions",()=>Array.Empty<PromotionRedemption>()).Any(r=>r.CustomerId==id) || current.MessageDrafts.Any(m=>m.CustomerId==id) || doc.Get("held-bills-v1",()=>Array.Empty<Xpos.Application.Checkout.HeldCart>()).Any(b=>b.CustomerId==id) || doc.Get("receipts",()=>Array.Empty<CompletedReceipt>()).Any(b=>b.CustomerId==id))
            throw new InvalidOperationException("Customer is referenced by offers, receipts, held bills or messaging history. Deactivate instead.");
        if (current.Purchases.Any(p => p.CustomerId == id) || current.LoyaltyHistory.Any(p => p.CustomerId == id))
            throw new InvalidOperationException("This customer has purchase or loyalty history. Deactivate the account to preserve those records.");
        if (!current.Customers.Any(p => p.Id == id)) throw new InvalidOperationException("This customer no longer exists.");
        var updated=current with { Customers = current.Customers.Where(p => p.Id != id).ToArray() };
        doc.Set("customers",updated);return updated;
        });
        failed=false;NotifyChanged();
    }
}
