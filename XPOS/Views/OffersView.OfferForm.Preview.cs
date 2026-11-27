using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private void UpdatePreview()
        {
            if(!ready)return;previewBody.Children.Clear();previewBody.Children.Add(previewSummary);
            try
            {
                var offer=Capture();
                if(offer==null||currentErrors.Count>0){previewSummary.Text="Your offer preview will appear here.";Help(previewBody,"Enter the offer details and choose eligible items to see an example.");return;}
                var rule=PromotionRules.For(offer);var example=SampleCart(offer);
                var now=DateTimeOffset.UtcNow;var at=now>=offer.Starts&&now<offer.Ends?now:offer.Starts;
                var customer=customers.Customers.FirstOrDefault(c=>c.Active && (rule.Customers.Length==0||rule.Customers.Contains(c.Id)) && (rule.Groups.Length==0||rule.Groups.Any(g=>g.Members.Contains(c.Id))) &&
                    (rule.Scope==OfferScope.Customer||rule.Customers.Length>0||rule.Groups.Length>0||rule.LoyaltyMember||rule.FirstPurchase||rule.Birthday||rule.Reward==RewardKind.BonusPoints));
                var context=new PromotionContext{CustomerId=customer?.Id,Payment=rule.PaymentMethods.FirstOrDefault()??"Cash",Coupons=rule.Coupons.Take(1).Select(c=>c.Code).ToArray(),
                    LoyaltyMember=customer!=null&&customers.LoyaltyEnabled,FirstPurchase=customer!=null&&!customers.Purchases.Any(p=>p.CustomerId==customer.Id&&!p.Receipt.StartsWith("DEMO-",StringComparison.OrdinalIgnoreCase)),Birthday=identities.FirstOrDefault(i=>i.CustomerId==customer?.Id)?.Birthday,Redemptions=usage};
                var quote=PricingEngine.Quote(example,0,productCatalog,new([offer],host.catalog.TimeZoneId),at,context);
                previewSummary.Text=$"{offer.Status(now)} · "+OfferSummary(offer);
                if(rule.Scope==OfferScope.Quantity)Help(previewBody,$"Buy {(rule.StrictThreshold?"more than":"at least")} {rule.MinimumQuantity:0.###} units to receive the configured discount.");
                if(rule.Scope==OfferScope.Bundle)Help(previewBody,$"Purchase the required bundle products together. {OfferSummary(offer)}");
                if(example.Length==0){Help(previewBody,"Choose eligible active products to calculate an example. No prices are invented.");return;}
                Help(previewBody,$"Illustration at {host.Local(at):dd MMM yyyy, HH:mm} · {context.Payment} · {(customer?.Name??"walk-in customer")}. Current stock availability is not a promise of stock at the offer date.");
                var hasApplied=quote.Applied.Length>0;
                if(!hasApplied){Help(previewBody,"This example does not satisfy all configured conditions. No promotional price is shown.");foreach(var notice in quote.Notices)Help(previewBody,notice);return;}
                foreach(var line in quote.Lines.Take(1))
                {
                    Help(previewBody,$"{line.Name}"+(line.Quantity==1?"":$" · {line.Quantity:0.###} {line.Unit}"));
                    var originalPrice=Text($"Original Price: LKR {line.OriginalUnitPrice*line.Quantity:N2}",12,color:Muted);originalPrice.TextDecorations=TextDecorations.Strikethrough;previewBody.Children.Add(originalPrice);
                    Help(previewBody,$"Discount: {(rule.Reward==RewardKind.Percentage?$"{offer.Value:0.##}% — ":"")}LKR {line.DiscountAmount:N2}");
                    var final=Text($"Offer Price: LKR {line.FinalLineTotal:N2}",15,true,Green);previewBody.Children.Add(final);
                }
                if(quote.Lines.Length>1)
                {
                    var extra=new StackPanel();foreach(var line in quote.Lines.Skip(1))Help(extra,$"{line.Name}: original LKR {line.OriginalUnitPrice*line.Quantity:N2} · saved LKR {line.DiscountAmount:N2} · final LKR {line.FinalLineTotal:N2}");
                    previewBody.Children.Add(new Expander{Header=$"View {quote.Lines.Length-1} more example products",Content=extra});
                }
                if(quote.BonusPoints>0)Help(previewBody,$"Bonus points: {quote.BonusPoints}");
                if(quote.Lines.Length>1)Help(previewBody,$"Example total: LKR {quote.Total:N2} · Saved LKR {quote.Discount:N2}");
                var conflicts=host.catalog.Offers.Where(o=>o.Id!=offer.Id&&o.Enabled&&offer.Enabled&&o.Starts<offer.Ends&&offer.Starts<o.Ends&&
                    (o.ProductIds.Length==0||offer.ProductIds.Length==0||o.ProductIds.Intersect(offer.ProductIds).Any())).ToArray();
                if(conflicts.Length>0)Help(previewBody,"Other offers may compete: "+string.Join(", ",conflicts.Take(3).Select(o=>o.Name))+". Checkout selects the best exclusive monetary benefit, then applies stackable rules by priority. Bundle reward units cannot be reused.");
                if(!isAdvanced&&HasAdvancedSettings())modeNotice.Text="Advanced settings are retained and still apply. Choose Advanced Offer to review them.";
            }
            catch(Exception){previewSummary.Text="Preview not available for this example.";Help(previewBody,"Review the offer settings to calculate an example.");}
        }
        private PricingInput[] SampleCart(Promotion offer)
        {
            var rule=PromotionRules.For(offer);var quantities=new Dictionary<Guid,decimal>();
            void Add(Guid id,decimal qty){if(productCatalog.Products.Any(p=>p.Id==id&&p.Active))quantities[id]=quantities.GetValueOrDefault(id)+qty;}
            if(rule.Scope==OfferScope.Bundle)
            {foreach(var part in rule.Bundle.Where(p=>!p.Optional)){var id=part.Products.FirstOrDefault(id=>productCatalog.Products.Any(p=>p.Id==id&&p.Active));if(id!=Guid.Empty)Add(id,part.Quantity);}}
            else if(rule.Scope==OfferScope.BuyGet)
            {var buy=offer.ProductIds.FirstOrDefault();var get=(rule.RewardProducts.Length==0?offer.ProductIds:rule.RewardProducts).FirstOrDefault();Add(buy,rule.BuyQuantity);Add(get,rule.RewardQuantity);}
            else
            {
                var eligible=productCatalog.Products.Where(p=>p.Active&&(offer.ProductIds.Length==0||offer.ProductIds.Contains(p.Id))&&(rule.Categories.Length==0||rule.Categories.Contains(p.Category,StringComparer.OrdinalIgnoreCase))).Take(4).ToArray();
                foreach(var p in eligible)
                {
                    decimal qty=Math.Max(1,rule.MinimumQuantity+(rule.StrictThreshold&&rule.MinimumQuantity>0?1:0));
                    if(rule.MinimumWeightKg>0){var kg=rule.MinimumWeightKg+(rule.StrictThreshold?.001m:0);qty=p.Unit.Equals("g",StringComparison.OrdinalIgnoreCase)?kg*1000:p.Unit.Equals("kg",StringComparison.OrdinalIgnoreCase)?kg:qty;}
                    if(rule.MinimumVolumeL>0){var litres=rule.MinimumVolumeL+(rule.StrictThreshold?.001m:0);qty=p.Unit.Equals("ml",StringComparison.OrdinalIgnoreCase)?litres*1000:p.Unit.Equals("l",StringComparison.OrdinalIgnoreCase)?litres:qty;}
                    if(rule.MinimumSpend>0&&p.Price>0)qty=Math.Max(qty,QuantityRules.Fractional(p.Unit)?decimal.Ceiling(rule.MinimumSpend/p.Price*1000)/1000:decimal.Ceiling(rule.MinimumSpend/p.Price));
                    Add(p.Id,qty);
                }
            }
            return quantities.Select((q,index)=>{var p=productCatalog.Products.Single(p=>p.Id==q.Key);return new PricingInput(index,p.Id,p.Barcode,p.Name,p.Category,q.Value,p.Price);}).ToArray();
        }
    }
}
