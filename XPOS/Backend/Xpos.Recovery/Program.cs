using Xpos.Infrastructure;
using Xpos.Infrastructure.Recovery;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Xpos.Recovery <trusted XPOS backup.zip>");
    return 2;
}
try
{
    var environment=BackendEnvironment.Load();
    Console.WriteLine($"Target: {environment.Name} / {environment.DirectoryPath}");
    Console.WriteLine("Close XPOS. Use only a trusted backup from this installation. Recovery may restore old accounts and passwords. Current raw files will be preserved before staging. This is intended for the authorized OS account when the app cannot open.");
    Console.Write("Type RESTORE to stage replacement of local data: ");
    if (Console.ReadLine() != "RESTORE") { Console.WriteLine("Cancelled."); return 1; }
    var rescue=BackupService.StageOffline(environment,args[0]);
    Console.WriteLine("Recovery staged. Raw previous data preserved at: " + rescue);
    Console.WriteLine("Start XPOS to apply the staged recovery. Do not delete the pending restore directory.");
    return 0;
}
catch(Exception e) { Console.Error.WriteLine("Recovery could not be staged: " + e.Message); return 1; }
