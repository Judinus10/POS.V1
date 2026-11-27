using Npgsql;
using Xpos.Application.Security;
namespace Xpos.Api;
internal sealed record BranchInput(Guid Id,string? Name);
internal sealed record DeviceInput(Guid Id,string? Name);
internal sealed record UserInput(Guid Id,string? Username,string? Password,string? Role);
internal static class Provision
{
    internal static async Task Bootstrap(NpgsqlDataSource ds)
    {
        string Get(string name,int max){var v=Environment.GetEnvironmentVariable(name)?.Trim();if(string.IsNullOrWhiteSpace(v)||v.Length>max)throw new InvalidOperationException($"Set {name} (maximum {max} characters).");return v;}
        var name=Get("XPOS_BOOTSTRAP_BUSINESS",150);var branch=Get("XPOS_BOOTSTRAP_BRANCH",150);var device=Get("XPOS_BOOTSTRAP_DEVICE",100);var username=Get("XPOS_BOOTSTRAP_USERNAME",80);var plan=Get("XPOS_BOOTSTRAP_PLAN",20);var password=Environment.GetEnvironmentVariable("XPOS_BOOTSTRAP_PASSWORD");
        if(!Auth.GoodPassword(password)||plan is not ("Business" or "Advanced"))throw new InvalidOperationException("Use Business or Advanced and a 12–128 character password.");
        var b=Guid.NewGuid();var br=Guid.NewGuid();var d=Guid.NewGuid();var u=Guid.NewGuid();var ct=CancellationToken.None;
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        await Db.Execute(c,t,"INSERT INTO businesses(id,name,plan) VALUES(@b,@name,@plan)",ct,("b",b),("name",name),("plan",plan));
        await Db.Execute(c,t,"INSERT INTO branches(business_id,id,name) VALUES(@b,@br,@name)",ct,("b",b),("br",br),("name",branch));
        await Db.Execute(c,t,"INSERT INTO devices(business_id,branch_id,id,name) VALUES(@b,@br,@d,@name)",ct,("b",b),("br",br),("d",d),("name",device));
        await AddUser(c,t,b,br,u,username,password!,UserRole.Owner,ct);
        await Db.Audit(c,t,new Scope(b,br,d,u,Guid.Empty,username,UserRole.Owner,plan),"business.bootstrap",b,ct);
        await t.CommitAsync(ct);Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{businessId=b,branchId=br,deviceId=d,userId=u,username,plan}));
    }
    internal static async Task<IResult> Branches(HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Auth.Current(h);await using var c=await ds.OpenConnectionAsync(ct);
        var rows=await Db.Read(c,null,"SELECT br.id,br.name,br.active FROM branches br JOIN user_branches m ON m.business_id=br.business_id AND m.branch_id=br.id WHERE br.business_id=@b AND m.user_id=@u ORDER BY br.id",r=>new{id=r.GetGuid(0),name=r.GetString(1),active=r.GetBoolean(2)},ct,("b",s.Business),("u",s.User));return Results.Ok(rows);
    }
    internal static async Task<IResult> CreateBranch(BranchInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Auth.Current(h);if(s.Role!=UserRole.Owner||s.Plan!="Advanced")return Results.Forbid();if(input.Id==Guid.Empty||!ValidName(input.Name,150))return Results.BadRequest();
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        await Db.Execute(c,t,"INSERT INTO branches(business_id,id,name) VALUES(@b,@br,@name)",ct,("b",s.Business),("br",input.Id),("name",input.Name!.Trim()));
        await Db.Execute(c,t,"INSERT INTO user_branches(business_id,user_id,branch_id) VALUES(@b,@u,@br)",ct,("b",s.Business),("u",s.User),("br",input.Id));await Db.Audit(c,t,s,"branch.create",input.Id,ct);await t.CommitAsync(ct);return Results.Created("/api/v1/branches",new{id=input.Id,name=input.Name.Trim()});
    }
    internal static async Task<IResult> Devices(HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {var s=Auth.Current(h);if(!s.Allows(Permission.Settings))return Results.Forbid();await using var c=await ds.OpenConnectionAsync(ct);return Results.Ok(await Db.Read(c,null,"SELECT id,name,active FROM devices WHERE business_id=@b AND branch_id=@br ORDER BY id",r=>new{id=r.GetGuid(0),name=r.GetString(1),active=r.GetBoolean(2)},ct,("b",s.Business),("br",s.Branch)));}
    internal static async Task<IResult> CreateDevice(Guid branchId,DeviceInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Auth.Current(h);if(s.Role!=UserRole.Owner)return Results.Forbid();if(input.Id==Guid.Empty||!ValidName(input.Name,100))return Results.BadRequest();
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        var n=await Db.Execute(c,t,"INSERT INTO devices(business_id,branch_id,id,name) SELECT @b,@br,@d,@name FROM user_branches m JOIN branches br ON br.business_id=m.business_id AND br.id=m.branch_id WHERE m.business_id=@b AND m.user_id=@u AND m.branch_id=@br AND br.active",ct,("b",s.Business),("br",branchId),("d",input.Id),("name",input.Name!.Trim()),("u",s.User));
        if(n!=1)return Results.NotFound();await Db.Audit(c,t,s,"device.create",input.Id,ct);await t.CommitAsync(ct);return Results.Created("/api/v1/devices",new{id=input.Id,branchId,name=input.Name.Trim()});
    }
    internal static async Task<IResult> CreateUser(UserInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Auth.Current(h);if(!s.Allows(Permission.ManageUsers))return Results.Forbid();if(input.Id==Guid.Empty||!ValidName(input.Username,80)||!Auth.GoodPassword(input.Password)||!Enum.TryParse<UserRole>(input.Role,false,out var role)||!Enum.IsDefined(role)||role==UserRole.Owner||input.Role!=role.ToString())return Results.BadRequest(new{error="Invalid user or role."});
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);await AddUser(c,t,s.Business,s.Branch,input.Id,input.Username!.Trim(),input.Password!,role,ct);await Db.Audit(c,t,s,"user.create",input.Id,ct);await t.CommitAsync(ct);return Results.Created("/api/v1/users",new{id=input.Id,username=input.Username.Trim(),role=role.ToString()});
    }
    internal static async Task<IResult> Users(HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {var s=Auth.Current(h);if(!s.Allows(Permission.ManageUsers))return Results.Forbid();await using var c=await ds.OpenConnectionAsync(ct);return Results.Ok(await Db.Read(c,null,"SELECT u.id,u.username,u.role,u.active FROM users u JOIN user_branches m ON m.business_id=u.business_id AND m.user_id=u.id WHERE m.business_id=@b AND m.branch_id=@br ORDER BY u.id",r=>new{id=r.GetGuid(0),username=r.GetString(1),role=r.GetString(2),active=r.GetBoolean(3)},ct,("b",s.Business),("br",s.Branch)));}
    internal static async Task<IResult> DisableUser(Guid id,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Auth.Current(h);if(!s.Allows(Permission.ManageUsers))return Results.Forbid();await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        if(await Db.Execute(c,t,"UPDATE users u SET active=false WHERE u.business_id=@b AND u.id=@id AND u.role<>'Owner' AND EXISTS(SELECT 1 FROM user_branches m WHERE m.business_id=u.business_id AND m.user_id=u.id AND m.branch_id=@br)",ct,("b",s.Business),("id",id),("br",s.Branch))!=1)return Results.NotFound();
        await Db.Execute(c,t,"UPDATE sessions SET revoked=true WHERE business_id=@b AND user_id=@id",ct,("b",s.Business),("id",id));await Db.Audit(c,t,s,"user.disable",id,ct);await t.CommitAsync(ct);return Results.NoContent();
    }
    private static bool ValidName(string? s,int max)=>s!=null&&s.Trim().Length>0&&s.Length<=max;
    private static async Task AddUser(NpgsqlConnection c,NpgsqlTransaction t,Guid b,Guid br,Guid id,string username,string password,UserRole role,CancellationToken ct)
    {
        await Db.Execute(c,t,"INSERT INTO users(business_id,id,username,username_key,password_hash,role) VALUES(@b,@id,@name,@key,@hash,@role)",ct,("b",b),("id",id),("name",username),("key",Auth.UserKey(username)),("hash",Auth.Hash(username,password)),("role",role.ToString()));
        await Db.Execute(c,t,"INSERT INTO user_branches(business_id,user_id,branch_id) VALUES(@b,@id,@br)",ct,("b",b),("id",id),("br",br));
    }
}
