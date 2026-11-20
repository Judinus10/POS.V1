using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private void EditOffer(Promotion? existing, bool duplicate = false)
    {
        if (existing != null && PreviewOffers.Any(p => p.Id == existing.Id)) { ViewOffer(existing); return; }
        var revision = catalog.Revision; var prior = existing;
        var initial = existing ?? new Promotion(Guid.NewGuid(), "", [], PromotionKind.Percentage, 10, DateTimeOffset.Now, DateTimeOffset.Now.AddDays(7));
        var r = PromotionRules.For(initial); var id = duplicate ? Guid.NewGuid() : initial.Id;
        var products = readProducts().ToArray(); var customerData = new CustomerStore().Data;
        var window = new Window { Owner = Window.GetWindow(this), Title = duplicate ? "Duplicate Offer" : existing == null ? "Create Offer" : "Edit Offer",
            Width = Math.Min(930, SystemParameters.WorkArea.Width - 30), Height = Math.Min(790, SystemParameters.WorkArea.Height - 30), MaxHeight = SystemParameters.WorkArea.Height - 20,
            MinWidth = 560, MinHeight = 400, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = FontFamily, Background = Paint("#FAFBFC"), ShowInTaskbar = false };
        window.Resources.MergedDictionaries.Add(OfferResources());
        var root = new DockPanel { Margin = new Thickness(20) }; var steps = new RuleForm[] { new(), new(), new(), new(), new() };
        var heading = Text("", 21, true); DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var footer = Horizontal(); footer.HorizontalAlignment = HorizontalAlignment.Right; footer.Margin = new Thickness(0, 12, 0, 0); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var feedback = Text("", 13, color: Paint("#AD2325")); feedback.TextWrapping = TextWrapping.Wrap; DockPanel.SetDock(feedback, Dock.Bottom); root.Children.Add(feedback);
        var scroll = Scroll(steps[0].Body); scroll.Padding = new Thickness(0, 0, 12, 0); root.Children.Add(scroll); window.Content = root;
        var f = steps[0]; Section(f.Body, "Basic Information");
        var name = f.TextField("Name", "Offer Name *", duplicate ? initial.Name + " (copy)" : initial.Name);
        var description = f.TextField("Description", "Description / festival name", r.Description);
        var scope = Picker(Enum.GetValues<OfferScope>().Cast<object>().ToArray()); scope.SelectedItem = r.Scope; f.Field("Type", "Offer Type", scope);
        var enabled = new CheckBox { Content = "Enabled", IsChecked = !duplicate && initial.Enabled }; f.Field("Enabled", "Status", enabled);
        var reference = f.TextField("Reference", "Internal reference (optional)", r.Reference);
        f = steps[1]; Section(f.Body, "Apply To");
        var productSearch = f.TextField("ProductSearch", "Find eligible products", "");
        var targets = Multi(products, products.Where(p => initial.ProductIds.Contains(p.Id)), 155); f.Field("Targets", "Eligible products (Ctrl/click to select multiple)", targets);
        productSearch.TextChanged += (_, _) => { var selected = targets.SelectedItems.Cast<OfferProduct>().Select(p => p.Id).ToHashSet(); targets.ItemsSource = products.Where(p => selected.Contains(p.Id) || p.Name.Contains(productSearch.Text, StringComparison.OrdinalIgnoreCase) || p.Barcode.Contains(productSearch.Text)).ToArray(); foreach (var p in products.Where(p => selected.Contains(p.Id))) targets.SelectedItems.Add(p); };
        var cats = InventoryCatalog.Read().Products.Select(p => p.Category).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        var categories = Multi(cats, cats.Where(c => r.Categories.Contains(c)), 110); f.Field("Categories", "Eligible categories", categories);
        var payments = Multi(new[] { "Cash", "Card", "Other" }, r.PaymentMethods, 85); f.Field("Payment", "Eligible payment methods (select at least one for Payment offers)", payments);
        var bank = f.TextField("Bank", "Bank name (requires verified integration; never inferred from Card)", r.Bank);
        var people = Multi(customerData.Customers.Where(c => c.Active), customerData.Customers.Where(c => r.Customers.Contains(c.Id)), 120); f.Field("Customers", "Specific customers (empty = any)", people);
        var identities = PromotionStore.Identities().ToList();
        var birthdayPerson = new ComboBox { ItemsSource = customerData.Customers, SelectedIndex = customerData.Customers.Length > 0 ? 0 : -1, MinHeight = 38 };
        var birthdate = new DatePicker { SelectedDate = null, Height = 38 };
        steps[1].Field("BirthdayCustomer", "Birthday eligibility record — customer", birthdayPerson);
        steps[1].Field("BirthdayDate", "Recorded date of birth (optional)", birthdate);
        var identityInfo = Text("", 12, color: Muted);
        birthdayPerson.SelectionChanged += (_, _) => { birthdate.SelectedDate = identities.FirstOrDefault(i => i.CustomerId == (birthdayPerson.SelectedItem as Customer)?.Id)?.Birthday; };
        steps[1].Body.Children.Add(Action("Use this birthday for eligibility", () => { if (birthdayPerson.SelectedItem is not Customer c || birthdate.SelectedDate is not DateTime date || date > DateTime.Today) { identityInfo.Text = "Select a customer and a valid date of birth."; return; } identities.RemoveAll(i => i.CustomerId == c.Id); identities.Add(new(c.Id, date.Date)); identityInfo.Text = "Birthday staged. Saved only when this offer is saved."; }));
        steps[1].Body.Children.Add(identityInfo);
        var groups = r.Groups.ToList(); var groupRows = new StackPanel(); var groupName = f.TextField("Group", "Customer group name", "");
        void DrawGroups() { groupRows.Children.Clear(); foreach (var g in groups.ToArray()) groupRows.Children.Add(Action(g.Name + " · " + g.Members.Length + " members · Remove", () => { groups.Remove(g); DrawGroups(); })); }
        var groupAdd = Action("Add selected customers as group", () => { if (string.IsNullOrWhiteSpace(groupName.Text) || people.SelectedItems.Count == 0) { steps[1].Message("Group", "Select customers and enter a group name."); return; } groups.Add(new(groupName.Text.Trim(), people.SelectedItems.Cast<Customer>().Select(c => c.Id).ToArray())); people.SelectedItems.Clear(); groupName.Clear(); DrawGroups(); }); f.Body.Children.Add(groupAdd);
        f.Body.Children.Add(groupRows); DrawGroups();
        f = steps[2]; Section(f.Body, "Conditions & Rewards");
        var reward = Picker(Enum.GetValues<RewardKind>().Cast<object>().ToArray()); reward.SelectedItem = r.Reward; f.Field("Reward", "Reward type", reward);
        var value = f.Number("Value", "Reward value (%, LKR or points)", initial.Value);
        var minQty = f.Number("MinQty", "Minimum eligible quantity (0 = none)", r.MinimumQuantity);
        var minWeight = f.Number("Weight", "Minimum weight in kg (0 = none)", r.MinimumWeightKg);
        var minVolume = f.Number("Volume", "Minimum volume in L (0 = none)", r.MinimumVolumeL);
        var minSpend = f.Number("Spend", "Minimum eligible spending (LKR)", r.MinimumSpend);
        var strict = new CheckBox { Content = "Strictly greater than thresholds", IsChecked = r.StrictThreshold }; f.Field("Strict", "Threshold comparison", strict);
        var cap = f.Number("Cap", "Maximum discount (LKR; 0 = no cap)", r.MaximumDiscount);
        var tierBasis = Picker(Enum.GetValues<ThresholdBasis>().Cast<object>().ToArray()); tierBasis.SelectedItem = r.TierBasis; f.Field("TierBasis", "Tier measurement", tierBasis);
        var tiers = f.TextField("Tiers", "Optional tiers — one threshold=value per line", string.Join("\n", r.Tiers.Select(t => $"{t.Threshold}={t.Value}"))); tiers.AcceptsReturn = true; tiers.MinHeight = 70;
        var buy = f.Number("Buy", "Buy quantity", r.BuyQuantity); var get = f.Number("Get", "Reward quantity", r.RewardQuantity);
        var rewardProducts = Multi(products, products.Where(p => r.RewardProducts.Contains(p.Id)), 110); f.Field("RewardProducts", "Reward products (empty = same eligible products)", rewardProducts);
        var bundle = r.Bundle.ToList(); var bundleRows = new StackPanel();
        var bundleTargets = Multi(products, Array.Empty<OfferProduct>(), 130); f.Field("Bundle", "Bundle group products (select alternatives for mix-and-match)", bundleTargets);
        var bundleQty = f.Number("BundleQty", "Required group quantity in each product's selling unit", 1);
        var optional = new CheckBox { Content = "Optional group", IsChecked = false }; f.Field("Optional", "Bundle group", optional);
        void DrawBundle() { bundleRows.Children.Clear(); foreach (var part in bundle.ToArray()) { var text = string.Join(" OR ", products.Where(p => part.Products.Contains(p.Id)).Select(p => p.Name)); bundleRows.Children.Add(Action($"{(part.Optional ? "Optional" : "Required")} {part.Quantity:0.###} × {text} · Remove", () => { bundle.Remove(part); DrawBundle(); })); } }
        var bundleAdd = Action("Add bundle group", () => { if (!decimal.TryParse(bundleQty.Text, out var n) || n <= 0 || bundleTargets.SelectedItems.Count == 0) { steps[2].Message("Bundle", "Select products and a positive quantity."); return; } bundle.Add(new(bundleTargets.SelectedItems.Cast<OfferProduct>().Select(p => p.Id).ToArray(), n, optional.IsChecked == true)); DrawBundle(); });
        f.Body.Children.Add(bundleAdd); f.Body.Children.Add(bundleRows); DrawBundle();
        Help(f.Body, "Bundle quantities use each product's unit: 500 g butter entered as 500 for unit g, or 0.5 for unit Kg. Buy/get rewards must already be present in the cart. No items are inserted automatically.");
        var loyalty = new CheckBox { Content = "Loyalty members only", IsChecked = r.LoyaltyMember }; f.Field("Loyalty", "Customer eligibility", loyalty);
        var first = new CheckBox { Content = "First completed purchase only", IsChecked = r.FirstPurchase }; f.Field("First", "Purchase condition", first);
        var birthday = new CheckBox { Content = "Customer birthday only", IsChecked = r.Birthday }; f.Field("Birthday", "Birthday eligibility", birthday);
        Help(f.Body, "Birthday offers require a recorded date of birth (set it in Apply To). Missing birthday data never qualifies. No birthday is inferred from registration date.");
        var coupons = f.TextField("Coupons", "Coupon codes — CODE,total uses,per-customer uses (0 = unlimited)", string.Join("\n", duplicate ? [] : r.Coupons.Select(c => $"{c.Code},{c.TotalLimit},{c.PerCustomerLimit}"))); coupons.AcceptsReturn = true; coupons.MinHeight = 70;
        f = steps[3]; Section(f.Body, "Schedule & Limits");
        var zone = PromotionStore.Zone(catalog);
        var starts = f.TextField("Start", "Start (yyyy-MM-dd HH:mm, shop timezone)", Local(initial.Starts).ToString("yyyy-MM-dd HH:mm"));
        var ends = f.TextField("End", "End, exclusive (yyyy-MM-dd HH:mm)", Local(initial.Ends).ToString("yyyy-MM-dd HH:mm"));
        var days = Multi(Enum.GetValues<DayOfWeek>(), r.Weekdays, 120); f.Field("Days", "Weekdays (empty = every day)", days);
        var dailyStart = f.TextField("DailyStart", "Daily start HH:mm (optional)", r.DailyStart?.ToString(@"hh\:mm") ?? "");
        var dailyEnd = f.TextField("DailyEnd", "Daily end HH:mm (optional; overnight allowed)", r.DailyEnd?.ToString(@"hh\:mm") ?? "");
        var totalLimit = f.Number("TotalLimit", "Total usage limit (0 = unlimited)", r.TotalLimit);
        var customerLimit = f.Number("CustomerLimit", "Per-customer usage limit (0 = unlimited)", r.CustomerLimit);
        var transactionLimit = f.Number("TransactionLimit", "Per-transaction uses (bundle/buy-get cycles; 1–100)", r.TransactionLimit);
        var priority = f.Number("Priority", "Priority (higher wins equal monetary benefit)", r.Priority);
        var stack = new CheckBox { Content = "Explicitly stack on remaining payable value", IsChecked = r.Stackable }; f.Field("Stack", "Stacking policy", stack);
        Help(f.Body, "Exclusive rules compete for the best monetary benefit. Stackable rules apply afterwards in descending priority. The discount is capped at the remaining eligible value. Named festivals use this same schedule; there are no hardcoded festival dates.");
        Promotion Draft()
        {
            decimal N(TextBox box) => decimal.TryParse(box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var n) ? n : throw new InvalidOperationException("Enter valid numbers in Conditions & Rewards.");
            int I(TextBox box) { var n = N(box); if (n != decimal.Truncate(n)) throw new InvalidOperationException("Usage limits and priority must be whole numbers."); return checked((int)n); }
            DateTimeOffset Date(TextBox box) { if (!DateTime.TryParseExact(box.Text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) throw new InvalidOperationException("Use yyyy-MM-dd HH:mm for dates."); return PromotionStore.ToInstant(d.Date, d.TimeOfDay, zone); }
            TimeSpan? Time(TextBox box) { if (string.IsNullOrWhiteSpace(box.Text)) return null; if (!TimeSpan.TryParseExact(box.Text, @"hh\:mm", CultureInfo.InvariantCulture, out var t)) throw new InvalidOperationException("Use HH:mm for daily times."); return t; }
            var parsedTiers = tiers.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => { var parts = line.Split('='); if (parts.Length != 2 || !decimal.TryParse(parts[0], out var threshold) || !decimal.TryParse(parts[1], out var v)) throw new InvalidOperationException("Tiers must use threshold=value on each line."); return new PromotionTier(threshold, v); }).ToArray();
            var parsedCoupons = coupons.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => { var parts = line.Split(','); if (parts.Length != 3 || !int.TryParse(parts[1], out var limit) || !int.TryParse(parts[2], out var perCustomer)) throw new InvalidOperationException("Coupons must use CODE,total,per-customer on each line."); return new CouponRule(PricingEngine.NormalizeCoupon(parts[0]), limit, perCustomer); }).ToArray();
            var rules = new PromotionRules { Scope = (OfferScope)scope.SelectedItem, Reward = (RewardKind)reward.SelectedItem, Description = description.Text.Trim(), Reference = reference.Text.Trim(),
                Categories = (OfferScope)scope.SelectedItem == OfferScope.Category ? categories.SelectedItems.Cast<string>().ToArray() : [], MinimumQuantity = N(minQty), MinimumWeightKg = (OfferScope)scope.SelectedItem == OfferScope.Weight ? N(minWeight) : 0, MinimumVolumeL = (OfferScope)scope.SelectedItem == OfferScope.Volume ? N(minVolume) : 0, MinimumSpend = N(minSpend), StrictThreshold = strict.IsChecked == true,
                MaximumDiscount = N(cap), TierBasis = (ThresholdBasis)tierBasis.SelectedItem, Tiers = parsedTiers, BuyQuantity = N(buy), RewardQuantity = N(get), RewardProducts = (OfferScope)scope.SelectedItem == OfferScope.BuyGet ? rewardProducts.SelectedItems.Cast<OfferProduct>().Select(p => p.Id).ToArray() : [], Bundle = (OfferScope)scope.SelectedItem == OfferScope.Bundle ? bundle.ToArray() : [],
                PaymentMethods = (OfferScope)scope.SelectedItem == OfferScope.Payment ? payments.SelectedItems.Cast<string>().ToArray() : [], Bank = (OfferScope)scope.SelectedItem == OfferScope.Payment ? bank.Text.Trim() : "", Customers = (OfferScope)scope.SelectedItem == OfferScope.Customer ? people.SelectedItems.Cast<Customer>().Select(c => c.Id).ToArray() : [], Groups = (OfferScope)scope.SelectedItem == OfferScope.Customer ? groups.ToArray() : [],
                LoyaltyMember = loyalty.IsChecked == true || (RewardKind)reward.SelectedItem == RewardKind.BonusPoints, FirstPurchase = first.IsChecked == true, Birthday = birthday.IsChecked == true, Coupons = (OfferScope)scope.SelectedItem == OfferScope.Coupon ? parsedCoupons : [],
                Weekdays = days.SelectedItems.Cast<DayOfWeek>().ToArray(), DailyStart = Time(dailyStart), DailyEnd = Time(dailyEnd), TotalLimit = I(totalLimit), CustomerLimit = I(customerLimit), TransactionLimit = I(transactionLimit), Priority = I(priority), Stackable = stack.IsChecked == true };
            return new(id, name.Text.Trim(), rules.Scope is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet ? targets.SelectedItems.Cast<OfferProduct>().Select(p => p.Id).ToArray() : [], rules.Reward == RewardKind.Percentage ? PromotionKind.Percentage : PromotionKind.FixedAmount, N(value), Date(starts), Date(ends), enabled.IsChecked == true) { Rules = rules };
        }
        void VisibilityForScope()
        {
            var selected = (OfferScope)scope.SelectedItem;
            void Show(FrameworkElement input, bool show) { if (input.Parent is FrameworkElement wrapper) wrapper.Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
            Show(productSearch, selected is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet or OfferScope.Bundle);
            Show(targets, selected is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet);
            Show(categories, selected == OfferScope.Category); Show(payments, selected == OfferScope.Payment); Show(bank, selected == OfferScope.Payment);
            Show(people, selected == OfferScope.Customer); Show(groupName, selected == OfferScope.Customer);
            groupAdd.Visibility = groupRows.Visibility = selected == OfferScope.Customer ? Visibility.Visible : Visibility.Collapsed;
            Show(birthdayPerson, selected == OfferScope.Customer || birthday.IsChecked == true);
            Show(birthdate, selected == OfferScope.Customer || birthday.IsChecked == true);
            Show(minWeight, selected == OfferScope.Weight); Show(minVolume, selected == OfferScope.Volume);
            Show(buy, selected == OfferScope.BuyGet); Show(get, selected == OfferScope.BuyGet); Show(rewardProducts, selected == OfferScope.BuyGet);
            Show(bundleTargets, selected == OfferScope.Bundle); Show(bundleQty, selected == OfferScope.Bundle); Show(optional, selected == OfferScope.Bundle);
            bundleAdd.Visibility = bundleRows.Visibility = selected == OfferScope.Bundle ? Visibility.Visible : Visibility.Collapsed;
            Show(coupons, selected == OfferScope.Coupon);
        }
        scope.SelectionChanged += (_, _) => VisibilityForScope(); birthday.Checked += (_, _) => VisibilityForScope(); birthday.Unchecked += (_, _) => VisibilityForScope(); VisibilityForScope();
        void ShowErrors(Promotion offer)
        {
            foreach (var step in steps) step.Clear();
            foreach (var entry in PromotionValidation.Errors(offer)) foreach (var step in steps) step.Message(entry.Key, entry.Value);
        }
        int current = 0; bool busy = false;
        Button back = null!, next = null!, save = null!;
        back = Action("Back", () => { current--; Render(); }); next = Action("Next", () => { if (current == 0 && string.IsNullOrWhiteSpace(name.Text)) { steps[0].Message("Name", "Enter an offer name."); return; } current++; Render(); });
        save = Action("Save Offer", () => { }, primary: true);
        save.Click += (_, _) =>
        {
            if (busy) return; busy = true; save.IsEnabled = false;
            try { var offer = Draft(); var errors = PromotionValidation.Errors(offer); ShowErrors(offer); if (errors.Count > 0) { feedback.Text = string.Join("\n", errors.Values); return; } PromotionStore.Save(offer, revision, identities.ToArray()); window.DialogResult = true; Refresh(); }
            catch (Exception error) { feedback.Text = error.Message; }
            finally { busy = false; save.IsEnabled = true; }
        };
        var cancel = Action("Cancel", () => window.DialogResult = false); cancel.IsCancel = true;
        footer.Children.Add(back); footer.Children.Add(next); footer.Children.Add(save); footer.Children.Add(cancel);
        void Render()
        {
            feedback.Text = ""; string[] titles = ["Basic Information", "Apply To", "Conditions & Rewards", "Schedule & Limits", "Preview & Save"];
            heading.Text = $"Step {current + 1} of 5 · {titles[current]}"; scroll.Content = steps[current].Body; scroll.ScrollToTop();
            back.IsEnabled = current > 0; next.Visibility = current < 4 ? Visibility.Visible : Visibility.Collapsed; save.Visibility = current == 4 ? Visibility.Visible : Visibility.Collapsed;
            if (current != 4) return; var panel = steps[4].Body; panel.Children.Clear();
            try
            {
                var offer = Draft(); ShowErrors(offer); foreach (var error in PromotionValidation.Errors(offer)) { Help(panel, error.Value); save.IsEnabled = false; } if (PromotionValidation.Errors(offer).Count == 0) save.IsEnabled = true;
                DescribeOffer(panel, offer, true);
                var conflicts = catalog.Offers.Where(o => o.Id != offer.Id && o.Enabled && offer.Enabled && o.Starts < offer.Ends && offer.Starts < o.Ends && (o.ProductIds.Length == 0 || offer.ProductIds.Length == 0 || o.ProductIds.Intersect(offer.ProductIds).Any())).ToArray();
                if (conflicts.Length > 0) Help(panel, "Potential conflicts: " + string.Join(", ", conflicts.Select(o => o.Name)) + ". Exclusive rules compete for highest customer benefit; explicit stackable rules apply afterwards.");
            }
            catch (Exception error) { feedback.Text = error.Message; save.IsEnabled = false; }
        }
        Render(); window.ShowDialog();
    }
}
