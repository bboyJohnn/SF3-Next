using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Windows.Controls;

namespace Next {
internal sealed class ReplayInfo {
    internal string FilePath,P1,P2,Winner,Digest;
    internal DateTime When;
    internal int Frames,Round,Start;
    internal bool Test;
}
internal static class ReplayStore {
    // One file per completed game. Retain the compressed input prefix so a later
    // game can be reconstructed from power-on without serializing any emulator RAM.
    const string Magic="SF3N09:sfiii3nr1";
    const int MaxFrames=432000;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    internal static readonly string Root=Path.Combine(Session.Local,"replays");
    static string DirectoryFor(bool test)=>test?Path.Combine(Root,"tests"):Root;
    static byte[] Hash(byte[] bytes,int count) {
        using(var sha=SHA256.Create())return sha.ComputeHash(bytes,0,count);
    }
    static string Identifier(string seed,int round){
        var bytes=Utf.GetBytes(seed+"/"+round);
        return BitConverter.ToString(Hash(bytes,bytes.Length),0,16).Replace("-","").ToLowerInvariant();
    }
    internal static event Action<ReplayInfo> Saved;
    static string NotifySaved(string path,bool test){
        try{Saved?.Invoke(Inspect(path,test));}
        catch(Exception){/* A preview must never prevent a result from being saved. */}
        return path;
    }
    internal static string Save(string source,string seed,bool test,int round,int start,int end,
                                 string p1,string p2,int winner,byte[] inputs=null,DateTime? played=null) {
        if(winner<1||winner>2||start<0||end<=start||end>MaxFrames||round<1||string.IsNullOrEmpty(seed))throw new InvalidDataException();
        var dir=DirectoryFor(test);
        Directory.CreateDirectory(dir);
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        string path=Path.Combine(dir,Identifier(seed,round)+".sf3r");
        if(File.Exists(path))return NotifySaved(path,test); // Two windows on one PC see the same game.
        byte[] raw=inputs??new byte[4*end];
        if(raw.Length!=4*end)throw new InvalidDataException();
        if(inputs==null)using(var fs=File.Open(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(fs.Length<raw.Length)return null;
            Fill(fs,raw);
        }
        ValidateInputs(raw);
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".part";
        try {
            using(var buf=new MemoryStream()){
                using(var writer=new BinaryWriter(buf,Utf,true)){
                    writer.Write(Magic);writer.Write(test);writer.Write((played??DateTime.UtcNow).Ticks);
                    writer.Write(round);writer.Write(start);writer.Write(end);writer.Write(winner);
                    writer.Write(p1);writer.Write(p2);
                }
                using(var packed=new DeflateStream(buf,CompressionLevel.Fastest,true))packed.Write(raw,0,raw.Length);
                var data=buf.ToArray();
                var digest=Hash(data,data.Length);
                using(var output=File.Open(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    output.Write(data,0,data.Length);output.Write(digest,0,digest.Length);output.Flush(true);
                }
            }
            try{File.Move(temporary,path);}catch(IOException){if(!File.Exists(path))throw;}
            return NotifySaved(path,test);
        }finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    static void Fill(Stream stream,byte[] buffer) {
        int count=0;
        while(count<buffer.Length) {
            int n=stream.Read(buffer,count,buffer.Length-count);
            if(n<=0)throw new InvalidDataException();
            count+=n;
        }
    }
    static void ValidateInputs(byte[] raw) {
        for(int i=1;i<raw.Length;i+=2)if(raw[i]>0x1f)throw new InvalidDataException();
    }
    // All valid strings in a .sf3r header are under 128 UTF-8 bytes. Reject
    // oversized length prefixes before allocating or decoding remote strings.
    static string HeaderText(BinaryReader r){
        int n=r.ReadByte();
        if(n<1||n>96)throw new InvalidDataException();
        var bytes=r.ReadBytes(n);
        if(bytes.Length!=n)throw new EndOfStreamException();
        return Utf.GetString(bytes);
    }
    static ReplayInfo Header(BinaryReader r,string file,bool test){
        if(HeaderText(r)!=Magic||r.ReadByte()!=(test?1:0))throw new InvalidDataException();
        var info=new ReplayInfo{FilePath=file,Test=test,When=new DateTime(r.ReadInt64(),DateTimeKind.Utc).ToLocalTime(),
            Round=r.ReadInt32(),Start=r.ReadInt32()};
        int end=r.ReadInt32(),win=r.ReadInt32();
        info.P1=HeaderText(r);info.P2=HeaderText(r);
        if(info.P1.Length>24||info.P2.Length>24||info.P1.Any(char.IsControl)||info.P2.Any(char.IsControl)||
            end>MaxFrames||info.Round<1||info.Start<0||info.Start>=end||win<1||win>2||
            r.BaseStream.Position>=r.BaseStream.Length-32)throw new InvalidDataException();
        info.Winner=win==1?info.P1:info.P2;info.Frames=end-info.Start;
        return info;
    }
    static void CheckFile(ReplayInfo info,byte[] data){
        var digest=Hash(data,data.Length-32);
        if(!digest.SequenceEqual(data.Skip(data.Length-32)))throw new InvalidDataException();
        info.Digest=BitConverter.ToString(digest).Replace("-","");
    }
    static byte[] Inputs(byte[] data,int offset,int end){
        var raw=new byte[end*4];
        using(var mem=new MemoryStream(data,offset,data.Length-32-offset,false))
        using(var stream=new DeflateStream(mem,CompressionMode.Decompress)){
            Fill(stream,raw);
            if(stream.ReadByte()!=-1)throw new InvalidDataException();
        }
        ValidateInputs(raw);
        return raw;
    }
    static ReplayInfo Read(string file,bool test,string destination,bool verify=false){
        var f=new FileInfo(file);
        if(f.Length<70||f.Length>2*1024*1024||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        if(!string.Equals(f.DirectoryName,DirectoryFor(test),StringComparison.OrdinalIgnoreCase)||
            !f.Extension.Equals(".sf3r",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        using(var source=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var r=new BinaryReader(source,Utf,true)){
            if(source.Length!=f.Length)throw new InvalidDataException();
            var info=Header(r,file,test);
            if(destination==null&&!verify)return info;
            int offset=(int)source.Position;
            source.Position=0;var data=new byte[(int)source.Length];Fill(source,data);
            CheckFile(info,data);
            if(destination==null)return info;
            var raw=Inputs(data,offset,info.Start+info.Frames);
            using(var output=File.Open(destination,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
                output.Write(raw,0,raw.Length);
            return info;
        }
    }
    // The peer supplies the recording. The master supplies the verified game's
    // identity, sides, frame range and hash of the uncompressed input prefix.
    // Always reconstruct a local file instead of installing opaque peer bytes.
    static byte[] PeerInputs(byte[] data,bool test,RemoteReplay job){
        if(data==null||data.Length<70||data.Length>2*1024*1024||job==null||
            job.winner<1||job.winner>2||job.p1==job.p2||job.sha256?.Length!=64)
            throw new InvalidDataException();
        using(var source=new MemoryStream(data,false))
        using(var r=new BinaryReader(source,Utf,true)){
            var info=Header(r,null,test);
            if(info.Round!=job.round||info.Start!=job.start||info.Start+info.Frames!=job.end||
               info.P1!=job.p1||info.P2!=job.p2||info.Winner!=(job.winner==1?job.p1:job.p2))
                throw new InvalidDataException();
            CheckFile(info,data);
            var raw=Inputs(data,(int)source.Position,job.end);
            var hash=BitConverter.ToString(Hash(raw,raw.Length)).Replace("-","");
            if(!hash.Equals(job.sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            return raw;
        }
    }
    internal static ReplayInfo Receive(byte[] data,bool test,RemoteReplay job){
        if(job==null||job.total!=data?.Length||job.played<=0||job.played>253402300799L||
            !RemoteReplay.ValidId(job.id))throw new InvalidDataException();
        var inputs=PeerInputs(data,test,job);
        var date=DateTimeOffset.FromUnixTimeSeconds(job.played).UtcDateTime;
        // The same public match can be offered from either profile. Its public
        // ID persists across nick changes, new transfer tickets and restarts.
        string file=Save(null,"peer/"+job.id,test,job.round,job.start,job.end,
            job.p1,job.p2,job.winner,inputs,date);
        // Save is atomic and never replaces an existing path. Verify that a
        // previously cached recording also matches this request before playback.
        var saved=Inspect(file,test);
        if(saved.When!=date.ToLocalTime())throw new InvalidDataException();
        PeerInputs(File.ReadAllBytes(file),test,job);
        return saved;
    }
    internal static ReplayInfo Inspect(string path,bool test)=>Read(path,test,null);
    internal static ReplayInfo Verify(ReplayInfo clip)=>Read(clip.FilePath,clip.Test,null,true);
    internal static ReplayInfo Extract(ReplayInfo info,string destination)=>Read(info.FilePath,info.Test,destination);
    internal static ReplayInfo[] List(bool includeTest)=>List(includeTest,out _);
    internal static ReplayInfo[] List(bool includeTest,out bool error) {
        error=false;
        var items=new List<ReplayInfo>();
        foreach(bool test in includeTest?new[]{false,true}:new[]{false}){
            try{
                var dir=DirectoryFor(test);
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0){error=true;continue;}
                foreach(var file in Directory.EnumerateFiles(dir,"*.sf3r")){
                    try{items.Add(Read(file,test,null));}
                    catch(Exception ex)when(ex is IOException||ex is ArgumentException||ex is InvalidDataException||ex is FormatException||ex is UnauthorizedAccessException){error=true;}
                }
            }catch(DirectoryNotFoundException){}catch(FileNotFoundException){}
            catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){error=true;}
        }
        return items.OrderByDescending(item=>item.When).ToArray();
    }
}
// Content-addressed stills. The replay file itself remains portable and unmodified.
// No user names, ROMs, inputs or paths are written to the thumbnail directory.
internal static class ReplayFrames {
    static readonly object ActiveLock=new object();
    static CancellationTokenSource active;
    static int generation;
    static readonly Dictionary<string,BitmapSource> Cache=new Dictionary<string,BitmapSource>();
    static readonly Queue<string> Oldest=new Queue<string>();
    const int Width=384,Height=224,Limit=24,Bytes=Width*Height*4;
    internal const int Preload=20;
    // Increment when the thumbnail decoder or the sampled frame format changes.
    const string Signature="SF3FRM01";
    static readonly string Folder=Path.Combine(ReplayStore.Root,"frames-v1");

    internal static int Generation=>Volatile.Read(ref generation);
    internal static void Interrupt(){
        lock(ActiveLock){
            Interlocked.Increment(ref generation);
            active?.Cancel();
        }
    }
    static bool OtherEmulator(int ignore=0){
        bool running=false;
        foreach(var process in Process.GetProcessesByName("sf3-fbneo")){
            using(process)if(process.Id!=ignore)running=true;
        }
        return running;
    }
    static bool SafeFolder(bool create){
        foreach(var path in new[]{Session.Local,ReplayStore.Root,Folder}){
            if(!Directory.Exists(path)){
                if(!create)return false;
                Directory.CreateDirectory(path);
            }
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        }
        return true;
    }
    static BitmapSource Remember(string id,byte[] pixels){
        var frame=BitmapSource.Create(Width,Height,96,96,PixelFormats.Bgr32,null,pixels,Width*4);
        frame.Freeze();
        lock(Cache){
            if(Cache.TryGetValue(id,out var prior))return prior;
            if(Oldest.Count>=Limit)Cache.Remove(Oldest.Dequeue());
            Oldest.Enqueue(id);
            Cache.Add(id,frame);
            return frame;
        }
    }
    static byte[] FrameHash(byte[] blob){
        using(var sha=SHA256.Create())return sha.ComputeHash(blob,0,blob.Length-32);
    }
    static byte[] Header(string id)=>Encoding.ASCII.GetBytes(Signature+id);
    static BitmapSource Find(string id){
        lock(Cache)if(Cache.TryGetValue(id,out var cached))return cached;
        try{
            if(!SafeFolder(false))return null;
            var path=Path.Combine(Folder,id+".sf3f");
            if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
            var key=Header(id);
            var data=new byte[key.Length+Bytes+32];
            using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(f.Length!=data.Length)return null;
                int at=0;
                while(at<data.Length){
                    int n=f.Read(data,at,data.Length-at);
                    if(n==0)return null;
                    at+=n;
                }
            }
            if(!key.SequenceEqual(data.Take(key.Length))||
               !FrameHash(data).SequenceEqual(data.Skip(data.Length-32)))return null;
            var pixels=new byte[Bytes];
            Buffer.BlockCopy(data,key.Length,pixels,0,Bytes);
            return Remember(id,pixels);
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){return null;}
    }
    static void Store(string id,byte[] pixels){
        try{
            if(!SafeFolder(true))return;
            string dest=Path.Combine(Folder,id+".sf3f");
            string temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
            var key=Header(id);
            var data=new byte[key.Length+Bytes+32];
            Buffer.BlockCopy(key,0,data,0,key.Length);
            Buffer.BlockCopy(pixels,0,data,key.Length,Bytes);
            Buffer.BlockCopy(FrameHash(data),0,data,key.Length+Bytes,32);
            try{
                using(var f=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    f.Write(data,0,data.Length);
                if(!File.Exists(dest))File.Move(temp,dest);
                else if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)==0)
                    File.Replace(temp,dest,null);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            if(id.StartsWith("banner-",StringComparison.Ordinal))return;
            // The renderer holds the per-user mutex during publication and eviction.
            foreach(var file in new DirectoryInfo(Folder).EnumerateFiles("*.sf3f")
                .Where(f=>f.Name.Length==69&&f.Name.EndsWith(".sf3f",StringComparison.Ordinal)
                    &&f.Name.Take(64).All(ch=>ch>='0'&&ch<='9'||ch>='A'&&ch<='F')
                    &&(f.Attributes&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(f=>f.LastWriteTimeUtc).Skip(Limit))file.Delete();
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){
            // Read-only or full disk: keep the current process's memory copy.
        }
    }
    static void Match(ReplayInfo clip,ReplayInfo verified){
        if(verified.Start!=clip.Start||verified.Frames!=clip.Frames||verified.Round!=clip.Round||
           verified.P1!=clip.P1||verified.P2!=clip.P2||verified.Winner!=clip.Winner||
           verified.When!=clip.When)throw new InvalidDataException();
    }
    internal static BitmapSource Cached(ReplayInfo clip,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var verified=ReplayStore.Verify(clip);
        Match(clip,verified);
        cancel.ThrowIfCancellationRequested();
        return Find(verified.Digest);
    }
    internal static BitmapSource Read(ReplayInfo clip,string folder,CancellationToken token,int epoch) {
        var existing=Cached(clip,token);
        if(existing!=null)return existing;
        return WithRenderer(token,epoch,cancel=>Render(clip,folder,cancel));
    }

    // Only controller inputs are distributed. The installed emulator renders
    // these stills from the same verified game folder used for a match.
    internal const int BannerCount=5;
    internal static BitmapSource Banner(int index,string folder,CancellationToken token,int epoch){
        if(index<0||index>=BannerCount)throw new ArgumentOutOfRangeException(nameof(index));
        token.ThrowIfCancellationRequested();
        string id="banner-v1-"+index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Find(id)??WithRenderer(token,epoch,cancel=>Find(id)??Render(null,folder,cancel,index,id));
    }
    static int WriteBannerInputs(string path,int index){
        // First strike, face-off, and guard. Each tuple describes the two menu
        // directions, step-in timing, attack button, impact timing and P2 guard.
        int left,right,walk,attack,lead,guard,goal;
        switch(index){
            case 0: left=16;right=0;walk=568;attack=2048;lead=15;guard=16;goal=582;break;
            case 1: left=0;right=16;walk=587;attack=256;lead=9;guard=16;goal=607;break;
            case 3: left=32;right=8;walk=564;attack=128;lead=10;guard=32;goal=592;break;
            case 4: left=4;right=32;walk=604;attack=2048;lead=14;guard=16;goal=631;break;
            case 2: left=8;right=4;walk=569;attack=2048;lead=15;guard=32;goal=598;break;
            default: throw new ArgumentOutOfRangeException(nameof(index));
        }
        using(var file=new BinaryWriter(File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
            // Some entrances run past the nominal target. FBNeo samples the first
            // playable frame after it, so allow up to two seconds of follow-up.
            for(int frame=0;frame<goal+120;frame++){
                int p1=0,p2=0;
                if(frame==5)p1=p2=0x1000; // synchronized character-select entry
                if(frame>=28&&frame<32){p1=left;p2=right;}
                if(frame>=56&&frame<275&&frame%14<3)p1=p2=64;
                if(frame>=walk){p1=32;p2=frame>=goal-16?guard:16;}
                if(frame>=goal-lead&&frame<goal-lead+3)p1=attack;
                file.Write((ushort)p1);file.Write((ushort)p2);
            }
        }
        return goal;
    }
    static BitmapSource WithRenderer(CancellationToken token,int epoch,Func<CancellationToken,BitmapSource> render){
        // A second client on the same PC can consume a newly completed disk
        // entry without launching another renderer or touching the first one.
        using(var gate=new Mutex(false,@"Local\SF3NextReplayFrames1"))
        using(var job=CancellationTokenSource.CreateLinkedTokenSource(token)){
            bool acquired=false;
            try{
                while(!acquired){
                    token.ThrowIfCancellationRequested();
                    if(epoch!=Generation)throw new OperationCanceledException();
                    try{acquired=gate.WaitOne(120);}catch(AbandonedMutexException){acquired=true;}
                }
                lock(ActiveLock){
                    if(epoch!=Generation)throw new OperationCanceledException();
                    active=job;
                }
                var cancel=job.Token;
                cancel.ThrowIfCancellationRequested();
                if(OtherEmulator())throw new OperationCanceledException();
                return render(cancel);
            }finally{
                lock(ActiveLock)if(ReferenceEquals(active,job))active=null;
                if(acquired)gate.ReleaseMutex();
            }
        }
    }
    static BitmapSource Render(ReplayInfo clip,string folder,CancellationToken cancel,int banner=-1,string id=null){
        string job=Path.Combine(Path.GetTempPath(),"sf3frame-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(job);
        if((File.GetAttributes(job)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        try{
            string input=Path.Combine(job,"feed.bin");
            int start=0,round=1,goal;
            if(clip==null){
                goal=WriteBannerInputs(input,banner);
            }else{
                var verified=ReplayStore.Extract(clip,input);
                Match(clip,verified);
                cancel.ThrowIfCancellationRequested();
                id=verified.Digest;
                var cached=Find(id);
                if(cached!=null)return cached;
                start=clip.Start;round=clip.Round;
                goal=start+new Random(Guid.NewGuid().GetHashCode()).Next(clip.Frames/4,Math.Max(1,clip.Frames*7/10));
            }
            var exe=Session.EmulatorPath;
            var settings=new ProcessStartInfo(exe,"--sf3-thumbnail"){
                WorkingDirectory=job,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            };
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            var env=settings.EnvironmentVariables;
            env["SF3_KEEP_CWD"]="1";
            env["SF3_PREVIEW_ROMS"]=folder.TrimEnd('\\')+"\\";
            env["SF3_FEED_PATH"]=input;
            env["SF3_REPLAY_START"]=start.ToString(culture);
            env["SF3_PREVIEW_FRAME"]=goal.ToString(culture);
            env["SF3_PREVIEW_ROUND"]=round.ToString(culture);
            cancel.ThrowIfCancellationRequested();
            using(var child=Process.Start(settings)){
                if(child==null)throw new IOException();
                using(cancel.Register(()=>{
                    try{if(!child.HasExited)child.Kill();}
                    catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                })){
                    try{
                        var timeout=Stopwatch.StartNew();
                        while(!child.WaitForExit(250)){
                            cancel.ThrowIfCancellationRequested();
                            if(timeout.ElapsedMilliseconds>=30000)throw new TimeoutException();
                            if(OtherEmulator(child.Id))throw new OperationCanceledException();
                        }
                    }finally{
                        if(!child.HasExited){
                            try{child.Kill();child.WaitForExit(1000);}
                            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                        }
                    }
                    cancel.ThrowIfCancellationRequested();
                    if(child.ExitCode!=0)throw new InvalidDataException();
                }
            }
            var file=new FileInfo(Path.Combine(job,"thumbnail.bmp"));
            const int size=Width*Height*4;
            if(file.Length!=54+size||(file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
            var raw=File.ReadAllBytes(file.FullName);
            if(raw.Length!=54+size||raw[0]!='B'||raw[1]!='M'||BitConverter.ToInt32(raw,10)!=54||
               BitConverter.ToInt32(raw,18)!=Width||BitConverter.ToInt32(raw,22)!=-Height||
               BitConverter.ToInt16(raw,28)!=32||BitConverter.ToInt32(raw,30)!=0)throw new InvalidDataException();
            var pixels=new byte[size];
            Buffer.BlockCopy(raw,54,pixels,0,size);
            cancel.ThrowIfCancellationRequested();
            Store(id,pixels);
            return Remember(id,pixels);
        }finally{
            // Only the fresh worker directory and the known files we created.
            // FBNeo's WinMain can also make empty subdirectories before parsing.
            try{
                if((File.GetAttributes(job)&FileAttributes.ReparsePoint)==0){
                    File.Delete(Path.Combine(job,"feed.bin"));
                    File.Delete(Path.Combine(job,"thumbnail.bmp"));
                    File.Delete(Path.Combine(job,"sf3-start.tsv"));
                    foreach(string sub in new[]{"config/games","config/ips","config/localisation","config/presets","config","recordings","roms","savestates","screenshots","avi"}){
                        string path=Path.Combine(job,sub);
                        if(Directory.Exists(path))Directory.Delete(path);
                    }
                    Directory.Delete(job);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

internal sealed partial class Shell {
    bool ReplayTest=>Testing&&(mode=="--test-play1"||mode=="--test-play2");
    bool PlayingReplay=>current?.IsReplay==true;
    ReplayPlayer replayPlayer;
    void PlayReplay(ReplayInfo info){
        if(info==null||PlayingReplay||closing||quitting||Preview||(info.Test&&!Testing))return;
        if(current!=null){
            ShowReplayStatus(Lang.Get("Сначала завершите текущую игру или тренировку."),false);return;
        }
        if(SearchBusy||AtSpace||spacePending||offer!=null||myTable!=null||IsViewing||changingView||placing||tablePending) {
            ShowReplayStatus(Lang.Get("Завершите поиск, выйдите из комнаты или остановите просмотр."),false);return;
        }
        CancelFrame();
        var a=current=new Session(-2,0,lab){Replay=info};
        try{
            a.Start("");
            SuspendLobby();
            PauseForGame();
            info=a.Replay;
            ShowReplayStatus(info.P1+"   vs   "+info.P2+Lang.Get("   ·   Бой ")+info.Round,true);
            if(a.Player!=null){
                // An independent top-level window stays usable if the launcher
                // is minimized. Closing either end always closes the other.
                var window=replayPlayer=new ReplayPlayer(info,a.Player);
                window.Closed+=(sender,args)=>{
                    if(replayPlayer==window)replayPlayer=null;
                    if(current==a)a.Stop(ReplayStopped);
                };
                window.Show();
            }
            if(Testing)Note("PLAY "+info.Round+" "+info.Start+" "+info.Frames+" pid="+a.GameId);
        }catch(Exception ex){
            if(Testing)Note("ERROR replay "+ex.GetType().Name);
            a.Stop(Lang.Get("Не удалось открыть запись. Проверьте файл, сборку FBNeo и ROM."),true);
        }
    }
    static readonly string ReplayStopped=Lang.Get("Просмотр остановлен.");
    void StopReplay(){if(PlayingReplay)current.Stop(ReplayStopped);}
    void ReplayTick(){
        var a=current;
        if((ReplayTest||SocialTest)&&age.Elapsed.TotalSeconds>165)a.Stop(Lang.Get("Таймаут проверки реплея."),true);
        try{a.Tick();}catch(Exception){a.Stop(Lang.Get("Ошибка воспроизведения."),true);}
        if(!a.Ended)return;
        bool ok=!a.Failed;
        replayPlayer?.Close();
        a.Dispose();current=null;
        if(ReplayTest||SocialTest){Note(ok?"PLAYED":"ERROR");Environment.ExitCode=ok?0:1;Close();return;}
        if(closing){Close();return;}
        ResumeAfterGame();B("Hall").IsEnabled=true;nextPoll=0;
        ShowDetail();

        ShowReplayStatus(ok&&a.Result!=ReplayStopped?Lang.Get("Воспроизведение завершено."):a.Result,false);
    }
    void RunReplayCheck() {
        try {
            int round=mode=="--test-play2"?2:1;
            var name=File.ReadAllText(Path.Combine(runDir,"game"+round+".txt")).Trim();
            var recording=ReplayStore.List(true).Single(i=>i.Test&&Path.GetFileName(i.FilePath)==name&&i.Round==round);
            ShowPage("Replays");
            if(!SelectReplay(recording.FilePath))throw new InvalidDataException();
            Directory.CreateDirectory(PreviewDir);Capture("replay"+round+"-0919");
            Press("PlaySelected");
            if(!PlayingReplay)throw new InvalidOperationException();
        }catch(Exception error){Note("ERROR "+error.GetType().Name);Environment.ExitCode=1;Close();}
    }
}
}

