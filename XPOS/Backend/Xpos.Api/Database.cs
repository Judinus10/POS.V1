using Npgsql;
using NpgsqlTypes;
namespace Xpos.Api;

internal static class Db
{
    internal static NpgsqlCommand Command(NpgsqlConnection c, NpgsqlTransaction? t, string sql, params (string Name, object Value)[] args)
    {
        var cmd = new NpgsqlCommand(sql,c,t);
        foreach(var (name,value) in args) cmd.Parameters.AddWithValue(name,value);
        return cmd;
    }
    internal static async Task<int> Execute(NpgsqlConnection c,NpgsqlTransaction? t,string sql,CancellationToken ct,params (string,object)[] args)
    { await using var cmd=Command(c,t,sql,args); return await cmd.ExecuteNonQueryAsync(ct); }
    internal static async Task<List<T>> Read<T>(NpgsqlConnection c,NpgsqlTransaction? t,string sql,Func<NpgsqlDataReader,T> read,CancellationToken ct,params (string,object)[] args)
    { await using var cmd=Command(c,t,sql,args); await using var r=await cmd.ExecuteReaderAsync(ct); var rows=new List<T>(); while(await r.ReadAsync(ct)) rows.Add(read(r)); return rows; }
    internal static async Task Initialize(NpgsqlDataSource ds,CancellationToken ct)
    {
        await using var c=await ds.OpenConnectionAsync(ct); await using var t=await c.BeginTransactionAsync(ct);
        await Execute(c,t,"SELECT pg_advisory_xact_lock(83712013)",ct);
        await Execute(c,t,"CREATE TABLE IF NOT EXISTS xpos_schema(version integer PRIMARY KEY, installed_at timestamptz NOT NULL DEFAULT now())",ct);
        var versions=await Read(c,t,"SELECT version FROM xpos_schema",r=>r.GetInt32(0),ct);
        if(versions.Any(v=>v!=1)) throw new InvalidOperationException("Unsupported central database schema version.");
        if(versions.Count==0)
        {
            using var stream=typeof(Db).Assembly.GetManifestResourceStream("Xpos.Api.Schema.sql") ?? throw new InvalidOperationException("Missing schema resource.");
            using var reader=new StreamReader(stream);
            await Execute(c,t,await reader.ReadToEndAsync(ct),ct);
        }
        await t.CommitAsync(ct);
    }
    internal static Task<int> Audit(NpgsqlConnection c,NpgsqlTransaction t,Scope s,string action,Guid target,CancellationToken ct)=>Execute(c,t,
        "INSERT INTO api_audit(id,business_id,branch_id,user_id,device_id,action,target_id) VALUES(@id,@b,@br,@u,@d,@action,@target)",ct,
        ("id",Guid.NewGuid()),("b",s.Business), ("br",s.Branch),("u",s.User),("d",s.Device),("action",action),("target",target));
}
