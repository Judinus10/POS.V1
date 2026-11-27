using System.Text.Json;

namespace Xpos.UI.Models;

public static class PricingEngine
{
    public static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static SaleQuote Quote(PricingInput[] inputs, decimal billDiscount, ProductCatalog products,
        PromotionCatalog promotions, DateTimeOffset now) => Quote(inputs, billDiscount, products, promotions, now, new());
    public static SaleQuote Quote(PricingInput[] inputs, decimal billDiscount, ProductCatalog products,
        PromotionCatalog promotions, DateTimeOffset now, PromotionContext context)
    {
        if (billDiscount < 0 || inputs.Any(p => p.Quantity <= 0 || p.OriginalPrice < 0 || p.ManualDiscount < 0) || inputs.Select(p => p.Key).Distinct().Count() != inputs.Length)
            throw new InvalidOperationException("Invalid bill quantities or discounts.");
        var catalog = products.Products.ToDictionary(p => p.Id);
        var lines = inputs.Select(i =>
        {
            ProductRecord? p = null;
            if (i.ProductId is Guid id && (!catalog.TryGetValue(id, out p) || !p.Active)) throw new InvalidOperationException("A product is no longer available.");
            if (!QuantityRules.Valid(i.Quantity, p?.Unit ?? "Piece")) throw new InvalidOperationException("Invalid quantity for " + i.Name);
            var price = Money(p?.Price ?? i.OriginalPrice); var gross = Money(price * i.Quantity);
            var net = i.ManualOverride ? Math.Max(0, gross - Money(i.ManualDiscount)) : gross;
            return new PricedLine(i.Key, i.ProductId, i.Barcode, p?.Name ?? i.Name, p?.Category ?? i.Category, i.Quantity,
                price, null, null, null, 0, Money(net / i.Quantity), gross - net, net, i.ManualOverride) { Unit = p?.Unit ?? "Piece" };
        }).ToArray();
        var basis = lines.ToDictionary(l => l.Key, l => l.FinalLineTotal);
        var available = lines.Where(l => !l.ManualOverride).ToDictionary(l => l.Key, l => l.Quantity);
        var notices = new List<string>(); var candidates = new List<Candidate>();
        foreach (var offer in promotions.Offers.OrderBy(o => o.Id))
        {
            var rule = PromotionRules.For(offer);
            if (!Eligible(offer, rule, context, promotions.TimeZoneId, now)) continue;
            if (rule.Bank.Length > 0 && !string.Equals(rule.Bank, context.VerifiedBank, StringComparison.OrdinalIgnoreCase)) { notices.Add(offer.Name + ": requires verified bank payment integration."); continue; }
            var generated = Build(offer, rule, lines, catalog, context);
            candidates.AddRange(generated.Where(c => c.Amount > 0 || c.Points > 0));
        }
        var exclusive = candidates.Where(c => !c.Rule.Stackable).ToArray();
        var chosen = Choose(exclusive, available);
        var applied = new List<AppliedPromotion>();
        // Explicit stacking may combine monetary discounts, but the same physical
        // units must not satisfy multiple bundle / buy-get reward cycles.
        var bundleCapacity = new Dictionary<int, decimal>(available);
        var bundleNet = available.Keys.ToDictionary(key => key, key => basis[key]);
        static bool IsBundle(Candidate c) => c.Rule.Scope is OfferScope.Bundle or OfferScope.BuyGet;
        void ReserveBundle(Candidate c)
        {
            if (!IsBundle(c)) return;
            foreach (var pair in c.Reserved)
            {
                var before = bundleCapacity[pair.Key];
                var consumed = Money(bundleNet[pair.Key] * pair.Value / before);
                bundleCapacity[pair.Key] -= pair.Value;
                bundleNet[pair.Key] = Math.Clamp(bundleNet[pair.Key] - consumed, 0, basis[pair.Key]);
            }
        }
        void Apply(Candidate c)
        {
            var weights = c.Weights.ToDictionary(p => p.Key, p => Math.Min(basis[p.Key], p.Value));
            var amount = Math.Min(c.Amount, weights.Values.Sum());
            var allocation = Allocate(Money(amount), weights);
            foreach (var a in allocation)
            {
                var previous = basis[a.LineKey];
                basis[a.LineKey] -= a.Amount;
                // Ordinary stackable discounts reduce the unreserved pool pro rata.
                // Bundle rewards instead affect only the quantities reserved below.
                if (!IsBundle(c) && bundleNet.ContainsKey(a.LineKey) && previous > 0)
                    bundleNet[a.LineKey] = Math.Min(basis[a.LineKey], Money(bundleNet[a.LineKey] * basis[a.LineKey] / previous));
            }
            if (amount > 0 || c.Points > 0) applied.Add(new(c.Offer.Id, c.Offer.Name,
                $"{c.Rule.Scope} · {(c.Rule.Stackable ? "explicit stacking" : "best eligible exclusive benefit")} · priority {c.Rule.Priority}", c.Uses,
                c.Coupon, amount, c.Points, allocation) { Definition = c.Offer });
        }
        foreach (var c in chosen.OrderByDescending(c => c.Rule.Priority).ThenBy(c => c.Offer.Id))
        {
            Apply(c); ReserveBundle(c);
        }
        foreach (var group in candidates.Where(c => c.Rule.Stackable).GroupBy(c => c.Offer.Id).OrderByDescending(g => g.First().Rule.Priority).ThenBy(g => g.Key))
        {
            // Rebuild against the remaining payable amounts so stacking percentages cannot over-discount.
            var sample = group.First();
            var netLines = lines.Select(l => l with { FinalLineTotal = basis[l.Key] }).ToArray();
            if (IsBundle(sample))
            {
                netLines = netLines.Where(l => bundleCapacity.GetValueOrDefault(l.Key) > 0)
                    .Select(l => l with { Quantity = bundleCapacity[l.Key],
                        FinalLineTotal = bundleNet[l.Key] }).ToArray();
            }
            var c = Build(sample.Offer, sample.Rule, netLines, catalog, context)
                .Where(c => c.Amount > 0 || c.Points > 0).OrderByDescending(c => c.Amount).ThenByDescending(c => c.Uses).FirstOrDefault();
            if (c != null) { Apply(c); ReserveBundle(c); }
        }
        foreach (var code in context.Coupons.Select(NormalizeCoupon).Distinct())
            if (!applied.Any(a => a.Coupon == code)) notices.Add($"Coupon {code}: invalid, expired, exhausted, conflicting or conditions not met.");
        var updated = lines.Select(l =>
        {
            var matches = applied.Where(a => a.Allocations.Any(d => d.LineKey == l.Key && d.Amount > 0)).ToArray();
            var net = basis[l.Key];
            return l with { OfferId = matches.FirstOrDefault()?.OfferId, OfferName = string.Join(" + ", matches.Select(a => a.Name)),
                FinalLineTotal = net, FinalUnitPrice = Money(net / l.Quantity), DiscountAmount = Money(l.OriginalUnitPrice * l.Quantity) - net };
        }).ToArray();
        var afterItems = basis.Values.Sum(); var bill = Math.Min(afterItems, Money(billDiscount));
        var billAlloc = Allocate(bill, basis);
        foreach (var a in billAlloc) basis[a.LineKey] -= a.Amount;
        return new(inputs, billDiscount, updated, lines.Sum(l => Money(l.Quantity * l.OriginalUnitPrice)),
            updated.Sum(l => l.DiscountAmount), bill, Money(basis.Values.Sum()))
        { EngineVersion = 2, Context = context with { Redemptions = [], VerifiedBank = null }, Applied = applied.ToArray(),
            Payable = basis.OrderBy(p => p.Key).Select(p => new DiscountAllocation(p.Key, p.Value)).ToArray(), Notices = notices.ToArray() };
    }
    public static string NormalizeCoupon(string value) => value.Trim().ToUpperInvariant();
    private static bool Eligible(Promotion o, PromotionRules r, PromotionContext c, string zoneId, DateTimeOffset now)
    {
        if (o.Status(now) != "Active") return false;
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zoneId));
        var day = local.DayOfWeek; var time = local.TimeOfDay;
        if (r.DailyStart is TimeSpan start && r.DailyEnd is TimeSpan end)
        {
            // Overnight windows belong to the weekday on which they started.
            if (start > end && time < end) day = local.AddDays(-1).DayOfWeek;
            if (!(start < end ? time >= start && time < end : time >= start || time < end)) return false;
        }
        if (r.Weekdays.Length > 0 && !r.Weekdays.Contains(day)) return false;
        // Mixed tenders are not proof that the entire bill was paid by any
        // individual method. Only a specifically configured Mixed rule can match.
        if (r.PaymentMethods.Length > 0 && !r.PaymentMethods.Contains(c.Payment, StringComparer.OrdinalIgnoreCase)) return false;
        if (r.Scope == OfferScope.Customer && !c.CustomerId.HasValue) return false;
        if (r.Scope == OfferScope.Quantity && r.MinimumQuantity <= 0 && r.Tiers.Length == 0) return false;
        if (r.Customers.Length > 0 && (c.CustomerId == null || !r.Customers.Contains(c.CustomerId.Value))) return false;
        if (r.Groups.Length > 0 && (c.CustomerId == null || !r.Groups.Any(g => g.Members.Contains(c.CustomerId.Value)))) return false;
        if (r.Reward == RewardKind.BonusPoints && (!c.LoyaltyMember || !c.CustomerId.HasValue)) return false;
        if (r.LoyaltyMember && !c.LoyaltyMember || r.FirstPurchase && !c.FirstPurchase) return false;
        if (r.Birthday && (c.Birthday == null || c.Birthday.Value.Month != local.Month || c.Birthday.Value.Day != local.Day)) return false;
        var history = c.Redemptions.Where(x => x.OfferId == o.Id).ToArray();
        if (r.TotalLimit > 0 && history.Sum(x => x.Uses) >= r.TotalLimit) return false;
        if (r.CustomerLimit > 0 && (c.CustomerId == null || history.Where(x => x.CustomerId == c.CustomerId).Sum(x => x.Uses) >= r.CustomerLimit)) return false;
        return true;
    }
    private sealed record Candidate(Promotion Offer, PromotionRules Rule, Dictionary<int, decimal> Reserved,
        Dictionary<int, decimal> Weights, decimal Amount, int Points, int Uses, string? Coupon);
    private static IEnumerable<Candidate> Build(Promotion o, PromotionRules r, PricedLine[] lines,
        Dictionary<Guid, ProductRecord> products, PromotionContext context)
    {
        var eligible = lines.Where(l => !l.ManualOverride && l.ProductId.HasValue && products.ContainsKey(l.ProductId.Value))
            .Where(l => o.ProductIds.Length == 0 || o.ProductIds.Contains(l.ProductId!.Value))
            .Where(l => r.Categories.Length == 0 || r.Categories.Contains(l.Category, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (eligible.Length == 0) yield break;
        var quantity = eligible.Sum(l => l.Quantity); var spend = eligible.Sum(l => l.FinalLineTotal);
        var weight = eligible.Sum(l => QuantityRules.Weight(l.Quantity, products[l.ProductId!.Value].Unit));
        var volume = eligible.Sum(l => QuantityRules.Volume(l.Quantity, products[l.ProductId!.Value].Unit));
        bool Meets(decimal actual, decimal min) => min <= 0 || (r.StrictThreshold ? actual > min : actual >= min);
        if (!Meets(quantity, r.MinimumQuantity) || !Meets(weight, r.MinimumWeightKg) || !Meets(volume, r.MinimumVolumeL) || !Meets(spend, r.MinimumSpend)) yield break;
        string? coupon = null;
        if (r.Scope == OfferScope.Coupon || r.Coupons.Length > 0)
        {
            var match = r.Coupons.FirstOrDefault(c => context.Coupons.Select(NormalizeCoupon).Contains(NormalizeCoupon(c.Code)) &&
                (c.TotalLimit == 0 || context.Redemptions.Where(h => h.OfferId == o.Id && h.Coupon == NormalizeCoupon(c.Code)).Sum(h => h.Uses) < c.TotalLimit) &&
                (c.PerCustomerLimit == 0 || context.CustomerId.HasValue && context.Redemptions.Where(h => h.OfferId == o.Id && h.Coupon == NormalizeCoupon(c.Code) && h.CustomerId == context.CustomerId).Sum(h => h.Uses) < c.PerCustomerLimit));
            if (match == null) yield break; coupon = NormalizeCoupon(match.Code);
        }
        var value = o.Value;
        if (r.Tiers.Length > 0)
        {
            var measure = r.TierBasis switch { ThresholdBasis.Spend => spend, ThresholdBasis.WeightKg => weight, ThresholdBasis.VolumeL => volume, _ => quantity };
            var tier = r.Tiers.Where(t => Meets(measure, t.Threshold)).OrderByDescending(t => t.Threshold).FirstOrDefault();
            if (tier == null) yield break; value = tier.Value;
        }
        // Legacy persisted tiers may predate the current editor validation.
        if (r.Reward == RewardKind.BonusPoints && (value <= 0 || value > 1000000 || decimal.Truncate(value) != value)) yield break;
        var reserved = eligible.ToDictionary(l => l.Key, l => l.Quantity);
        var weights = eligible.ToDictionary(l => l.Key, l => l.FinalLineTotal);
        var maxUses = r.TransactionLimit;
        var history = context.Redemptions.Where(h => h.OfferId == o.Id).ToArray();
        if (r.TotalLimit > 0) maxUses = Math.Min(maxUses, r.TotalLimit - history.Sum(h => h.Uses));
        if (r.CustomerLimit > 0) maxUses = Math.Min(maxUses, r.CustomerLimit - history.Where(h => h.CustomerId == context.CustomerId).Sum(h => h.Uses));
        if (coupon != null)
        {
            var definition = r.Coupons.Single(c => NormalizeCoupon(c.Code) == coupon);
            if (definition.TotalLimit > 0) maxUses = Math.Min(maxUses, definition.TotalLimit - history.Where(h => h.Coupon == coupon).Sum(h => h.Uses));
            if (definition.PerCustomerLimit > 0) maxUses = Math.Min(maxUses, definition.PerCustomerLimit - history.Where(h => h.Coupon == coupon && h.CustomerId == context.CustomerId).Sum(h => h.Uses));
        }
        if (maxUses <= 0) yield break;
        if (r.Scope is OfferScope.Bundle or OfferScope.BuyGet)
        {
            // Category restrictions apply to reward products as well as buy targets.
            var bundleLines = lines.Where(l => r.Categories.Length == 0 || r.Categories.Contains(l.Category, StringComparer.OrdinalIgnoreCase)).ToArray();
            for (var uses = 1; uses <= maxUses; uses++)
            {
                var demands = r.Scope == OfferScope.Bundle
                    ? r.Bundle.Where(p => !p.Optional).Select(p => new BundleAllocator.Demand(p.Products, p.Quantity * uses, true)).ToList()
                    : new List<BundleAllocator.Demand> { new(r.RewardProducts.Length == 0 ? o.ProductIds : r.RewardProducts, r.RewardQuantity * uses, true), new(o.ProductIds, r.BuyQuantity * uses, false) };
                var allocation = BundleAllocator.Allocate(bundleLines, demands.ToArray(), r.Scope == OfferScope.BuyGet);
                if (allocation == null) break;
                if (r.Scope == OfferScope.Bundle)
                    foreach (var part in r.Bundle.Where(p => p.Optional))
                    {
                        var withOptional = BundleAllocator.Allocate(bundleLines, [.. demands, new(part.Products, part.Quantity * uses, true)], false);
                        if (withOptional != null) { demands.Add(new(part.Products, part.Quantity * uses, true)); allocation = withOptional; }
                    }
                reserved = allocation.Reserved; weights = allocation.Weights;
                var amount = Reward(r.Reward, value, weights.Values.Sum(), r.Scope == OfferScope.BuyGet ? uses * r.RewardQuantity : uses, false);
                if (r.MaximumDiscount > 0) amount = Math.Min(amount, r.MaximumDiscount);
                yield return new(o, r, reserved, weights, Money(amount), r.Reward == RewardKind.BonusPoints ? checked((int)value * uses) : 0, uses, coupon);
            }
            yield break;
        }
        var perUnit = r.Scope is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume;
        decimal discount;
        if (o.Rules == null) discount = eligible.Sum(l => Math.Max(0, l.FinalLineTotal - Money(o.UnitPrice(l.OriginalUnitPrice) * l.Quantity)));
        else if (perUnit && r.Reward == RewardKind.FixedPrice) discount = eligible.Sum(l => Math.Max(0, l.FinalLineTotal - Money(value * l.Quantity)));
        else discount = Reward(r.Reward, value, spend, perUnit ? quantity : 1, false);
        if (r.MaximumDiscount > 0) discount = Math.Min(discount, r.MaximumDiscount);
        yield return new(o, r, reserved, weights, Money(Math.Clamp(discount, 0, spend)), r.Reward == RewardKind.BonusPoints && context.LoyaltyMember ? checked((int)value) : 0, 1, coupon);
    }
    private static decimal Reward(RewardKind kind, decimal value, decimal basis, decimal uses, bool unused) => kind switch
    { RewardKind.Percentage => basis * value / 100m, RewardKind.FixedDiscount => Math.Min(basis, value * uses), RewardKind.FixedPrice => Math.Max(0, basis - value * uses), _ => 0 };
    private static Candidate[] Choose(Candidate[] candidates, Dictionary<int, decimal> capacity)
    {
        // Exact capacity-constrained selection. Disjoint components avoid exponential work for ordinary catalogs.
        var pending = candidates.ToList(); var selected = new List<Candidate>();
        while (pending.Count > 0)
        {
            var component = new List<Candidate> { pending[0] }; pending.RemoveAt(0);
            bool changed;
            do { changed = false; foreach (var c in pending.ToArray()) if (component.Any(x => x.Offer.Id == c.Offer.Id || x.Reserved.Keys.Intersect(c.Reserved.Keys).Any())) { component.Add(c); pending.Remove(c); changed = true; } } while (changed);
            var groups = component.GroupBy(c => c.Offer.Id).Select(g => g.OrderByDescending(c => c.Amount).ToArray()).OrderByDescending(g => g[0].Amount).ToArray();
            var best = new List<Candidate>(); var current = new List<Candidate>(); var used = new Dictionary<int, decimal>();
            decimal bestValue = -1; long bestPriority = long.MinValue; long bestPoints = -1; int visited = 0;
            var upper = new decimal[groups.Length + 1];
            for (int i = groups.Length - 1; i >= 0; i--) upper[i] = upper[i + 1] + groups[i].Max(c => c.Amount);
            void Search(int index, decimal value, long priority, long points)
            {
                if (++visited > 250000) throw new InvalidOperationException("Too many overlapping promotion combinations. Simplify conflicting rules before checkout.");
                if (value + upper[index] < bestValue) return;
                if (index == groups.Length) { if (value > bestValue || value == bestValue && (priority > bestPriority || priority == bestPriority && points > bestPoints)) { bestValue = value; bestPriority = priority; bestPoints = points; best = [.. current]; } return; }
                foreach (var c in groups[index])
                {
                    if (c.Reserved.Any(p => used.GetValueOrDefault(p.Key) + p.Value > capacity.GetValueOrDefault(p.Key))) continue;
                    foreach (var p in c.Reserved) used[p.Key] = used.GetValueOrDefault(p.Key) + p.Value;
                    current.Add(c); Search(index + 1, value + c.Amount, priority + c.Rule.Priority, points + c.Points); current.RemoveAt(current.Count - 1);
                    foreach (var p in c.Reserved) used[p.Key] -= p.Value;
                }
                Search(index + 1, value, priority, points);
            }
            Search(0, 0, 0, 0); selected.AddRange(best);
        }
        return selected.ToArray();
    }
    public static DiscountAllocation[] Allocate(decimal amount, IReadOnlyDictionary<int, decimal> weights)
    {
        amount = Money(amount); var basis = weights.Values.Sum(); var left = amount; var result = new List<DiscountAllocation>();
        foreach (var p in weights.OrderBy(p => p.Key))
        {
            var part = basis <= 0 ? 0 : Math.Min(p.Value, Math.Min(left, Money(left * p.Value / basis)));
            result.Add(new(p.Key, part)); left -= part; basis -= p.Value;
        }
        if (left != 0) throw new InvalidOperationException("Discount allocation does not balance.");
        return result.ToArray();
    }
    public static decimal Refund(SaleQuote saved, int lineKey, decimal quantity, decimal alreadyReturned = 0)
    {
        var line = saved.Lines.Single(l => l.Key == lineKey);
        if (!QuantityRules.Valid(quantity, line.Unit) || alreadyReturned < 0 || alreadyReturned > 0 && !QuantityRules.Valid(alreadyReturned, line.Unit) || quantity + alreadyReturned > line.Quantity) throw new InvalidOperationException("Invalid refund quantity.");
        var payable = saved.EngineVersion >= 2 ? saved.Payable.Single(a => a.LineKey == lineKey).Amount :
            Allocate(saved.Total, saved.Lines.ToDictionary(l => l.Key, l => l.FinalLineTotal)).Single(a => a.LineKey == lineKey).Amount;
        return Money(payable * (quantity + alreadyReturned) / line.Quantity) - Money(payable * alreadyReturned / line.Quantity);
    }
    public static string Signature(SaleQuote q) => JsonSerializer.Serialize(new { q.Lines, q.Subtotal, q.ItemDiscount, q.BillDiscount, q.Total, q.Applied, q.Payable });
}
