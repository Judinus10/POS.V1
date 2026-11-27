using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Xpos.Application.Security;
namespace Xpos.Api;

internal sealed record Scope(Guid Business,Guid Branch,Guid Device,Guid User,Guid Session,string Username,UserRole Role,string Plan)
{
    public bool Allows(Permission p)=>AccessPolicy.Allows(new LocalIdentity(User.ToString(),Username,Role,Business.ToString(),Branch.ToString(),Device.ToString(),false),p);
}
internal sealed record LoginRequest(Guid BusinessId,Guid BranchId,Guid DeviceId,string? Username,string? Password);
internal sealed record PasswordInput(string? CurrentPassword,string? NewPassword);
internal sealed record JwtSettings(string Issuer,string Audience,SymmetricSecurityKey Key);
internal sealed record Account(Guid Id,string Username,string Hash,UserRole Role,string Plan);
internal static class Auth
{
    private static readonly PasswordHasher<string> Hasher=new(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions{IterationCount=210000}));
    private static readonly string DummyHash=Hasher.HashPassword("dummy",Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
    internal static string Hash(string username,string password)=>Hasher.HashPassword(username,password);
    internal static bool GoodPassword(string? password)=>password is {Length:>=12 and <=128};
    internal static string UserKey(string value)=>value.Trim().ToUpperInvariant();
    internal static async Task<IResult> Login(LoginRequest req,NpgsqlDataSource ds,JwtSettings jwt,CancellationToken ct)
    {
        if(req.BusinessId==Guid.Empty||req.BranchId==Guid.Empty||req.DeviceId==Guid.Empty||req.Username is not {Length:>=1 and <=80}||req.Password is not {Length:>=1 and <=128}) return Results.BadRequest(new{error="Invalid login input."});
        await using var c=await ds.OpenConnectionAsync(ct);
        await using var t=await c.BeginTransactionAsync(ct);
        var account=(await Db.Read(c,t,"""
          SELECT u.id,u.username,u.password_hash,u.role,b.plan FROM users u JOIN businesses b ON b.id=u.business_id
          JOIN user_branches m ON m.business_id=u.business_id AND m.user_id=u.id
          JOIN branches br ON br.business_id=m.business_id AND br.id=m.branch_id
          JOIN devices d ON d.business_id=br.business_id AND d.branch_id=br.id
          WHERE u.business_id=@b AND m.branch_id=@br AND d.id=@d AND u.username_key=@name AND u.active AND br.active AND d.active FOR UPDATE OF u
          """,r=>new Account(r.GetGuid(0),r.GetString(1),r.GetString(2),Enum.Parse<UserRole>(r.GetString(3)),r.GetString(4)),ct,
          ("b",req.BusinessId),("br",req.BranchId),("d",req.DeviceId),("name",UserKey(req.Username)))).SingleOrDefault();
        var check=Hasher.VerifyHashedPassword(account?.Username??"dummy",account?.Hash??DummyHash,req.Password);
        if(account==null||check==PasswordVerificationResult.Failed) return Results.Unauthorized();
        var now=DateTimeOffset.UtcNow; var expires=now.AddMinutes(30); var session=Guid.NewGuid();
        var s=new Scope(req.BusinessId,req.BranchId,req.DeviceId,account.Id,session,account.Username,account.Role,account.Plan);
        await Db.Execute(c,t,"INSERT INTO sessions(business_id,user_id,branch_id,device_id,id,expires_at) VALUES(@b,@u,@br,@d,@s,@expires)",ct,
            ("b",s.Business),("u",s.User),("br",s.Branch),("d",s.Device),("s",session),("expires",expires));
        await Db.Audit(c,t,s,"login",session,ct); await t.CommitAsync(ct);
        var claims=new[]{new Claim("sub",s.User.ToString()),new Claim("sid",session.ToString()),new Claim("business",s.Business.ToString()),new Claim("branch",s.Branch.ToString()),new Claim("device",s.Device.ToString())};
        var token=new JwtSecurityToken(jwt.Issuer,jwt.Audience,claims,now.UtcDateTime,expires.UtcDateTime,new SigningCredentials(jwt.Key,SecurityAlgorithms.HmacSha256));
        return Results.Ok(new{accessToken=new JwtSecurityTokenHandler().WriteToken(token),tokenType="Bearer",expiresAt=expires,role=s.Role.ToString(),plan=s.Plan});
    }
    internal static async Task<Scope?> Resolve(HttpContext http,NpgsqlDataSource ds,CancellationToken ct)
    {
        Guid Get(string key)=>Guid.TryParse(http.User.FindFirstValue(key),out var id)?id:Guid.Empty;
        var b=Get("business");var br=Get("branch");var d=Get("device");var u=Get("sub");var s=Get("sid");
        if(new[]{b,br,d,u,s}.Contains(Guid.Empty)) return null;
        await using var c=await ds.OpenConnectionAsync(ct);
        return (await Db.Read(c,null,"""
           SELECT u.username,u.role,b.plan FROM sessions s JOIN users u ON u.business_id=s.business_id AND u.id=s.user_id
           JOIN businesses b ON b.id=s.business_id JOIN branches br ON br.business_id=s.business_id AND br.id=s.branch_id
           JOIN devices d ON d.business_id=s.business_id AND d.branch_id=s.branch_id AND d.id=s.device_id
           WHERE s.business_id=@b AND s.branch_id=@br AND s.device_id=@d AND s.user_id=@u AND s.id=@s AND NOT s.revoked AND s.expires_at>now() AND u.active AND br.active AND d.active
           """,r=>new Scope(b,br,d,u,s,r.GetString(0),Enum.Parse<UserRole>(r.GetString(1)),r.GetString(2)),ct,("b",b),("br",br),("d",d),("u",u),("s",s))).SingleOrDefault();
    }
    internal static async Task<IResult> ChangePassword(PasswordInput input,HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {
        var s=Current(h); if(input.CurrentPassword is not {Length:>=1 and <=128}||!GoodPassword(input.NewPassword)||input.CurrentPassword==input.NewPassword)return Results.BadRequest(new{error="Provide a different password of 12–128 characters."});
        await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
        var hash=(await Db.Read(c,t,"SELECT password_hash FROM users WHERE business_id=@b AND id=@u AND active FOR UPDATE",r=>r.GetString(0),ct,("b",s.Business),("u",s.User))).SingleOrDefault();
        if(hash==null||Hasher.VerifyHashedPassword(s.Username,hash,input.CurrentPassword)==PasswordVerificationResult.Failed)return Results.Unauthorized();
        await Db.Execute(c,t,"UPDATE users SET password_hash=@hash WHERE business_id=@b AND id=@u",ct,("hash",Hash(s.Username,input.NewPassword!)),("b",s.Business),("u",s.User));
        await Db.Execute(c,t,"UPDATE sessions SET revoked=true WHERE business_id=@b AND user_id=@u",ct,("b",s.Business),("u",s.User));
        await Db.Audit(c,t,s,"password.change",s.User,ct);await t.CommitAsync(ct);return Results.NoContent();
    }
    internal static Scope Current(HttpContext h)=>(Scope)h.Items[typeof(Scope)]!;
    internal static async Task<IResult> Logout(HttpContext h,NpgsqlDataSource ds,CancellationToken ct)
    {var s=Current(h);await using var c=await ds.OpenConnectionAsync(ct);await using var t=await c.BeginTransactionAsync(ct);
      await Db.Execute(c,t,"UPDATE sessions SET revoked=true WHERE business_id=@b AND id=@s",ct,("b",s.Business),("s",s.Session)); await Db.Audit(c,t,s,"logout",s.Session,ct);await t.CommitAsync(ct);return Results.NoContent();}
}
