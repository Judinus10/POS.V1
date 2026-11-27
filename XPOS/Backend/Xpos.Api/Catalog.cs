using Npgsql;
using Xpos.Application.Inventory;
using Xpos.Application.Checkout;
using Xpos.Application.Security;
using Xpos.UI.Models;
namespace Xpos.Api;

internal sealed record ProductInput(Guid Id,string? Name,string? Barcode,string? Sku,string? Category,string? Unit,decimal Cost,decimal Price,bool Active,bool TrackInventory,int MinimumStock,long Revision=0);
internal sealed record CustomerInput(Guid Id,string? Name,string? Phone,string? Email,string? Address,string? Notes,string[]? Groups,bool AllowMessages,bool Active,long Revision=0);
internal static class Catalog
{
    private const string ProductFields="id,name,barcode,sku,category,unit,cost,price,active,track_inventory,minimum_stock,revision,updated_at";
    private const string CustomerFields="id,name,phone,email,address,notes,group_names,allow_messages,active,revision,updated_at";
    private static object Product(NpgsqlDataReader r)=>new {id=r.GetGuid(0),name=r.GetString(1),barcode=r.GetString(2),sku=r.GetString(3),category=r.GetString(4),unit=r.GetString(5),cost=r.GetDecimal(6),price=r.GetDecimal(7),active=r.GetBoolean(8),trackInventory=r.GetBoolean(9),minimumStock=r.GetInt32(10),revision=r.GetInt64(11),updatedAt=r.GetDateTime(12)};
    private static object CustomerRow(NpgsqlDataReader r)=>new {id=r.GetGuid(0),name=r.GetString(1),phone=r.GetString(2),email=r.GetString(3),address=r.GetString(4),notes=r.GetString(5),groups=r.GetFieldValue<string[]>(6),allowMessages=r.GetBoolean(7),active=r.GetBoolean(8),revision=r.GetInt64(9),updatedAt=r.GetDateTime(10)};
    internal static Task<IResult> Products(HttpContext h,NpgsqlDataSource ds,int? limit,int? offset,CancellationToken ct)=>List(h,ds,true,limit,offset,ct);
    internal static Task<IResult> Customers(HttpContext h,NpgsqlDataSource ds,int? limit,int? offset,CancellationToken ct)=>List(h,ds,false,limit,offset,ct);
    private static async Task<IResult> List(HttpContext h,NpgsqlDataSource ds,bool products,int? limit,int? offset,CancellationToken ct)
    {
        var s=Auth.Current(h); if(!s.Allows(products?Permission.Products:Permission.Customers))return Results.Forbid();
        int take=limit??50,skip=offset??0;if(take is <1 or >200||skip<0||skip>1000000)return Results.BadRequest(new{error="Invalid pagination."});
        await using var c=await ds.OpenConnectionAsync(ct);
        var table=products?"products":"customers";var fields=products?ProductFields:CustomerFields;Func<NpgsqlDataReader,object> map=products?Product:CustomerRow;
        var rows=await Db.Read(c,null,$"SELECT {fields} FROM {table} WHERE business_id=@b AND branch_id=@br ORDER BY id LIMIT @take OFFSET @skip",map,ct,("b",s.Business),("br",s.Branch),("take",take+1),("skip",skip));
        return Results.Ok(new{items=rows.Take(take),nextOffset=rows.Count>take?(int?)(skip+take):null});
    }
    internal static Task<IResult> GetProduct(Guid id,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>Get(h,ds,true,id,ct);
    internal static Task<IResult> GetCustomer(Guid id,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>Get(h,ds,false,id,ct);
    private static async Task<IResult> Get(HttpContext h,NpgsqlDataSource ds,bool products,Guid id,CancellationToken ct)
    {
        var s=Auth.Current(h);if(!s.Allows(products?Permission.Products:Permission.Customers))return Results.Forbid();
        await using var c=await ds.OpenConnectionAsync(ct);var table=products?"products":"customers";var fields=products?ProductFields:CustomerFields;Func<NpgsqlDataReader,object> map=products?Product:CustomerRow;
        var row=(await Db.Read(c,null,$"SELECT {fields} FROM {table} WHERE business_id=@b AND branch_id=@br AND id=@id",map,ct,("b",s.Business),("br",s.Branch),("id",id))).SingleOrDefault();return row==null?Results.NotFound():Results.Ok(row);
    }
    internal static Task<IResult> CreateProduct(ProductInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>SaveProduct(input,h,ds,false,ct);
    internal static Task<IResult> UpdateProduct(Guid id,ProductInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>id!=input.Id?Task.FromResult<IResult>(Results.BadRequest(new{error="Mismatched ID."})):SaveProduct(input,h,ds,true,ct);
    private static async Task<IResult> SaveProduct(ProductInput p,HttpContext h,NpgsqlDataSource ds,bool update,CancellationToken ct)
    {
        var s=Auth.Current(h);if(!s.Allows(Permission.Products))return Results.Forbid();
        if(p.Id==Guid.Empty||(update?p.Revision<1:p.Revision!=0)||p.Name is not {Length:>=1 and <=200}||p.Category is not {Length:>=1 and <=100}||p.Unit is not {Length:>=1 and <=40}||p.Barcode is not {Length:<=48}||p.Sku is not {Length:<=80}||!PaymentRules.IsMoney(p.Cost)||!PaymentRules.IsMoney(p.Price)||p.MinimumStock<0)return Results.BadRequest(new{error="Invalid product fields or revision."});
        var name=InventoryRules.Clean(p.Name);var category=InventoryRules.Clean(p.Category);var unit=InventoryRules.Clean(p.Unit);var sku=p.Sku.Trim();var barcode=p.Barcode;
        if(name.Length==0||category.Length==0||unit.Length==0||InventoryRules.Key(category)=="ALL CATEGORIES"||InventoryRules.BarcodeError(barcode)!=null)return Results.BadRequest(new{error="Invalid product name, category, unit or barcode."});
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        var args=new (string,object)[]{("b",s.Business),("br",s.Branch),("id",p.Id),("name",name),("sku",sku),("sk",sku.ToUpperInvariant()),("barcode",barcode),("bk",barcode.ToUpperInvariant()),("category",category),("unit",unit),("cost",p.Cost),("price",p.Price),("active",p.Active),("track",p.TrackInventory),("min",p.MinimumStock),("revision",p.Revision)};
        string sql=update?"UPDATE products SET name=@name,sku=@sku,sku_key=@sk,barcode=@barcode,barcode_key=@bk,category=@category,unit=@unit,cost=@cost,price=@price,active=@active,track_inventory=@track,minimum_stock=@min,revision=revision+1,updated_at=now() WHERE business_id=@b AND branch_id=@br AND id=@id AND revision=@revision":"INSERT INTO products(business_id,branch_id,id,name,sku,sku_key,barcode,barcode_key,category,unit,cost,price,active,track_inventory,minimum_stock) VALUES(@b,@br,@id,@name,@sku,@sk,@barcode,@bk,@category,@unit,@cost,@price,@active,@track,@min)";
        var rows=await Db.Execute(c,t,sql,ct,args);if(rows!=1)return Results.Conflict(new{error="Record missing in this branch or revision changed."});
        await Db.Audit(c,t,s,update?"product.update":"product.create",p.Id,ct);var row=(await Db.Read(c,t,$"SELECT {ProductFields} FROM products WHERE business_id=@b AND branch_id=@br AND id=@id",Product,ct,("b",s.Business),("br",s.Branch),("id",p.Id))).Single();await t.CommitAsync(ct);
        return update?Results.Ok(row):Results.Created($"/api/v1/products/{p.Id}",row);
    }
    internal static Task<IResult> CreateCustomer(CustomerInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>SaveCustomer(input,h,ds,false,ct);
    internal static Task<IResult> UpdateCustomer(Guid id,CustomerInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)=>id!=input.Id?Task.FromResult<IResult>(Results.BadRequest(new{error="Mismatched ID."})):SaveCustomer(input,h,ds,true,ct);
    private static async Task<IResult> SaveCustomer(CustomerInput p,HttpContext h,NpgsqlDataSource ds,bool update,CancellationToken ct)
    {
        var s=Auth.Current(h);if(!s.Allows(Permission.Customers))return Results.Forbid();
        if(p.Id==Guid.Empty||(update?p.Revision<1:p.Revision!=0)||p.Name==null||p.Phone==null||p.Email==null||p.Address==null||p.Notes==null||p.Groups==null||p.Groups.Any(g=>g==null)||p.Phone.Length>80)return Results.BadRequest(new{error="Invalid customer fields or revision."});
        var model=new Customer(p.Id,p.Name.Trim(),p.Phone,p.Email.Trim(),p.Notes,p.AllowMessages){Address=p.Address,Groups=p.Groups,Active=p.Active};var errors=CustomerRules.Validate(model);if(errors.Count>0)return Results.BadRequest(new{errors});
        var groups=p.Groups.Select(g=>g.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();var phone=CustomerRules.NormalizePhone(p.Phone);
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        var args=new (string,object)[]{("b",s.Business),("br",s.Branch),("id",p.Id),("name",model.Name),("phone",phone),("email",model.Email),("address",model.Address),("notes",model.Notes),("groups",groups),("allow",p.AllowMessages),("active",p.Active),("revision",p.Revision)};
        var sql=update?"UPDATE customers SET name=@name,phone=@phone,email=@email,address=@address,notes=@notes,group_names=@groups,allow_messages=@allow,active=@active,revision=revision+1,updated_at=now() WHERE business_id=@b AND branch_id=@br AND id=@id AND revision=@revision":"INSERT INTO customers(business_id,branch_id,id,name,phone,email,address,notes,group_names,allow_messages,active) VALUES(@b,@br,@id,@name,@phone,@email,@address,@notes,@groups,@allow,@active)";
        if(await Db.Execute(c,t,sql,ct,args)!=1)return Results.Conflict(new{error="Record missing in this branch or revision changed."});
        await Db.Audit(c,t,s,update?"customer.update":"customer.create",p.Id,ct);var row=(await Db.Read(c,t,$"SELECT {CustomerFields} FROM customers WHERE business_id=@b AND branch_id=@br AND id=@id",CustomerRow,ct,("b",s.Business),("br",s.Branch),("id",p.Id))).Single();await t.CommitAsync(ct);
        return update?Results.Ok(row):Results.Created($"/api/v1/customers/{p.Id}",row);
    }
}
