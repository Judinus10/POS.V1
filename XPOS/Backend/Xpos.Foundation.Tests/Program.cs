using Xpos.Application.Checkout;
using Xpos.Application.Settings;
using Xpos.Application.Security;
using Xpos.Infrastructure.Security;
using System.Text.Json;
using Xpos.Infrastructure;
using Xpos.UI.Models;

var folder = Path.Combine(Path.GetTempPath(), "xpos-foundation-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var original = new PosDocument();
    original.Set("products", new ProductCatalog([], []));
    original.Set("unknown-future-section", new[] { 1, 2, 3 });
    var path = Path.Combine(folder, "pos-data.json");
    var legacy = JsonSerializer.Serialize(original);
    File.WriteAllText(path, legacy);
    var store = new SqlitePosStore(folder);
    Check(store.Read(d => d.Contains("products")), "Legacy catalog missing");
    Check(store.Read(d => d.Get("unknown-future-section", () => Array.Empty<int>())).SequenceEqual(new[] {1,2,3}), "Unknown section lost");
    store.Update(d => { d.Set("counter", 0); return true; });
    var before = store.Revision;
    try
    {
        store.Update<bool>(d => { d.Set("counter", -1); d.Set("rollback-marker", true); throw new InvalidOperationException("Intentional rollback"); });
    }
    catch (InvalidOperationException e) when (e.Message == "Intentional rollback") { }
    Check(store.Revision == before && store.Read(d => d.Get("counter", () => -2)) == 0 && !store.Read(d => d.Contains("rollback-marker")), "Failed operation was not rolled back");
    var reopened = new SqlitePosStore(folder);
    Parallel.For(0, 20, i => (i % 2 == 0 ? store : reopened).Update(d => { d.Set("counter", d.Get("counter", () => 0) + 1); return true; }));
    Check(reopened.Read(d => d.Get("counter", () => -1)) == 20, "Concurrent write lost");
    Check(reopened.Revision == before + 20, "Revision mismatch");
    Check(File.ReadAllText(path) == legacy, "Original JSON was modified");
    var clean = new SqlitePosStore(Path.Combine(folder, "clean"), importLegacy: false);
    Check(!clean.Read(d => d.Contains("products")), "Clean database must be empty");
    Console.WriteLine("Foundation checks passed.");
    var auth = new LocalAuthentication(folder);
    Check(auth.NeedsSetup, "New security store must require setup");
    var ownerPassword = "Owner-test-password-123";
    var recovery = auth.Setup("Test Shop", "Main", "Counter 1", "owner", ownerPassword);
    Check(!auth.NeedsSetup && auth.Shop.BranchId == "local", "Shop identity missing");
    Denied(() => auth.Setup("Other", "Main", "Counter 2", "other", ownerPassword));
    Check(!auth.SignIn("owner", ""), "Empty password accepted");
    Check(auth.SignIn("OWNER", ownerPassword), "Valid owner credentials rejected");
    Check(AccessPolicy.Allows(auth.Current, Permission.ManageUsers), "Owner rights missing");
    auth.CreateUser("cashier", UserRole.Cashier, "Temporary-password-123");
    Denied(() => auth.CreateUser("CASHIER", UserRole.Manager, ownerPassword));
    Denied(() => auth.SetActive("owner", false));
    auth.SignOut();
    Check(auth.Current == null, "Session not cleared");
    Check(auth.SignIn("cashier", "Temporary-password-123"), "Cashier login failed");
    Check(!AccessPolicy.Allows(auth.Current, Permission.Checkout), "Temporary password bypass");
    auth.ChangePassword("Temporary-password-123", "Cashier-new-password-123");
    Check(AccessPolicy.Allows(auth.Current, Permission.Checkout), "Cashier checkout denied");
    Check(!AccessPolicy.Allows(auth.Current, Permission.Refund) && !AccessPolicy.Allows(auth.Current, Permission.ManualDiscount), "Cashier elevated permissions");
    Denied(() => auth.CreateUser("intruder", UserRole.Manager, ownerPassword));
    auth.SignOut();
    for (int i=0; i<5; i++) Check(!auth.SignIn("cashier", "wrong-password"), "Wrong password accepted");
    var reopenedAuth = new LocalAuthentication(folder);
    Check(!reopenedAuth.SignIn("cashier", "Cashier-new-password-123"), "Lockout not persisted");
    Check(reopenedAuth.SignIn("owner", ownerPassword), "Owner login after reopening failed");
    reopenedAuth.ResetUser("cashier", "New-temporary-password-123");
    reopenedAuth.SetActive("cashier", false);
    reopenedAuth.SignOut();
    Check(!reopenedAuth.SignIn("cashier", "New-temporary-password-123"), "Disabled user signed in");
    var replacement = reopenedAuth.RecoverOwner(recovery, "Recovered-owner-password-123");
    Check(replacement != recovery, "Recovery code not rotated");
    Denied(() => reopenedAuth.RecoverOwner(recovery, "Another-owner-password-123"));
    Check(!reopenedAuth.SignIn("owner", ownerPassword), "Old owner password accepted");
    Check(reopenedAuth.SignIn("owner", "Recovered-owner-password-123"), "Recovered owner cannot sign in");
    reopenedAuth.SignOut();
    using (var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + auth.DatabasePath))
    {
        connection.Open(); using var cmd=connection.CreateCommand(); cmd.CommandText="SELECT password_hash FROM users";
        using var reader=cmd.ExecuteReader(); while(reader.Read()) Check(reader.GetString(0).StartsWith("600000:") && !reader.GetString(0).Contains("password"), "Expected salted password hash");
    }
    Console.WriteLine("Phase 2 authentication checks passed.");
    var settings=new SettingsService(store);
    var legacySettings=Path.Combine(folder,"settings.json");
    var originalSettings=JsonSerializer.Serialize(new PosPreferences { Name="Legacy Shop", Stock=true });
    File.WriteAllText(legacySettings,originalSettings);
    settings.Initialize("Setup Shop");
    Check(settings.Read().Name=="Legacy Shop" && settings.Read().TrackStock(),"Legacy settings not migrated");
    settings.Initialize("Other Shop"); Check(settings.Read().Name=="Legacy Shop","Migration overwrote settings");
    Check(reopenedAuth.SignIn("owner","Recovered-owner-password-123"),"Owner settings login failed");
    OperationAccess.Configure(()=>reopenedAuth.Current);
    var prefs=settings.Read(); prefs.Values["pay_cash"]="false"; prefs.Values["default_payment"]="Card"; prefs.Values["timezone"]="UTC";
    settings.Save(prefs);
    Check(!new SettingsService(reopened).Read().PaymentAllowed("Cash"),"Payment choice not persisted");
    Check(settings.Read().DefaultPayment()=="Card" && settings.Read().DeductStock(),"Settings policy failed");
    Check(store.Read(d=>d.Get("promotions",()=>new PromotionCatalog([],"missing")).TimeZoneId)=="UTC","Timezone not propagated");
    var invalid=settings.Read(); invalid.Values["discount_max"]="101";
    Denied(()=>settings.Save(invalid)); Check(settings.Read().Number("discount_max",20)==20,"Invalid setting persisted");
    reopenedAuth.SignOut(); Denied(()=>settings.Save(prefs));
    Check(File.ReadAllText(legacySettings)==originalSettings,"Legacy settings modified");
    Console.WriteLine("Phase 3 settings checks passed.");
    // Phase 4: use a separate store so earlier foundation tests retain their assumptions.
    var inventoryFolder=Path.Combine(folder,"inventory"); Directory.CreateDirectory(inventoryFolder);
    var legacyProduct=new ProductRecord("Rice","4006381333931","RICE","Grocery","Kg",123.45m,150.25m,2.125m,true) { CheckoutBarcode=null };
    var legacyInventory=new PosDocument(); legacyInventory.Set("products",new ProductCatalog([legacyProduct],["Grocery"]) { Revision=7 });
    File.WriteAllText(Path.Combine(inventoryFolder,"pos-data.json"),JsonSerializer.Serialize(legacyInventory));
    var inventoryStore=new SqlitePosStore(inventoryFolder);
    Check(inventoryStore.Read(d=>d.Get("products",()=>new ProductCatalog([],[]))).Products.Single()==legacyProduct,"Inventory migration changed product data");
    using(var connection=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+inventoryStore.DatabasePath))
    {
        connection.Open(); using var cmd=connection.CreateCommand(); cmd.CommandText="SELECT count(*) FROM pos_sections WHERE Name='products'"; Check(Convert.ToInt64(cmd.ExecuteScalar())==0,"Legacy product JSON remained authoritative");
        cmd.CommandText="SELECT count(*) FROM products"; Check(Convert.ToInt64(cmd.ExecuteScalar())==1,"Relational product missing");
    }
    Check(reopenedAuth.SignIn("owner","Recovered-owner-password-123"),"Owner inventory login failed");
    LocalPosStore.Configure(inventoryStore,()=>reopenedAuth.Current!.Username);
    var catalog=InventoryCatalog.Read();
    var duplicate=legacyProduct with { Id=Guid.NewGuid(), Barcode="OTHER", Stock=0 };
    Denied(()=>InventoryCatalog.SaveProducts([legacyProduct,duplicate],catalog.Categories,catalog.Revision));
    Denied(()=>InventoryCatalog.SaveProducts([legacyProduct with { Stock=5 }],catalog.Categories,catalog.Revision));
    Denied(()=>InventoryCatalog.SaveProducts([legacyProduct with { Barcode="4006381333932" }],catalog.Categories,catalog.Revision));
    var op=Guid.NewGuid(); var adjusted=InventoryCatalog.Adjust(legacyProduct.Id,"Stock In",1.125m,"Received","REF","owner",2.125m,op);
    Check(adjusted.Products.Single().Stock==3.25m && adjusted.Movements.Length==1,"Stock adjustment failed");
    Check(InventoryCatalog.Adjust(legacyProduct.Id,"Stock In",1.125m,"Received","REF","owner",2.125m,op).Movements.Length==1,"Duplicate stock adjustment");
    Denied(()=>InventoryCatalog.ChangeCategory("Grocery",null,adjusted.Revision));
    var withCategory=InventoryCatalog.ChangeCategory(null,"Unused",adjusted.Revision);
    var renamed=InventoryCatalog.ChangeCategory("Unused","Renamed",withCategory.Revision);
    var removed=InventoryCatalog.ChangeCategory("Renamed",null,renamed.Revision);
    Check(!removed.Categories.Contains("Renamed"),"Category removal failed");
    var beforeInventory=inventoryStore.Revision;
    Denied(()=>inventoryStore.Update<bool>(d=>{ var c=d.Get("products",()=>new ProductCatalog([],[])); d.Set("products",c with { Movements=[] }); d.Set("rollback-marker",true); return true; }));
    Check(inventoryStore.Revision==beforeInventory && !inventoryStore.Read(d=>d.Contains("rollback-marker")),"Inventory rollback failed");
    var finalCatalog=new SqlitePosStore(inventoryFolder).Read(d=>d.Get("products",()=>new ProductCatalog([],[])));
    Check(finalCatalog.Products.Single().Stock==3.25m && finalCatalog.Movements.Length==1,"Inventory data failed to persist");
    reopenedAuth.SignOut(); Denied(()=>InventoryCatalog.ChangeCategory(null,"Unauthorized",finalCatalog.Revision));
    Console.WriteLine("Phase 4 relational inventory checks passed.");
    // Phase 5: same persisted inventory, authenticated operator and actual SQLite transaction.
    Check(reopenedAuth.SignIn("owner","Recovered-owner-password-123"),"Checkout login failed");
    var checkoutSettings=new SettingsService(inventoryStore); checkoutSettings.Initialize("Checkout Shop");
    var checkoutPrefs=checkoutSettings.Read(); checkoutPrefs.Values["stock_tracking"]="true"; checkoutPrefs.Values["split_payments"]="true";
    checkoutPrefs.Values["inclusive_tax_enabled"]="true"; checkoutPrefs.Values["tax_rate"]="18"; checkoutSettings.Save(checkoutPrefs);
    Check(PaymentRules.Tax(checkoutPrefs,118m).Amount==18m,"Included tax incorrect");
    var paymentParts=new SalePaymentSnapshot[]{new("Cash",50m),new("Card",100.25m,"terminal-ref")};
    Check(PaymentRules.Validate(checkoutPrefs,150.25m,"Mixed",paymentParts,60m)==10m,"Split change incorrect");
    Denied(()=>PaymentRules.Validate(checkoutPrefs,150.25m,"Mixed",paymentParts,49m));
    Denied(()=>PaymentRules.Validate(checkoutPrefs,150.24m,"Mixed",paymentParts,60m));
    Denied(()=>PaymentRules.Validate(checkoutPrefs,150.25m,"Cash",[new("Cash",150.25m)],null));
    Denied(()=>PaymentRules.Validate(checkoutPrefs,150.25m,"Mixed",[new("Cash",50.001m),new("Card",100.249m)],60m));
    var saleId=Guid.NewGuid(); var heldId=Guid.NewGuid();
    var input=new PricingInput(1,legacyProduct.Id,legacyProduct.Barcode,legacyProduct.Name,legacyProduct.Category,1m,legacyProduct.Price);
    var quote=PromotionStore.Quote([input],0,null,"Mixed");
    var cart=HeldBillStore.Save(new(heldId,saleId,"owner",DateTimeOffset.UtcNow,[new(1,legacyProduct.Id,legacyProduct.Barcode,legacyProduct.Name,legacyProduct.Category,legacyProduct.Price,1m)],new(),0,null,[],quote.Total));
    Check(new SqlitePosStore(inventoryFolder).Read(d=>d.Get("held-bills-v1",()=>Array.Empty<HeldCart>())).Single().Id==heldId,"Held bill not durable");
    Denied(()=>HeldBillStore.Save(cart,cart.Version+1));
    var storeCustomer=new CustomerStore(); var tax=PaymentRules.Tax(checkoutPrefs,quote.Total);
    int Sell(decimal cash)=>storeCustomer.CompleteSale(null,quote.Total,"Rice",1,[new(legacyProduct.Id,1m)],saleId,true,"Mixed",quote,cash,paymentParts,tax,heldId,cart.Version);
    Denied(()=>Sell(49m)); Check(HeldBillStore.Read("owner").Length==1,"Failed tender removed held bill");
    var number=Sell(60m); Check(Sell(60m)==number,"Idempotent receipt retry failed");
    Denied(()=>Sell(70m)); Check(HeldBillStore.Read("owner").Length==0,"Completed bill not consumed");
    var recorded=PromotionStore.Receipts().Single(r=>r.OperationId==saleId);
    Check(recorded.Payments.SequenceEqual(paymentParts)&&recorded.ChangeGiven==10m&&recorded.Tax==tax.Amount,"Receipt tender/tax snapshot incorrect");
    Check(InventoryCatalog.Read().Products.Single().Stock==2.25m,"Sale did not deduct stock exactly once");
    var tooMuch=PromotionStore.Quote([input with { Quantity=3m }],0,null,"Cash"); var invalidSale=Guid.NewGuid();
    var rev=inventoryStore.Revision;
    Denied(()=>storeCustomer.CompleteSale(null,tooMuch.Total,"Rice",1,[new(legacyProduct.Id,3m)],invalidSale,true,"Cash",tooMuch,tooMuch.Total,[new("Cash",tooMuch.Total)],PaymentRules.Tax(checkoutPrefs,tooMuch.Total)));
    Check(inventoryStore.Revision==rev&&!PromotionStore.Receipts().Any(r=>r.OperationId==invalidSale)&&InventoryCatalog.Read().Products.Single().Stock==2.25m,"Insufficient stock sale did not roll back");
    reopenedAuth.SignOut(); Denied(()=>HeldBillStore.Read("owner"));
    Console.WriteLine("Phase 5 checkout checks passed.");
    // Phase 6: pure pricing tests and a durable single-use coupon redemption.
    var now = DateTimeOffset.UtcNow;
    var soap = new ProductRecord("Soap", "SOAP", "SOAP", "Household", "Piece", 10, 30, 100, true);
    var testCatalog = new ProductCatalog([soap], ["Household"]);
    var soapInput = new PricingInput(1, soap.Id, soap.Barcode, soap.Name, soap.Category, 3, soap.Price);
    Promotion Rule(OfferScope scope, decimal value, PromotionRules rules) => new(Guid.NewGuid(), "Phase 6 test", [soap.Id], PromotionKind.Percentage, value, now.AddDays(-1), now.AddDays(1)) { Rules = rules with { Scope = scope } };
    SaleQuote TestQuote(Promotion[] offers, PromotionContext? context = null, PricingInput? item = null) => PricingEngine.Quote([item ?? soapInput], 0, testCatalog, new(offers, "UTC"), now, context ?? new());
    var free = Rule(OfferScope.BuyGet, 100, new() { BuyQuantity = 2, RewardQuantity = 1 });
    var second = free with { Id = Guid.NewGuid(), Rules = free.Rules! with { Stackable = true } };
    Check(TestQuote([free, second]).Total == 60 && TestQuote([free, second]).Applied.Length == 1, "Stacking reused buy/get quantities");
    var stackedFirst = free with { Rules = free.Rules! with { Stackable = true, Priority = 10 } };
    Check(TestQuote([stackedFirst, second]).Applied.Length == 1, "Two stackable buy/get offers reused units");
    var twoCycles = TestQuote([free, second], item: soapInput with { Quantity = 6 });
    Check(twoCycles.Applied.Length == 2 && twoCycles.Total == 120, "Separate bundle cycles incorrectly priced");
    var percent = Rule(OfferScope.Product, 10, new());
    var stackPercent = Rule(OfferScope.Cart, 10, new() { Stackable = true });
    Check(TestQuote([percent, stackPercent]).Total == 72.9m, "Normal percentage stacking changed");
    var quantityOffer = Rule(OfferScope.Quantity, 10, new() { MinimumQuantity = 3 });
    Check(TestQuote([quantityOffer], item: soapInput with { Quantity = 2 }).Total == 60 && TestQuote([quantityOffer]).Total == 81, "Quantity threshold incorrect");
    var expired = percent with { Starts = now.AddDays(-2), Ends = now };
    Check(TestQuote([expired]).Total == 90, "Expired offer remained active");
    var bundle = Rule(OfferScope.Bundle, 10, new() { Bundle = [new([soap.Id], 2)] });
    Check(TestQuote([bundle], item: soapInput with { Quantity = 1 }).Total == 30 && TestQuote([bundle]).Total == 84, "Bundle threshold or reward incorrect");
    var customerOnly = Rule(OfferScope.Customer, 10, new());
    Check(TestQuote([customerOnly]).Total == 90 && PromotionValidation.SaveErrors(customerOnly).Count > 0, "Unrestricted customer rule accepted");
    var cardOnly = Rule(OfferScope.Payment, 10, new() { PaymentMethods = ["Card"] });
    Check(TestQuote([cardOnly], new() { Payment = "Mixed" }).Total == 90 && TestQuote([cardOnly], new() { Payment = "Card" }).Total == 81, "Mixed payment wrongly qualified for card offer");
    var tierPoints = Rule(OfferScope.Cart, 5, new() { Reward = RewardKind.BonusPoints, Tiers = [new(1, 1.5m)] });
    Check(PromotionValidation.SaveErrors(tierPoints).ContainsKey("Tiers"), "Fractional bonus-point tier accepted");
    Check(TestQuote([tierPoints], new() { CustomerId = Guid.NewGuid(), LoyaltyMember = true }).BonusPoints == 0, "Legacy fractional point tier granted points");
    var legacyOffer = new Promotion(Guid.NewGuid(), "Legacy", [legacyProduct.Id], PromotionKind.Percentage, 10, now.AddDays(-1), now.AddDays(1));
    var fractional = PricingEngine.Quote([input with { Quantity = 0.333m }], 0, InventoryCatalog.Read(), new([legacyOffer], "UTC"), now);
    Check(PaymentRules.IsMoney(fractional.Total) && fractional.Payable.Sum(x => x.Amount) == fractional.Total, "Legacy fractional price does not balance");
    Check(reopenedAuth.SignIn("owner", "Recovered-owner-password-123"), "Offer manager login failed");
    var coupon = new Promotion(Guid.NewGuid(), "Single use", [legacyProduct.Id], PromotionKind.Percentage, 10, now.AddDays(-1), now.AddDays(1)) { Rules = new() { Scope = OfferScope.Coupon, Coupons = [new("ONEUSE", 1)] } };
    var initialRevision = PromotionStore.Read().Revision;
    var savedOffers = PromotionStore.Save(coupon, initialRevision);
    Denied(() => PromotionStore.Save(coupon, initialRevision));
    Denied(() => PromotionStore.Save(coupon with { Id = Guid.NewGuid() }, savedOffers.Revision));
    Check(PromotionStore.History(coupon.Id).Single().Action == "Created", "Offer creation audit missing");
    var promoQuote = PromotionStore.Quote([input], 0, null, "Cash", [" oneuse "]);
    Check(promoQuote.Total == 135.22m && promoQuote.Applied.Single().Coupon == "ONEUSE", "Single-use coupon pricing incorrect");
    var promoOperation = Guid.NewGuid();
    var promoTax = PaymentRules.Tax(checkoutPrefs, promoQuote.Total);
    int CouponSale(Guid id) => storeCustomer.CompleteSale(null, promoQuote.Total, "Rice", 1, [new(legacyProduct.Id, 1m)], id, true, "Cash", promoQuote, promoQuote.Total, [new("Cash", promoQuote.Total)], promoTax);
    var couponReceipt = CouponSale(promoOperation);
    Check(CouponSale(promoOperation) == couponReceipt, "Coupon receipt retry not idempotent");
    var afterCoupon = inventoryStore.Revision;
    Denied(() => CouponSale(Guid.NewGuid()));
    Check(inventoryStore.Revision == afterCoupon && PromotionStore.Usage().Count(x => x.OfferId == coupon.Id) == 1 && InventoryCatalog.Read().Products.Single().Stock == 1.25m, "Exhausted coupon changed stock or usage");
    Check(PromotionStore.Quote([input], 0, null, "Cash", ["ONEUSE"]).Total == legacyProduct.Price, "Coupon remained eligible after redemption");
    Check(PromotionStore.Remove(coupon.Id, PromotionStore.Read().Revision), "Used offer was not archived");
    Check(!PromotionStore.Read().Offers.Single(o => o.Id == coupon.Id).Enabled && PromotionStore.History(coupon.Id).Last().Action == "Archived", "Offer archive audit missing");
    Check(new SqlitePosStore(inventoryFolder).Read(d => d.Get("promotion-audit-v1", () => Array.Empty<PromotionChange>())).Length == 2, "Offer audit not persisted");
    reopenedAuth.SignOut(); Denied(() => PromotionStore.History(coupon.Id));
    Console.WriteLine("Phase 6 promotion checks passed.");
    var loyaltyId=Guid.NewGuid(); var now=DateTime.Now;
    var loyaltySample=new CustomerData([], [new(loyaltyId,"RCP-1",now.AddDays(-20),1000,10,"Rice"),new(loyaltyId,"RCP-2",now.AddDays(-2),500,5,"Rice"),new(loyaltyId,"DEMO-1",now.AddDays(-1),900,9,"Sample")],100,1)
    { LoyaltyHistory=[new(Guid.NewGuid(),loyaltyId,now.AddDays(-20),"RCP-1","Earned",10,10,Guid.NewGuid()){ExpiresAt=now.AddDays(-10)},new(Guid.NewGuid(),loyaltyId,now.AddDays(-15),"LOY-1","Redeemed",-4,6,Guid.Empty)] };
    Check(CustomerStore.CustomerBalance(loyaltySample,loyaltyId,now.AddDays(-12))==6,"FIFO reward balance incorrect");
    Check(CustomerStore.CustomerBalance(loyaltySample,loyaltyId,now)==5 && CustomerStore.ExpiredPoints(loyaltySample,loyaltyId)==6,"Expiry or demo exclusion incorrect");
    Denied(()=>storeCustomer.AdjustPoints(loyaltyId,1,"Unauthorized",Guid.NewGuid()));
    Denied(()=>storeCustomer.PrepareMessage(loyaltyId,"SMS","Hello"));
    Check(reopenedAuth.SignIn("owner","Recovered-owner-password-123"),"Owner customer login failed");
    storeCustomer.SetLoyalty(true,100,false,90);
    var loyaltyCustomer=new Customer(loyaltyId,"Loyalty Test","077 123 4567","","",true){Groups=["VIP"," vip "]};
    storeCustomer.SaveCustomer(loyaltyCustomer);
    Denied(()=>storeCustomer.SaveCustomer(loyaltyCustomer with{Id=Guid.NewGuid(),Phone="+94771234567"}));
    Check(CustomerStore.Groups(storeCustomer.Data).Single(g=>g.Name=="VIP").Members.Contains(loyaltyId),"Group membership missing");
    var adjustment=Guid.NewGuid(); storeCustomer.AdjustPoints(loyaltyId,50,"Opening credit",adjustment);
    storeCustomer.AdjustPoints(loyaltyId,50,"Opening credit",adjustment);
    Denied(()=>storeCustomer.AdjustPoints(loyaltyId,51,"Opening credit",adjustment));
    Denied(()=>storeCustomer.AdjustPoints(loyaltyId,-51,"Excess redemption",Guid.NewGuid(),true));
    storeCustomer.AdjustPoints(loyaltyId,-20,"Non-cash gift",Guid.NewGuid(),true);
    Check(CustomerStore.CustomerBalance(storeCustomer.Data,loyaltyId)==30,"Point adjustment balance incorrect");
    var draft=storeCustomer.PrepareMessage(loyaltyId,"SMS","Hello {{name}}, {{points}} points");
    Check(draft.Phone=="+94771234567" && draft.Content.Contains("30 points"),"Message personalization incorrect");
    storeCustomer.SaveCustomer(loyaltyCustomer with{AllowMessages=false});
    Denied(()=>storeCustomer.PrepareMessage(loyaltyId,"SMS","Hello"));
    Denied(()=>storeCustomer.DeleteCustomer(loyaltyId));
    Check(new SqlitePosStore(inventoryFolder).Read(d=>d.Get("customers",()=>new CustomerData([],[],100,1))).LoyaltyHistory.Count(l=>l.CustomerId==loyaltyId)==2,"Loyalty records not persisted or duplicated");
    reopenedAuth.SignOut();
    Console.WriteLine("Phase 7 loyalty and customer checks passed.");


}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(folder, recursive: true);
}
static void Check(bool result, string message) { if (!result) throw new Exception(message); }

static void Denied(Action action) { try { action(); } catch (InvalidOperationException) { return; } throw new Exception("Expected operation to be denied"); }
