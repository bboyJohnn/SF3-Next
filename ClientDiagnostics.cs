using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Web.Script.Serialization;

namespace Next {
// Only an allowlist of event types and scalar values crosses this boundary.
// Do not persist exception text, process arguments, account names or network addresses.
internal enum Incident { Unhandled, Task, Startup, LobbyOffline, LobbyRestored, LobbyUpdate,
                         StartGame, GameTick, EmulatorExit, TransportExit, ConnectionTimeout }
internal static class ClientDiagnostics {
    const int Keep=20;
    static readonly object gate=new object();
    static readonly Stopwatch age=Stopwatch.StartNew();
    static readonly long[] after=new long[Enum.GetValues(typeof(Incident)).Length];
    static int recentFatal;
    internal static string Folder(){
        var dir=Session.Local;
        foreach(string part in new[]{"","client","diagnostics","errors"}){
            dir=Path.Combine(dir,part);
            Directory.CreateDirectory(dir);
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        }
        return dir;
    }
    internal static void Attach(){
        AppDomain.CurrentDomain.UnhandledException+=(sender,e)=>Record(Incident.Unhandled,e.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException+=(sender,e)=>Record(Incident.Task,e.Exception);
    }
    internal static void Record(Incident kind,Exception problem=null,int? exit=null,int? attempts=null,long? duration=null){
        // Diagnostics must never replace a fault or change the normal exception policy.
        try{
            int i=(int)kind;
            if(kind==Incident.Unhandled && System.Threading.Interlocked.Exchange(ref recentFatal,1)!=0)return;
            lock(gate){
                long now=age.ElapsedMilliseconds;
                if(after[i]>now)return;
                after[i]=now+15000;
            }
            var stamp=DateTime.UtcNow;
            var payload=new {
                schema=1,version=typeof(ClientDiagnostics).Assembly.GetName().Version.ToString(3),
                utc=stamp.ToString("o",System.Globalization.CultureInfo.InvariantCulture),
                incident=kind.ToString(),hresult=problem?.HResult,exitCode=exit,
                retryCount=attempts,elapsedMs=duration
            };
            var dir=Folder();
            string filename="sf3-error-"+Guid.NewGuid().ToString("N")+".json";
            using(var file=new FileStream(Path.Combine(dir,filename),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file,new UTF8Encoding(false)))
                writer.Write(new JavaScriptSerializer().Serialize(payload));
            var older=new DirectoryInfo(dir).EnumerateFiles("sf3-error-*.json")
                .Where(f=>System.Text.RegularExpressions.Regex.IsMatch(f.Name,@"\Asf3-error-[0-9a-f]{32}\.json\z") &&
                      (f.Attributes&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(f=>f.LastWriteTimeUtc).ThenByDescending(f=>f.Name).Skip(Keep);
            foreach(var file in older)file.Delete();
        }catch(Exception){}
    }
}
internal sealed class LobbyRecovery {
    internal int Attempts {get;private set;}
    long began;
    internal static bool Transient(string error)=>error=="network"||error=="session_expired";
    internal static bool NeedsHello(string error)=>Transient(error)||error=="banned"||error=="unauthorized"||
        error=="missing_profile"||error=="session_busy"||error=="stale_request";
    internal int Delay(string error,bool playing,long now){
        if(!Transient(error)){
            if(error=="banned"||error=="registration_rate_limited"||error=="registration_full")return 60000;
            return 2800;
        }
        if(Attempts==0){
            began=now;
            ClientDiagnostics.Record(Incident.LobbyOffline);
        }
        Attempts=Math.Min(Attempts+1,1000000);
        if(Attempts==1&&error=="session_expired")return 150;
        // A live match has a 15-second grace period. A stopped master should not
        // get a flood of login attempts from idle windows after a long outage.
        return playing?350:Math.Min(6000,500<<Math.Min(4,Attempts-1));
    }
    internal void Restored(long now){
        if(Attempts==0)return;
        ClientDiagnostics.Record(Incident.LobbyRestored,attempts:Attempts,duration:Math.Max(0,now-began));
        Attempts=0;
    }
}
}
