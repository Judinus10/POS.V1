using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Xpos.Api;

var command=args.Length==1 && args[0] is ("--bootstrap" or "--migrate");
var builder=WebApplication.CreateBuilder(command?Array.Empty<string>():args);
var connection=builder.Configuration.GetConnectionString("Central") ?? throw new InvalidOperationException("Set ConnectionStrings__Central.");
var connectionOptions=new NpgsqlConnectionStringBuilder(connection) { IncludeErrorDetail=false, LogParameters=false };
var ds=NpgsqlDataSource.Create(connectionOptions.ConnectionString);
// Provisioning is an explicit trusted-server command, never a public HTTP endpoint.
if(command)
{
    await using var owned=ds;
    await Db.Initialize(ds,CancellationToken.None);
    if(args[0]=="--bootstrap")await Provision.Bootstrap(ds);
    else Console.WriteLine("Central schema initialized.");
    return;
}
var rawKey=builder.Configuration["Jwt:SigningKey"] ?? throw new InvalidOperationException("Set Jwt__SigningKey to a base64 encoded random key.");
byte[] keyBytes=Convert.FromBase64String(rawKey);
if(keyBytes.Length<32)throw new InvalidOperationException("JWT key must contain at least 32 random bytes.");
var jwt=new JwtSettings("XPOS.Central","XPOS.Devices",new SymmetricSecurityKey(keyBytes));
builder.Services.AddSingleton(ds);builder.Services.AddSingleton(jwt);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>
{
    o.MapInboundClaims=false;o.TokenValidationParameters=new TokenValidationParameters{ValidateIssuer=true,ValidIssuer=jwt.Issuer,ValidateAudience=true,ValidAudience=jwt.Audience,ValidateIssuerSigningKey=true,IssuerSigningKey=jwt.Key,ValidateLifetime=true,RequireExpirationTime=true,RequireSignedTokens=true,ValidAlgorithms=new[]{SecurityAlgorithms.HmacSha256},ClockSkew=TimeSpan.Zero};
});
builder.Services.AddAuthorization();builder.Services.AddOpenApi();builder.Services.AddProblemDetails();
builder.WebHost.ConfigureKestrel(o=>o.Limits.MaxRequestBodySize=256*1024);
builder.Services.AddRateLimiter(o=>{
    o.RejectionStatusCode=429;
    o.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(h=>RateLimitPartition.GetFixedWindowLimiter(h.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new FixedWindowRateLimiterOptions{PermitLimit=300,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    o.AddPolicy("login",h=>RateLimitPartition.GetFixedWindowLimiter(h.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new FixedWindowRateLimiterOptions{PermitLimit=10,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
});
var app=builder.Build();
// Production starts only after an explicit migration. No automatic desktop migration/import.
await using(var c=await ds.OpenConnectionAsync())
{
    var versions=await Db.Read(c,null,"SELECT version FROM xpos_schema",r=>r.GetInt32(0),CancellationToken.None);
    if(versions.Count!=1||versions[0]!=1)throw new InvalidOperationException("Run the central migration command first.");
}
app.UseExceptionHandler(handler=>handler.Run(async h=>{
    var ex=h.Features.Get<IExceptionHandlerFeature>()?.Error;
    var status=ex switch{PostgresException p when p.SqlState==PostgresErrorCodes.UniqueViolation=>409,PostgresException p when p.SqlState==PostgresErrorCodes.CheckViolation||p.SqlState==PostgresErrorCodes.ForeignKeyViolation=>400,BadHttpRequestException bad=>bad.StatusCode,NpgsqlException=>503,_=>500};
    await Results.Problem(statusCode:status,title:status switch{409=>"Duplicate identifier or record",400=>"Invalid data",503=>"Central database unavailable",_=>"Request failed"}).ExecuteAsync(h);
}));
app.Use(async(h,next)=>{
    // Development exception is limited to direct loopback connections. For production configure Kestrel HTTPS.
    if(!h.Request.IsHttps&&!(app.Environment.IsDevelopment()&&h.Connection.RemoteIpAddress is IPAddress ip&&IPAddress.IsLoopback(ip)))
    {await Results.Problem(statusCode:400,title:"HTTPS required").ExecuteAsync(h);return;}
    h.Response.Headers["Cache-Control"]="no-store";
    await next();
});
app.UseRouting();app.UseRateLimiter();app.UseAuthentication();app.UseAuthorization();
if(app.Environment.IsDevelopment())app.MapOpenApi();
app.MapGet("/health/live",()=>Results.Ok(new{status="alive"}));
app.MapGet("/health/ready",async (NpgsqlDataSource data,CancellationToken ct)=>{
    await using var c=await data.OpenConnectionAsync(ct);var versions=await Db.Read(c,null,"SELECT version FROM xpos_schema",r=>r.GetInt32(0),ct);return versions.Count==1&&versions[0]==1?Results.Ok(new{status="ready"}):Results.StatusCode(503);
});
var api=app.MapGroup("/api/v1");
api.MapPost("/auth/login",Auth.Login).RequireRateLimiting("login");
var secured=api.MapGroup("").RequireAuthorization();
secured.AddEndpointFilter(async (ctx,next)=>{
    var h=ctx.HttpContext;var scope=await Auth.Resolve(h,ds,h.RequestAborted);if(scope==null)return Results.Unauthorized();h.Items[typeof(Scope)]=scope;return await next(ctx);
});
secured.MapPost("/auth/logout",Auth.Logout);
secured.MapPost("/auth/change-password",Auth.ChangePassword).RequireRateLimiting("login");
secured.MapGet("/auth/me",(HttpContext h)=>{var s=Auth.Current(h);return Results.Ok(new{businessId=s.Business,branchId=s.Branch,deviceId=s.Device,userId=s.User,username=s.Username,role=s.Role.ToString(),plan=s.Plan});});
secured.MapGet("/branches",Provision.Branches);secured.MapPost("/branches",Provision.CreateBranch);
secured.MapGet("/devices",Provision.Devices);secured.MapPost("/branches/{branchId:guid}/devices",Provision.CreateDevice);
secured.MapGet("/users",Provision.Users);secured.MapPost("/users",Provision.CreateUser);secured.MapPost("/users/{id:guid}/disable",Provision.DisableUser);
secured.MapGet("/products",Catalog.Products);secured.MapGet("/products/{id:guid}",Catalog.GetProduct);secured.MapPost("/products",Catalog.CreateProduct);secured.MapPut("/products/{id:guid}",Catalog.UpdateProduct);
secured.MapGet("/customers",Catalog.Customers);secured.MapGet("/customers/{id:guid}",Catalog.GetCustomer);secured.MapPost("/customers",Catalog.CreateCustomer);secured.MapPut("/customers/{id:guid}",Catalog.UpdateCustomer);
await app.RunAsync();
