using System.Data;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Xpos.Application.Security;

namespace Xpos.Infrastructure.Security;

// Local-only security store. Independent schema; Phase 1 EF migrations are unchanged.
public sealed class LocalAuthentication
{
    private const int Iterations = 600_000;
    private readonly string connectionString;
    private readonly object gate = new();
    private LocalIdentity? session;
    private static readonly byte[] DummySalt = new byte[32];
    public LocalIdentity? Current { get { lock (gate) return session; } }
    public string DatabasePath { get; }

    public LocalAuthentication(string directory)
    {
        Directory.CreateDirectory(directory);
        DatabasePath = Path.Combine(directory, "security.sqlite3");
        connectionString = new SqliteConnectionStringBuilder { DataSource = DatabasePath, ForeignKeys = true, DefaultTimeout = 15 }.ToString();
        using var c = Open();
        using var tx = c.BeginTransaction(IsolationLevel.Serializable);
        Execute(c, tx, """
            CREATE TABLE IF NOT EXISTS shop_identity (id INTEGER PRIMARY KEY CHECK(id=1), business_id TEXT NOT NULL, business_name TEXT NOT NULL, branch_id TEXT NOT NULL, branch_name TEXT NOT NULL, device_id TEXT NOT NULL, device_name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS users (id TEXT PRIMARY KEY, username TEXT NOT NULL UNIQUE COLLATE NOCASE, role TEXT NOT NULL CHECK(role IN ('Owner','Administrator','BranchManager','Manager','Cashier')), password_hash TEXT NOT NULL, active INTEGER NOT NULL CHECK(active IN (0,1)), must_change INTEGER NOT NULL CHECK(must_change IN (0,1)), failures INTEGER NOT NULL DEFAULT 0, locked_until INTEGER NOT NULL DEFAULT 0);
            CREATE UNIQUE INDEX IF NOT EXISTS one_owner ON users(role) WHERE role='Owner';
            CREATE TABLE IF NOT EXISTS owner_recovery (id INTEGER PRIMARY KEY CHECK(id=1), code_hash TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS security_audit (id INTEGER PRIMARY KEY AUTOINCREMENT, at_utc TEXT NOT NULL, actor TEXT NOT NULL, action TEXT NOT NULL, target TEXT NOT NULL, outcome TEXT NOT NULL);
            """);
        tx.Commit();
    }
    private SqliteConnection Open() { var c = new SqliteConnection(connectionString); c.Open(); return c; }
    private static SqliteCommand Command(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object Value)[] args)
    {
        var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }
    private static int Execute(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object Value)[] args)
    { using var cmd = Command(c, tx, sql, args); return cmd.ExecuteNonQuery(); }
    private static ShopIdentity? ReadShop(SqliteConnection c, SqliteTransaction? tx)
    {
        using var cmd = Command(c, tx, "SELECT business_id,business_name,branch_id,branch_name,device_id,device_name FROM shop_identity WHERE id=1");
        using var r = cmd.ExecuteReader(); return r.Read() ? new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5)) : null;
    }
    public bool NeedsSetup { get { using var c = Open(); return ReadShop(c, null) == null; } }
    public ShopIdentity Shop { get { using var c = Open(); return ReadShop(c, null) ?? throw new InvalidOperationException("Complete shop setup first."); } }
    private static string Id() => Guid.NewGuid().ToString("N");
    private static string Required(string value, string label)
    { value = value.Trim(); if (value.Length is < 1 or > 100) throw new InvalidOperationException($"Enter a valid {label} (1–100 characters)."); return value; }
    private static string Username(string value)
    { value = value.Trim(); if (!Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9._-]{2,39}\z")) throw new InvalidOperationException("Username must contain 3–40 letters, digits, dots, underscores or hyphens."); return value; }
    private static void ValidatePassword(string password)
    { if (password.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(password)) throw new InvalidOperationException("Use a password of 12–128 characters."); }
    private static string Hash(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(32);
        var hash = Rfc2898DeriveBytes.Pbkdf2(secret, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"{Iterations}:{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }
    private static bool Verify(string secret, string? stored)
    {
        if (secret.Length > 256) return false;
        if (stored == null) { _ = Rfc2898DeriveBytes.Pbkdf2(secret, DummySalt, Iterations, HashAlgorithmName.SHA256, 32); return false; }
        var parts = stored.Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations) || iterations != Iterations) throw new InvalidOperationException("Invalid credential record.");
        var salt = Convert.FromBase64String(parts[1]); var expected = Convert.FromBase64String(parts[2]);
        if (salt.Length != 32 || expected.Length != 32) throw new InvalidOperationException("Invalid credential record.");
        return CryptographicOperations.FixedTimeEquals(expected, Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, 32));
    }
    private static void Audit(SqliteConnection c, SqliteTransaction tx, string actor, string action, string target, string outcome = "Success") =>
        Execute(c, tx, "INSERT INTO security_audit(at_utc,actor,action,target,outcome) VALUES($at,$actor,$action,$target,$outcome)", ("$at",DateTimeOffset.UtcNow.ToString("O")),("$actor",actor),("$action",action),("$target",target),("$outcome",outcome));
    private static string RecoveryCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public string Setup(string business, string branch, string device, string username, string password)
    {
        lock(gate)
        {
            business=Required(business,"business name"); branch=Required(branch,"branch name"); device=Required(device,"device name"); username=Username(username); ValidatePassword(password);
            using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable);
            if(ReadShop(c,tx)!=null) throw new InvalidOperationException("Shop setup has already been completed.");
            var userId=Id(); var recovery=RecoveryCode();
            Execute(c,tx,"INSERT INTO shop_identity VALUES(1,$businessId,$business,'local',$branch,$deviceId,$device)", ("$businessId",Id()),("$business",business),("$branch",branch),("$deviceId",Id()),("$device",device));
            InsertUser(c,tx,userId,username,UserRole.Owner,password,false);
            Execute(c,tx,"INSERT INTO owner_recovery VALUES(1,$hash)",("$hash",Hash(recovery)));
            Audit(c,tx,username,"ShopSetup",userId); tx.Commit(); return recovery;
        }
    }
    private static void InsertUser(SqliteConnection c,SqliteTransaction tx,string id,string username,UserRole role,string password,bool mustChange) =>
        Execute(c,tx,"INSERT INTO users(id,username,role,password_hash,active,must_change) VALUES($id,$name,$role,$hash,1,$change)", ("$id",id),("$name",username),("$role",role.ToString()),("$hash",Hash(password)),("$change",mustChange?1:0));
    private sealed record Account(string Id,string Username,UserRole Role,string Hash,bool Active,bool MustChange,int Failures,long LockedUntil);
    private static Account? Find(SqliteConnection c,SqliteTransaction tx,string username)
    {
        using var cmd=Command(c,tx,"SELECT id,username,role,password_hash,active,must_change,failures,locked_until FROM users WHERE username=$name COLLATE NOCASE",("$name",username)); using var r=cmd.ExecuteReader();
        return r.Read()? new(r.GetString(0),r.GetString(1),Enum.Parse<UserRole>(r.GetString(2)),r.GetString(3),r.GetBoolean(4),r.GetBoolean(5),r.GetInt32(6),r.GetInt64(7)):null;
    }
    public bool SignIn(string username,string password)
    {
        lock(gate)
        {
            if(session!=null) throw new InvalidOperationException("Sign out before starting another session.");
            username=username.Trim(); if(username.Length>40||password.Length>128) return false;
            using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable);
            var shop=ReadShop(c,tx)??throw new InvalidOperationException("Complete shop setup first.");
            var a=Find(c,tx,username); var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(); var verified=Verify(password,a?.Hash);
            if(a==null||!a.Active||a.LockedUntil>now||!verified)
            {
                if(a is { Active:true } && a.LockedUntil<=now)
                {
                    var count=(a.LockedUntil!=0?0:a.Failures)+1; var until=count>=5?now+300:0;
                    Execute(c,tx,"UPDATE users SET failures=$n,locked_until=$until WHERE id=$id",("$n",count),("$until",until),("$id",a.Id));
                }
                Audit(c,tx,a?.Username??"unknown","SignIn",a?.Id??"unknown","Denied"); tx.Commit(); return false;
            }
            Execute(c,tx,"UPDATE users SET failures=0,locked_until=0 WHERE id=$id",("$id",a.Id)); Audit(c,tx,a.Username,"SignIn",a.Id); tx.Commit();
            session=new(a.Id,a.Username,a.Role,shop.BusinessId,shop.BranchId,shop.DeviceId,a.MustChange); return true;
        }
    }
    public void SignOut()
    {
        lock(gate)
        {
            var a=session; session=null; if(a==null) return;
            using var c=Open(); using var tx=c.BeginTransaction(); Audit(c,tx,a.Username,"SignOut",a.Id); tx.Commit();
        }
    }
    private LocalIdentity Owner() => session is { Role:UserRole.Owner, MustChangePassword:false } a ? a : throw new InvalidOperationException("Only the owner may manage local accounts.");
    public UserSummary[] Users()
    {
        lock(gate) { _=Owner(); using var c=Open(); using var cmd=Command(c,null,"SELECT id,username,role,active,must_change FROM users ORDER BY username"); using var r=cmd.ExecuteReader(); var result=new List<UserSummary>(); while(r.Read()) result.Add(new(r.GetString(0),r.GetString(1),Enum.Parse<UserRole>(r.GetString(2)),r.GetBoolean(3),r.GetBoolean(4))); return result.ToArray(); }
    }
    public void CreateUser(string username,UserRole role,string password)
    {
        lock(gate) { var owner=Owner(); if(role==UserRole.Owner||!Enum.IsDefined(role)) throw new InvalidOperationException("Choose a non-owner role."); username=Username(username); ValidatePassword(password); using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable); if(Find(c,tx,username)!=null) throw new InvalidOperationException("Username already exists."); var id=Id(); InsertUser(c,tx,id,username,role,password,true); Audit(c,tx,owner.Username,"CreateUser",id); tx.Commit(); }
    }
    public void SetActive(string username,bool active)
    {
        lock(gate) { var owner=Owner(); using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable); var a=Find(c,tx,username)??throw new InvalidOperationException("Account not found."); if(a.Role==UserRole.Owner) throw new InvalidOperationException("The owner cannot be disabled."); Execute(c,tx,"UPDATE users SET active=$active WHERE id=$id",("$active",active?1:0),("$id",a.Id)); Audit(c,tx,owner.Username,active?"EnableUser":"DisableUser",a.Id); tx.Commit(); }
    }
    public void ResetUser(string username,string password)
    {
        lock(gate) { var owner=Owner(); ValidatePassword(password); using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable); var a=Find(c,tx,username)??throw new InvalidOperationException("Account not found."); if(a.Role==UserRole.Owner) throw new InvalidOperationException("Use owner recovery or change your own password."); UpdatePassword(c,tx,a.Id,password,true); Audit(c,tx,owner.Username,"ResetPassword",a.Id); tx.Commit(); }
    }
    private static void UpdatePassword(SqliteConnection c,SqliteTransaction tx,string id,string password,bool mustChange) => Execute(c,tx,"UPDATE users SET password_hash=$hash,must_change=$change,failures=0,locked_until=0 WHERE id=$id",("$hash",Hash(password)),("$change",mustChange?1:0),("$id",id));
    public void ChangePassword(string oldPassword,string newPassword)
    {
        lock(gate) { var user=session??throw new InvalidOperationException("Sign in first."); ValidatePassword(newPassword); if(oldPassword==newPassword) throw new InvalidOperationException("Choose a different password."); using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable); var a=Find(c,tx,user.Username)??throw new InvalidOperationException("Account not found."); if(!Verify(oldPassword,a.Hash)) { Audit(c,tx,user.Username,"ChangePassword",user.Id,"Denied"); tx.Commit(); throw new InvalidOperationException("Current password is incorrect."); } UpdatePassword(c,tx,user.Id,newPassword,false); Audit(c,tx,user.Username,"ChangePassword",user.Id); tx.Commit(); session=user with { MustChangePassword=false }; }
    }
    public string RecoverOwner(string code,string password)
    {
        lock(gate)
        {
            if(session!=null) throw new InvalidOperationException("Sign out before using recovery."); ValidatePassword(password); code=code.Trim().ToUpperInvariant();
            using var c=Open(); using var tx=c.BeginTransaction(IsolationLevel.Serializable);
            string? hash; using(var cmd=Command(c,tx,"SELECT code_hash FROM owner_recovery WHERE id=1")) hash=cmd.ExecuteScalar() as string;
            if(!Verify(code,hash)) { Audit(c,tx,"unknown","OwnerRecovery","owner","Denied"); tx.Commit(); throw new InvalidOperationException("Recovery code is incorrect."); }
            string id; using(var cmd=Command(c,tx,"SELECT id FROM users WHERE role='Owner'")) id=(string?)cmd.ExecuteScalar()??throw new InvalidOperationException("Owner account missing.");
            var next=RecoveryCode(); UpdatePassword(c,tx,id,password,false); Execute(c,tx,"UPDATE owner_recovery SET code_hash=$hash WHERE id=1",("$hash",Hash(next))); Audit(c,tx,"owner","OwnerRecovery",id); tx.Commit(); return next;
        }
    }
}
