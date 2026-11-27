using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Xpos.Application.Security;
using Xpos.Application.Settings;
using Xpos.Infrastructure.Security;

namespace Xpos.Infrastructure.Recovery;

public sealed record BackupFile(string Name, long Length, string Sha256);
public sealed record BackupManifest(int Version, string Environment, string BusinessId, string DeviceId, DateTimeOffset CreatedUtc, BackupFile[] Files);
public sealed record BackupEvent(DateTimeOffset At, string Actor, string Action, string Outcome, string Reference);

// Calls must be serialized with POS activity (the desktop dispatcher + application instance lock).
// SQLite's online backup API includes committed WAL content. Never copy a live database file alone.
public sealed class BackupService(BackendEnvironment environment, LocalAuthentication auth)
{
    private static readonly string[] Databases = ["pos-data.sqlite3", "security.sqlite3"];
    private const string ManifestName = "manifest.json";
    private const long MaxTotal = 8L * 1024 * 1024 * 1024;
    private const int MaxFiles = 100_002;
    private string Root => environment.DirectoryPath;
    public string AutomaticFolder => Path.Combine(Root, "Backups", "Automatic");
    private string Pending => Path.Combine(Root, "restore-pending-v1");
    private string AuditPath => Path.Combine(Root, "backup-audit.jsonl");
    public bool RestorePending => Directory.Exists(Pending);

    private LocalIdentity Require(bool owner = false)
    {
        var identity = auth.Current;
        if (!AccessPolicy.Allows(identity, Permission.Settings) || owner && identity!.Role != UserRole.Owner)
            throw new InvalidOperationException(owner ? "Only the signed-in owner can restore business data." : "Backup administration requires an authorized operator.");
        if (RestorePending) throw new InvalidOperationException("A restore is pending. Close and restart XPOS before continuing.");
        return identity!;
    }
    public void Create(string destination)
    {
        var actor = Require();
        if (IsWithin(destination, AutomaticFolder)) throw new IOException("Choose a different folder; automatic retention manages this folder.");
        try { CreateCore(destination); Audit(actor.Username, "Manual backup", "Success", Path.GetFileName(destination)); }
        catch { Audit(actor.Username, "Manual backup", "Failed", ""); throw; }
    }
    public void Verify(string archive)
    {
        var actor = Require(); var stage = NewStage(Root);
        try { ExtractVerified(archive, stage, environment, auth.Shop); Audit(actor.Username, "Verify backup", "Success", Path.GetFileName(archive)); }
        catch { Audit(actor.Username, "Verify backup", "Failed", ""); throw; }
        finally { DeleteStage(stage); }
    }
    public void CheckLive()
    {
        var actor = Require();
        try { foreach(var db in Databases) CheckDatabase(Path.Combine(Root, db), db, full:true); Audit(actor.Username,"Database integrity","Success", ""); }
        catch { Audit(actor.Username,"Database integrity","Failed", ""); throw; }
    }
    public BackupEvent[] History()
    {
        Require();
        if (!File.Exists(AuditPath)) return [];
        return File.ReadLines(AuditPath).TakeLast(100).Select(line => { try { return JsonSerializer.Deserialize<BackupEvent>(line); } catch(JsonException) { return null; } }).OfType<BackupEvent>().Reverse().ToArray();
    }
    public DateTimeOffset? LastAutomatic()
    {
        if (!Directory.Exists(AutomaticFolder)) return null;
        return AutomaticFiles().Select(f => (DateTimeOffset?)f.At).FirstOrDefault();
    }
    public void RunAutomatic(PosPreferences saved, DateTimeOffset now)
    {
        if (auth.Current is null || auth.Current.MustChangePassword || RestorePending || !saved.Enabled("backup_auto")) return;
        var last = LastAutomatic();
        var interval = saved.Get("backup_frequency", "Daily") == "Weekly" ? TimeSpan.FromDays(7) : TimeSpan.FromDays(1);
        if (last.HasValue && now - last.Value < interval) return;
        Directory.CreateDirectory(AutomaticFolder);
        var destination = Path.Combine(AutomaticFolder, Name("auto", now));
        try
        {
            CreateCore(destination);
            Audit("SYSTEM", "Automatic backup", "Success", Path.GetFileName(destination));
            var keep = (int)Math.Clamp(saved.Number("backup_keep", 10), 1, 100);
            foreach (var old in AutomaticFiles().Skip(keep))
            {
                try { File.Delete(old.Path); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Audit("SYSTEM", "Retention", "Failed", Path.GetFileName(old.Path)); }
            }
        }
        catch { Audit("SYSTEM", "Automatic backup", "Failed", ""); throw; }
    }
    private (string Path, DateTimeOffset At)[] AutomaticFiles() => Directory.EnumerateFiles(AutomaticFolder, "xpos-auto-*.zip")
        .Select(p => (Path:p, Name:Path.GetFileNameWithoutExtension(p)))
        .Where(x => x.Name.Length == 61 && x.Name.StartsWith("xpos-auto-",StringComparison.Ordinal) && Guid.TryParseExact(x.Name[29..], "N", out _) && DateTimeOffset.TryParseExact(x.Name[10..28], "yyyyMMddTHHmmssfff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out _))
        .Select(x => (x.Path, At:DateTimeOffset.ParseExact(x.Name[10..28], "yyyyMMddTHHmmssfff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal)))
        .OrderByDescending(x => x.At).ToArray();
    private static string Name(string kind, DateTimeOffset at) => $"xpos-{kind}-{at.UtcDateTime:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.zip";

    private void CreateCore(string destination)
    {
        destination = Path.GetFullPath(destination);
        if (!destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || File.Exists(destination)) throw new IOException("Choose a new .zip backup filename.");
        if (IsWithin(destination, Path.Combine(Root,"ProductImages")) || IsWithin(destination, Pending)) throw new IOException("Choose a backup folder outside product images and restore staging.");
        var stage = NewStage(Root); var temp = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            foreach (var db in Databases)
            {
                Snapshot(Path.Combine(Root, db), Path.Combine(stage, db));
                CheckDatabase(Path.Combine(stage, db), db, full:true);
            }
            var identity = auth.Shop;
            CheckIdentity(Path.Combine(stage, Databases[1]), identity);
            var images = Path.Combine(Root, "ProductImages");
            if (Directory.Exists(images))
            {
                RejectLink(images);
                Directory.CreateDirectory(Path.Combine(stage,"ProductImages"));
                foreach(var file in Directory.EnumerateFiles(images))
                {
                    var name = "ProductImages/" + Path.GetFileName(file);
                    if (!Allowed(name)) throw new IOException("Unexpected product image filename. Review the ProductImages folder.");
                    RejectLink(file); File.Copy(file, LocalPath(stage,name));
                }
                if (Directory.EnumerateDirectories(images).Any()) throw new IOException("Unexpected nested product image folder.");
            }
            var records = Databases.Concat(Directory.Exists(Path.Combine(stage,"ProductImages")) ? Directory.EnumerateFiles(Path.Combine(stage,"ProductImages")).Select(p => "ProductImages/"+Path.GetFileName(p)) : Enumerable.Empty<string>()).Select(n => Describe(stage,n)).ToArray();
            CheckSizes(records);
            var manifest = new BackupManifest(1, environment.Name, identity.BusinessId, identity.DeviceId, DateTimeOffset.UtcNow, records);
            File.WriteAllText(Path.Combine(stage, ManifestName), JsonSerializer.Serialize(manifest));
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen:true))
                {
                    foreach(var record in records) zip.CreateEntryFromFile(LocalPath(stage, record.Name), record.Name, CompressionLevel.Fastest);
                    zip.CreateEntryFromFile(Path.Combine(stage, ManifestName), ManifestName, CompressionLevel.Fastest);
                }
                output.Flush(true);
            }
            // Re-read the actual archive before publishing it, not merely the staging files.
            var verify = NewStage(Root);
            try { ExtractVerified(temp, verify, environment, identity); }
            finally { DeleteStage(verify); }
            File.Move(temp,destination);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); DeleteStage(stage); }
    }
    public void ScheduleRestore(string archive)
    {
        var actor = Require(owner:true); var stage = NewStage(Root);
        try
        {
            ExtractVerified(archive, stage, environment, auth.Shop);
            var rescue = Path.Combine(Root, "Backups", "BeforeRestore"); Directory.CreateDirectory(rescue);
            CreateCore(Path.Combine(rescue, Name("before-restore", DateTimeOffset.UtcNow)));
            // The rename publishes a fully validated, self-contained restore journal.
            Directory.Move(stage, Pending);
            Audit(actor.Username,"Restore staged","Success",Path.GetFileName(archive));
        }
        catch { Audit(actor.Username,"Restore staged","Failed", ""); throw; }
        finally { DeleteStage(stage); }
    }

    // Emergency tool only: caller must hold the same exclusive lock and POS must be closed.
    // The Windows account already has direct access to these files; this is not an in-app auth bypass.
    public static string StageOffline(BackendEnvironment environment, string archive)
    {
        var root=environment.DirectoryPath;
        Directory.CreateDirectory(root);
        using var instanceLock=new FileStream(Path.Combine(root,"xpos.instance.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var pending=Path.Combine(root,"restore-pending-v1");
        if(Directory.Exists(pending)) throw new IOException("A restore is already pending. Launch XPOS to retry it; do not discard the staged data.");
        var stage=NewStage(root);
        try
        {
            ExtractVerified(archive,stage,environment,null);
            var manifest=ReadManifest(Path.Combine(stage,ManifestName));
            var existing=Path.Combine(root,Databases[1]);
            if(File.Exists(existing))
            {
                // If readable, enforce current business/device identity. Corrupt databases may be unreadable.
                string? business=null,device=null;
                try { using var c=Open(existing,SqliteOpenMode.ReadOnly); using var cmd=c.CreateCommand(); cmd.CommandText="SELECT business_id,device_id FROM shop_identity WHERE id=1"; using var r=cmd.ExecuteReader(); if(r.Read()) { business=r.GetString(0); device=r.GetString(1); } }
                catch(SqliteException e) when(e.SqliteErrorCode is 1 or 11 or 26) { }
                if(business!=null && (business!=manifest.BusinessId || device!=manifest.DeviceId)) throw new IOException("Backup belongs to a different existing business or device.");
            }
            // Preserve raw current files, including WAL, even if corrupt. This is not a verified backup.
            var rescue=Path.Combine(root,"Backups","EmergencyRaw",Guid.NewGuid().ToString("N")); Directory.CreateDirectory(rescue);
            foreach(var db in Databases) foreach(var suffix in new[]{"","-wal","-shm","-journal"})
            { var file=Path.Combine(root,db+suffix); if(File.Exists(file)) { RejectLink(file); CopyDurable(file,Path.Combine(rescue,db+suffix)); } }
            var images=Path.Combine(root,"ProductImages");
            if(Directory.Exists(images))
            {
                RejectLink(images); if(Directory.EnumerateDirectories(images).Any()) throw new IOException("Unexpected nested product image folder; preserve it manually before recovery.");
                Directory.CreateDirectory(Path.Combine(rescue,"ProductImages"));
                foreach(var file in Directory.EnumerateFiles(images)) { RejectLink(file); CopyDurable(file,Path.Combine(rescue,"ProductImages",Path.GetFileName(file))); }
            }
            Directory.Move(stage,pending);
            AppendAudit(Path.Combine(root,"backup-audit.jsonl"),new(DateTimeOffset.UtcNow,"OS recovery","Emergency restore staged","Success",Path.GetFileName(archive)));
            return rescue;
        }
        finally { DeleteStage(stage); }
    }

    // Called with the application's exclusive instance lock, before opening either database.
    // If interrupted after any replacement, the next launch replays the entire staged set.
    public static bool ApplyPending(BackendEnvironment environment)
    {
        var root=environment.DirectoryPath; var pending=Path.Combine(root,"restore-pending-v1");
        if (!Directory.Exists(pending)) return false;
        RejectLink(pending);
        var manifest = ReadManifest(Path.Combine(pending,ManifestName));
        ValidateManifest(manifest, environment, null);
        ValidateStage(pending, manifest);
        foreach(var db in Databases) CheckDatabase(Path.Combine(pending,db),db,full:true);
        CheckIdentity(Path.Combine(pending, Databases[1]), manifest.BusinessId, manifest.DeviceId);
        SqliteConnection.ClearAllPools();
        foreach(var db in Databases)
        {
            var target=Path.Combine(root,db); var incoming=target+".restore-tmp";
            CopyDurable(Path.Combine(pending,db),incoming);
            foreach(var suffix in new[]{"-wal","-shm","-journal"}) if(File.Exists(target+suffix)) File.Delete(target+suffix);
            File.Move(incoming,target,overwrite:true);
        }
        var liveImages=Path.Combine(root,"ProductImages");
        if (Directory.Exists(liveImages)) { RejectLink(liveImages); Directory.Delete(liveImages,recursive:true); }
        Directory.CreateDirectory(liveImages);
        foreach(var file in manifest.Files.Where(f=>f.Name.StartsWith("ProductImages/",StringComparison.Ordinal))) CopyDurable(LocalPath(pending,file.Name),LocalPath(root,file.Name));
        // Rename is the commit marker. Do not start POS if any previous step failed.
        var applied=Path.Combine(root,"restore-applied-"+Guid.NewGuid().ToString("N"));
        Directory.Move(pending, applied);
        AppendAudit(Path.Combine(root,"backup-audit.jsonl"),new(DateTimeOffset.UtcNow,"SYSTEM","Restore applied","Success",manifest.CreatedUtc.ToString("O")));
        DeleteStage(applied);
        return true;
    }
    public static void CheckStartup(BackendEnvironment environment)
    {
        foreach(var db in Databases) { var path=Path.Combine(environment.DirectoryPath,db); if(File.Exists(path)) { RejectLink(path); CheckDatabase(path, db, full:false, requireCurrentSchema:false); } }
        var security=Path.Combine(environment.DirectoryPath,Databases[1]);
        if(File.Exists(security) && !File.Exists(Path.Combine(environment.DirectoryPath,Databases[0]))) throw new IOException("Business database is missing; recover the paired backup before continuing.");
    }
    private static void Snapshot(string source,string target)
    {
        using var src=Open(source,SqliteOpenMode.ReadOnly); using var dst=Open(target,SqliteOpenMode.ReadWriteCreate); src.BackupDatabase(dst);
        using var cmd=dst.CreateCommand(); cmd.CommandText="PRAGMA journal_mode=DELETE;"; _=cmd.ExecuteScalar();
    }
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var c=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Mode=mode,Pooling=false,DefaultTimeout=15}.ToString());
        try { c.Open(); return c; } catch { c.Dispose(); throw; }
    }
    private static void CheckDatabase(string path,string name,bool full,bool requireCurrentSchema=true)
    {
        using var c=Open(path,SqliteOpenMode.ReadOnly); using var cmd=c.CreateCommand();
        cmd.CommandText=full?"PRAGMA integrity_check;":"PRAGMA quick_check;";
        using(var r=cmd.ExecuteReader()) { if(!r.Read() || r.GetString(0)!="ok" || r.Read()) throw new IOException("SQLite integrity check failed: "+name); }
        cmd.CommandText="PRAGMA foreign_key_check;"; using(var r=cmd.ExecuteReader()) if(r.Read()) throw new IOException("SQLite foreign key check failed: "+name);
        if(!requireCurrentSchema) return;
        var required=name==Databases[0] ? new[]{"pos_sections","store_state","products","product_categories","product_units","product_barcodes","stock_movements","inventory_catalog","__EFMigrationsHistory"} : new[]{"shop_identity","users","owner_recovery","security_audit"};
        foreach(var table in required) { cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$name"; cmd.Parameters.Clear(); cmd.Parameters.AddWithValue("$name",table); if(Convert.ToInt64(cmd.ExecuteScalar())!=1) throw new IOException("Unsupported backup schema: "+name); }
        cmd.Parameters.Clear();
        if(name==Databases[0]) { cmd.CommandText="SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId"; using var r=cmd.ExecuteReader(); var ids=new List<string>(); while(r.Read()) ids.Add(r.GetString(0)); if(!ids.SequenceEqual(new[]{"20261126000100_InitialStore","20261126000200_InventoryTables"})) throw new IOException("Unsupported backup migration version."); }
        else { cmd.CommandText="SELECT count(*) FROM users WHERE role='Owner' AND active=1"; if(Convert.ToInt64(cmd.ExecuteScalar())!=1) throw new IOException("Backup must contain one active owner."); }
    }
    private static void CheckIdentity(string path,ShopIdentity shop) => CheckIdentity(path,shop.BusinessId,shop.DeviceId);
    private static void CheckIdentity(string path,string business,string device)
    {
        using var c=Open(path,SqliteOpenMode.ReadOnly); using var cmd=c.CreateCommand(); cmd.CommandText="SELECT business_id,device_id FROM shop_identity WHERE id=1";
        using var r=cmd.ExecuteReader(); if(!r.Read() || r.GetString(0)!=business || r.GetString(1)!=device) throw new IOException("Backup belongs to another business or device.");
    }
    private static bool Allowed(string name) => Databases.Contains(name,StringComparer.Ordinal) || name.StartsWith("ProductImages/",StringComparison.Ordinal) && name.Length==50 && name.EndsWith(".png",StringComparison.Ordinal) && Guid.TryParseExact(name[14..46],"N",out _);
    private static string LocalPath(string stage,string name) => Path.Combine(stage,name.Replace('/',Path.DirectorySeparatorChar));
    private static bool IsWithin(string path,string directory) => Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    private static void RejectLink(string path) { if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new IOException("Symbolic links and junctions are not supported in recovery data."); }
    private static string NewStage(string root) { var p=Path.Combine(root,"backup-stage-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p); return p; }
    private static void DeleteStage(string path) { try { if(Directory.Exists(path)) Directory.Delete(path,true); } catch(Exception e) when(e is IOException or UnauthorizedAccessException) { } }
    private static BackupFile Describe(string stage,string name) { var path=LocalPath(stage,name); using var s=File.OpenRead(path); return new(name,s.Length,Convert.ToHexString(SHA256.HashData(s))); }
    private static void CheckSizes(BackupFile[] files)
    {
        if(files.Length>MaxFiles || files.Any(f=>f.Length<=0 || f.Length>MaxTotal || f.Name.StartsWith("ProductImages/",StringComparison.Ordinal)&&f.Length>5*1024*1024) || files.Sum(f=>f.Length)>MaxTotal) throw new IOException("Backup exceeds supported file or size limits.");
    }
    private static BackupManifest ReadManifest(string path) { if(new FileInfo(path).Length>32*1024*1024) throw new IOException("Manifest too large."); return JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(path)) ?? throw new IOException("Missing backup manifest."); }
    private static void ValidateManifest(BackupManifest m,BackendEnvironment environment,ShopIdentity? shop)
    {
        if(m.Version!=1 || m.Environment!=environment.Name || string.IsNullOrWhiteSpace(m.BusinessId) || string.IsNullOrWhiteSpace(m.DeviceId) || shop!=null && (m.BusinessId!=shop.BusinessId||m.DeviceId!=shop.DeviceId) || m.Files==null || m.Files.Any(f=>f==null || f.Name==null || !Allowed(f.Name) || f.Sha256==null || f.Sha256.Length!=64 || !f.Sha256.All(Uri.IsHexDigit)) || m.Files.Select(f=>f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=m.Files.Length || Databases.Any(n=>!m.Files.Any(f=>f.Name==n))) throw new IOException("Invalid or incompatible backup manifest.");
        CheckSizes(m.Files);
    }
    private static void ValidateStage(string stage,BackupManifest m)
    {
        foreach(var file in m.Files) { var path=LocalPath(stage,file.Name); RejectLink(path); if(Describe(stage,file.Name)!=file) throw new IOException("Backup checksum mismatch: "+file.Name); }
    }
    private static void ExtractVerified(string archive,string stage,BackendEnvironment environment,ShopIdentity? shop)
    {
        using var zip=ZipFile.OpenRead(archive);
        if(zip.Entries.Count>MaxFiles+1 || zip.Entries.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zip.Entries.Count) throw new IOException("Invalid backup archive entries.");
        var entry=zip.GetEntry(ManifestName) ?? throw new IOException("Missing backup manifest.");
        if(entry.Length<=0 || entry.Length>32*1024*1024) throw new IOException("Invalid manifest size.");
        Extract(entry,Path.Combine(stage,ManifestName),entry.Length);
        var manifest=ReadManifest(Path.Combine(stage,ManifestName)); ValidateManifest(manifest,environment,shop);
        if(zip.Entries.Count!=manifest.Files.Length+1) throw new IOException("Unexpected archive entries.");
        foreach(var record in manifest.Files) { var e=zip.GetEntry(record.Name) ?? throw new IOException("Missing backup file."); if(e.Length!=record.Length) throw new IOException("Backup file size mismatch."); Extract(e,LocalPath(stage,record.Name),record.Length); }
        ValidateStage(stage,manifest);
        foreach(var db in Databases) CheckDatabase(Path.Combine(stage,db),db,full:true);
        CheckIdentity(Path.Combine(stage,Databases[1]),manifest.BusinessId,manifest.DeviceId);
    }
    private static void Extract(ZipArchiveEntry entry,string target,long expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!); using var input=entry.Open(); using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        var buffer=new byte[81920]; long count=0; int n; while((n=input.Read(buffer))>0) { count+=n; if(count>expected) throw new IOException("Archive exceeds declared size."); output.Write(buffer,0,n); } if(count!=expected) throw new IOException("Truncated backup entry."); output.Flush(true);
    }
    private static void CopyDurable(string source,string target) { using var input=File.OpenRead(source); using var output=new FileStream(target,FileMode.Create,FileAccess.Write,FileShare.None); input.CopyTo(output); output.Flush(true); }
    private void Audit(string actor,string action,string outcome,string reference) => AppendAudit(AuditPath,new(DateTimeOffset.UtcNow,actor,action,outcome,reference));
    private static void AppendAudit(string path,BackupEvent row) { try { File.AppendAllText(path,JsonSerializer.Serialize(row)+Environment.NewLine); } catch(Exception e) when(e is IOException or UnauthorizedAccessException) { } }
}
