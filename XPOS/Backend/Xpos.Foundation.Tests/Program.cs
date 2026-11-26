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

}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(folder, recursive: true);
}
static void Check(bool result, string message) { if (!result) throw new Exception(message); }

static void Denied(Action action) { try { action(); } catch (InvalidOperationException) { return; } throw new Exception("Expected operation to be denied"); }
