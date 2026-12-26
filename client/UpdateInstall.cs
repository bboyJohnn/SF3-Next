using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Next {
internal static class UpdateInstall {
    // All destinations are constants. No archive or command-line path becomes an installation path.
    const string Prefix = ".sf3-update-";
    // The executable path, never a downloaded archive, selects the install layout.
    // The temporary helper also needs the layout after its parent exits.
    static string Self => Assembly.GetExecutingAssembly().Location;
    internal static readonly bool InSystem = Same(Path.GetFileName(Self),"client.exe") ||
                                             Same(Path.GetFileName(Self),"ApplySystem.exe");
    static readonly string Client = InSystem ? "client.exe" : "SF3-Next.exe";
    static readonly string Helper = InSystem ? "ApplySystem.exe" : "Apply.exe";
    internal static string SystemDir(string root) => InSystem ? Path.Combine(root,"system") : root;
    internal static string InstallRoot {
        get {
            string dir=Path.GetDirectoryName(Self);
            if(!InSystem || Same(Path.GetFileName(Self),Helper))return dir;
            Require(Same(Path.GetFileName(dir),"system"),"Откройте SF3-Next.exe из папки клиента.");
            return Directory.GetParent(dir).FullName;
        }
    }
    const long MiB = 1024L * 1024;
    // Canonical ZIP names. Keep the executable names fixed for both layouts.
    const string LegacyEmulator = "sf3-fbneo.exe";
    const int Emulator = 1;
    static readonly string[] Names = InSystem
        ? new[]{"system/sf3-net.exe", "emulator/"+LegacyEmulator, "SF3-Next.exe", "system/"+Client}
        : new[]{"sf3-net.exe", "emulator/"+LegacyEmulator, Client};
    static string Target(string root,int i) => Path.Combine(root,Names[i].Replace('/',Path.DirectorySeparatorChar));
    static string Home => InstallRoot;
    static readonly object Gate = new object();
    static Package prepared;
    sealed class Package {
        internal readonly string Stage, Digest;
        internal readonly Version Target;
        internal readonly string[] Hashes = new string[Names.Length];
        internal Package(string stage, string digest, Version version) {
            Stage = stage; Digest = Normalize(digest); Target = CheckVersion(version);
        }
        internal string Item(int i) => Path.Combine(Stage, Path.GetFileName(Names[i]) + ".pending");
    }
    static void Require(bool good, string message = "Не удалось проверить пакет обновления.") {
        if(!good) throw new InvalidDataException(message);
    }
    static bool Same(string a, string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static string Normalize(string sha) {
        if(sha != null && sha.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)) sha=sha.Substring(7);
        Require(sha!=null && Regex.IsMatch(sha,@"\A[0-9a-fA-F]{64}\z"),"Нет корректной контрольной суммы обновления.");
        return sha.ToUpperInvariant();
    }
    static string Hash(Stream stream) {
        using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    static string HashFile(string path) {
        Regular(path,false);
        using(var f=File.OpenRead(path)) return Hash(f);
    }
    static Version CheckVersion(Version v) {
        Require(v!=null && v.Build>=0);
        var target=new Version(v.Major,v.Minor,v.Build,Math.Max(v.Revision,0));
        Require(target>Assembly.GetExecutingAssembly().GetName().Version,"Обновление устарело или уже установлено.");
        return target;
    }
    static void Regular(string path,bool directory) {
        var attrs=File.GetAttributes(path);
        Require((attrs & FileAttributes.ReparsePoint)==0 && ((attrs & FileAttributes.Directory)!=0)==directory,
            "Нельзя обновлять файлы через ссылку или перенаправление.");
    }
    static bool CheckInstallation(string root) {
        for(var d=new DirectoryInfo(root);d!=null;d=d.Parent) Regular(d.FullName,true);
        if(InSystem)Regular(SystemDir(root),true);
        var dir=Path.GetDirectoryName(Target(root,Emulator));
        if(Directory.Exists(dir)) Regular(dir,true);
        else Require(!File.Exists(dir));
        // A 0.9.25 updater can only replace the root binaries. Its first
        // 0.9.26 launch therefore still has a root-level emulator.
        var nested=Target(root,Emulator);
        bool legacy=!File.Exists(nested) && !Directory.Exists(nested);
        Require(!InSystem || !legacy);
        for(int i=0;i<Names.Length;i++) Regular(Installed(root,i,legacy),false);
        return legacy;
    }
    static string Installed(string root,int i,bool legacy) =>
        legacy && i==Emulator ? Path.Combine(root,LegacyEmulator) : Target(root,i);
    static void Inspect(string path, Version version, bool bootstrap) {
        using(var file=File.OpenRead(path))
        using(var r=new BinaryReader(file)) {
            Require(file.Length>=1024 && file.Length<=192*MiB && r.ReadUInt16()==0x5a4d);
            file.Position=0x3c;
            uint offset=r.ReadUInt32();
            Require(offset>=64 && offset+26L<=file.Length);
            file.Position=offset;
            Require(r.ReadUInt32()==0x4550 && r.ReadUInt16()==(bootstrap?0x14c:0x8664),"Нужна сборка для Windows x64.");
            file.Position=offset+22;
            Require((r.ReadUInt16() & 0x2002)==2 && r.ReadUInt16()==(bootstrap?0x10b:0x20b));
        }
        if(bootstrap){
            var info=FileVersionInfo.GetVersionInfo(path);
            Require(new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart)==version,
                "Версия программы запуска не совпадает с версией выпуска.");
        } else if(version!=null) {
            var id=AssemblyName.GetAssemblyName(path);
            Require(Same(id.Name,"SF3-Next") && id.Version==version,"Версия клиента не совпадает с версией выпуска.");
        }
    }
    static void Extract(ZipArchiveEntry entry,string target) {
        Require(entry.Length>=1024 && entry.Length<=192*MiB && entry.CompressedLength>0);
        Require((entry.ExternalAttributes & (int)FileAttributes.ReparsePoint)==0 &&
                ((entry.ExternalAttributes>>16)&0xf000)!=0xa000);
        using(var src=entry.Open())
        using(var dst=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            var buffer=new byte[81920];
            long remaining=entry.Length;
            while(remaining>0){
                int got=src.Read(buffer,0,(int)Math.Min(remaining,buffer.Length));
                Require(got>0); dst.Write(buffer,0,got); remaining-=got;
            }
            Require(src.ReadByte()==-1); dst.Flush(true);
        }
    }
    // Called on a worker. Hash and decode the same open stream, never reopen the downloaded path.
    internal static string Prepare(string zipPath,string sha256,Version version,bool? portable=null) {
        lock(Gate) {
            Require(prepared==null,"Уже подготовлено другое обновление.");
            Require(Same(Path.GetFileName(Self),Client));
            CheckInstallation(Home);
            var p=new Package(Path.Combine(Home,Prefix+Guid.NewGuid().ToString("N")),sha256,version);
            using(var src=File.OpenRead(zipPath)) {
                Require(src.Length>0 && src.Length<=256*MiB,"Некорректный размер обновления.");
                Require(Hash(src)==p.Digest,"Контрольная сумма обновления не совпала. Загрузите файл заново.");
                src.Position=0;
                using(var zip=new ZipArchive(src,ZipArchiveMode.Read,true)) {
                    Require(zip.Entries.Count<=4096);
                    var items=new ZipArchiveEntry[Names.Length];
                    bool flat=false;
                    foreach(var entry in zip.Entries) {
                        var name=entry.FullName;
                        Require(name.Length>0 && name.Length<=1024 && name[0]!='/' &&
                                name.IndexOfAny(new[]{'\\',':','\0'})<0 &&
                                !name.Split('/').Any(s=>s==".." || s=="."));
                        // A legacy archive and a portable archive may each contain
                        // one emulator. Mixed, repeated or case-folded names fail.
                        if(Same(name,LegacyEmulator)){
                            Require(!InSystem && name==LegacyEmulator);
                            flat=true;
                            name=Names[Emulator];
                        }
                        int i=Array.FindIndex(Names,n=>Same(name,n));
                        if(i<0)continue;
                        Require(items[i]==null && name==Names[i],"В архиве есть неверно названный или повторяющийся EXE.");
                        items[i]=entry;
                    }
                    Require(items.All(x=>x!=null),"В архиве не хватает компонентов SF3 Next.");
                    Require(!portable.HasValue || portable.Value!=flat);
                    Require(items.Sum(x=>x.Length)<=256*MiB);
                    Require(!Directory.Exists(p.Stage));
                    Directory.CreateDirectory(p.Stage);
                    try {
                        Regular(p.Stage,true);
                        for(int i=0;i<Names.Length;i++){
                            Extract(items[i],p.Item(i));
                            bool bootstrap=InSystem && i==2;
                            Inspect(p.Item(i),i==Names.Length-1||bootstrap?p.Target:null,bootstrap);
                            p.Hashes[i]=HashFile(p.Item(i));
                        }
                    } catch { Cleanup(p); throw; }
                }
            }
            prepared=p; return p.Stage;
        }
    }
    static void Cleanup(Package p) {
        try {
            Regular(p.Stage,true);
            for(int i=0;i<Names.Length;i++) File.Delete(p.Item(i));
            File.Delete(Path.Combine(p.Stage,Helper));
            Directory.Delete(p.Stage,false);
        } catch(IOException){} catch(UnauthorizedAccessException){}
    }
    internal static void Discard(string stage) {
        lock(Gate) {
            if(prepared==null || !Same(prepared.Stage,stage))return;
            Cleanup(prepared);prepared=null;
        }
    }
    static void CheckIdle(string root,bool beforeExit=false) {
        using(var me=Process.GetCurrentProcess()) {
            for(int i=0;i<Names.Length;i++) {
                // The initiating client uses sf3-net for its own lobby until normal shutdown.
                if(beforeExit && i==0)continue;
                foreach(var other in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Names[i]))) {
                    using(other) {
                        if(other.Id==me.Id)continue;
                        try {
                            if(other.HasExited)continue;
                            var file=other.MainModule.FileName;
                            if(Same(file,Target(root,i)) || i==Emulator && Same(file,Path.Combine(root,LegacyEmulator)))
                                throw new IOException("Закройте игру и другие окна SF3 Next перед обновлением.");
                        } catch(InvalidOperationException) {} // Process already exited.
                    }
                }
            }
        }
    }
    static void VerifyPrepared(Package p) {
        Regular(p.Stage,true);
        for(int i=0;i<Names.Length;i++) Require(HashFile(p.Item(i))==p.Hashes[i],
            "Файлы обновления изменились после проверки.");
    }
    internal static void Launch(string stage,string sha256,Version version) {
        lock(Gate) {
            var p=prepared;
            Require(p!=null && Same(stage,p.Stage) && Normalize(sha256)==p.Digest && CheckVersion(version)==p.Target);
            CheckInstallation(Home);
            CheckIdle(Home,true);
            VerifyPrepared(p);
            string helper=Path.Combine(stage,Helper);
            File.Copy(Self,helper,false);
            var cfg=new ProcessStartInfo(helper,"--apply-update"){
                WorkingDirectory=stage,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true
            };
            using(var me=Process.GetCurrentProcess())
            using(var child=StartChecked(cfg,HashFile(Self))){
                Require(child!=null);
                using(var input=child.StandardInput){
                    // Neither the target path nor the release identity is read from command-line arguments.
                    string nonce=Path.GetFileName(stage).Substring(Prefix.Length);
                    input.WriteLine(string.Join(" ",new[]{nonce,me.Id.ToString(),p.Digest,p.Target.ToString()}.Concat(p.Hashes)));
                    input.Flush();
                    var ready=child.StandardOutput.ReadLineAsync();
                    Require(ready.Wait(12000) && ready.Result=="READY "+nonce,
                        "Не удалось запустить помощник обновления. Проверьте права на папку клиента.");
                    input.WriteLine("APPLY "+nonce);input.Flush();
                    prepared=null; // Ownership passes to the helper. The caller now exits.
                }
            }
        }
    }
    // A redirected stdout pipe connects this child to the actual launcher. A PID in arguments alone is not evidence.
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern IntPtr GetStdHandle(int standardHandle);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool GetNamedPipeServerProcessId(IntPtr pipe,out uint id);
    static Process StartChecked(ProcessStartInfo cfg,string expected) {
        Regular(cfg.FileName,false);
        using(var file=File.OpenRead(cfg.FileName)) {
            Require(Hash(file)==expected,"Файл запуска изменился.");
            return Process.Start(cfg);
        }
    }
    // The launcher process can exit before Windows releases its image. Retry
    // individual operations only, never restart an already partly applied plan.
    static bool FileBusy(Exception error) {
        const int sharing=32, locked=33;
        if(error is System.ComponentModel.Win32Exception win)
            return win.NativeErrorCode==sharing || win.NativeErrorCode==locked;
        const int fromWin32=unchecked((int)0x80070000);
        return error is IOException &&
            (error.HResult==(fromWin32|sharing) || error.HResult==(fromWin32|locked));
    }
    static void RetryBusy(Action operation) {
        var elapsed=Stopwatch.StartNew();
        for(;;) {
            try { operation(); return; }
            catch(Exception e) when(FileBusy(e) && elapsed.ElapsedMilliseconds<5000) {
#if INSTALL_TEST
                File.WriteAllText(Path.Combine(Home,"test-busy"),"");
#endif
                System.Threading.Thread.Sleep(100);
            }
        }
    }
    static void WithInstallLock(string root,Action work) {
        string key;
        using(var path=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant())))key=Hash(path);
        using(var mutex=new System.Threading.Mutex(false,@"Local\SF3NextUpdate_"+key)){
            bool acquired;
            try{acquired=mutex.WaitOne(12000);}
            catch(System.Threading.AbandonedMutexException){acquired=true;}
            Require(acquired,"SF3 Next is installing an update. Try again shortly.");
            try{work();}finally{mutex.ReleaseMutex();}
        }
    }
    // The managed client is installed last. This tiny journal is durable before
    // touching the first file. Never run or trust code named by a journal.
    const string Journal=".sf3-update-active";
    const string Manifest="SHA256SUMS.txt";
    internal static string[] ComponentHashes()=>Embedded("");
    static string[] Embedded(string clientHash){
#if INSTALL_TEST || RELEASE_STUB
        // Every test executable in each set is a byte-for-byte copy.
        return Enumerable.Repeat(clientHash,Names.Length).ToArray();
#else
        var expected=new string[Names.Length];
        expected[Names.Length-1]=clientHash;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("update.hashes")){
            if(stream==null)return null; // Optional in standalone developer builds.
            using(var reader=new StreamReader(stream)){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(!InSystem && line.Length>66){
                        if(line.Substring(66)=="SF3-Next.exe")continue;
                        if(line.Substring(66)=="system/sf3-net.exe")line=line.Substring(0,66)+"sf3-net.exe";
                    }
                    int i=Array.FindIndex(Names,n=>line.EndsWith("  "+n,StringComparison.Ordinal));
                    Require(i>=0 && expected[i]==null && line.Length==66+Names[i].Length);
                    expected[i]=Normalize(line.Substring(0,64));
                }
            }
        }
        Require(expected.All(s=>s!=null));
        return expected;
#endif
    }
    static void WriteNew(string path,string text) {
        byte[] bytes=new System.Text.UTF8Encoding(false).GetBytes(text);
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            f.Write(bytes,0,bytes.Length);
            f.Flush(true);
        }
    }
    static void BeginCommit(string root,Package p,string[] old,bool legacy){
        string path=Path.Combine(p.Stage,"commit.pending");
        var fields=new[]{Path.GetFileName(p.Stage),legacy?"1":"0"}.Concat(old).Concat(p.Hashes);
        WriteNew(path,string.Join(" ",fields));
        File.Move(path,Path.Combine(root,Journal)); // Atomic. Never overwrite another transaction.
    }
    static void Recover(string root,string marker){
        Regular(marker,false);
        Require(new FileInfo(marker).Length<=1024);
        var parts=File.ReadAllText(marker).Split(' ');
        Require(parts.Length==2+Names.Length*2 && Regex.IsMatch(parts[0],@"\A\.sf3-update-[0-9a-f]{32}\z")
            && (parts[1]=="0" || parts[1]=="1"));
        string stage=Path.Combine(root,parts[0]),backup=Path.Combine(stage,"backup");
        Regular(stage,true);Regular(backup,true);
        bool legacy=parts[1]=="1";
        Require(!InSystem || !legacy);
        var old=parts.Skip(2).Take(Names.Length).Select(Normalize).ToArray();
        var next=parts.Skip(2+Names.Length).Select(Normalize).ToArray();
        var trusted=Embedded(HashFile(Self));
        // All executable hashes must match the running build's own embedded
        // pins. No external file can authorize installing executable bytes.
        Require(trusted!=null && (trusted.SequenceEqual(old)||trusted.SequenceEqual(next)));
        bool rollBack=trusted.SequenceEqual(old);
        CheckIdle(root);
        for(int i=0;i<Names.Length-1;i++){
            string target=Target(root,i);
            string original=Installed(root,i,legacy);
            if(rollBack && legacy && i==Emulator && File.Exists(original)){
                Require(!File.Exists(target) && HashFile(original)==old[i]);continue;
            }
            Regular(Path.GetDirectoryName(target),true);
            string current=HashFile(target);
            if(current!=trusted[i]){
                Require(rollBack && current==next[i]);
                string copy=Installed(backup,i,legacy);
                Regular(Path.GetDirectoryName(copy),true);
                Require(HashFile(copy)==trusted[i]);
                string temp=Path.Combine(stage,Path.GetRandomFileName());
                File.Copy(copy,temp,false);
                Require(HashFile(temp)==trusted[i]);
                File.Replace(temp,target,null);
                Require(HashFile(target)==trusted[i]);
            }
            if(rollBack && legacy && i==Emulator)File.Move(target,original);
        }
        File.Delete(marker);
    }
    // Older launchers also replace only the three binaries. Reconcile their
    // rows on the first new launch. Keep every other shipped hash intact, even
    // for locally edited configs. Do not bless arbitrary local executables.
    static void RefreshManifest(string root){
        string file=Path.Combine(root,Manifest);
        // A rolled-back legacy install still has its original flat layout.
        // Leave its existing manifest unchanged until migration commits.
        if(!File.Exists(file)||!File.Exists(Target(root,Emulator)))return;
        Regular(file,false);
        Require(new FileInfo(file).Length<=MiB);
        var lines=File.ReadAllLines(file);
        var hashes=Embedded(HashFile(Self));
        if(hashes==null)return;
        var seen=new bool[Names.Length];
        bool changed=false;
        for(int n=0;n<lines.Length;n++){
            string line=lines[n];
            if(line.Length<=66 || line.Substring(64,2)!="  ")continue;
            string name=line.Substring(66);
            int i=Same(name,LegacyEmulator)?Emulator:Array.FindIndex(Names,s=>Same(s,name));
            if(i<0)continue;
            Require(!seen[i]);seen[i]=true;
            if(!Same(line.Substring(0,64),hashes[i]) || name!=Names[i]){
                changed=true;
                lines[n]=hashes[i]+"  "+Names[i];
            }
        }
        if(!changed || !seen.All(v=>v))return;
        Regular(Path.GetDirectoryName(Target(root,Emulator)),true);
        for(int i=0;i<Names.Length-1;i++)Require(HashFile(Target(root,i))==hashes[i]);
        string temp=Path.Combine(root,Path.GetRandomFileName());
        WriteNew(temp,string.Join(Environment.NewLine,lines)+Environment.NewLine);
        try{File.Replace(temp,file,null);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void OnStartup(){
        if(!Same(Path.GetFileName(Self),Client))return;
        string root=Home,marker=Path.Combine(root,Journal);
        // Scanning stage names alone cannot authorize recovery.
        if(!File.Exists(marker) && !Directory.EnumerateDirectories(root,Prefix+"*").Any())return;
        for(var d=new DirectoryInfo(root);d!=null;d=d.Parent)Regular(d.FullName,true);
        if(InSystem)Regular(SystemDir(root),true);
        WithInstallLock(root,()=>{
            RetryBusy(()=>{if(File.Exists(marker))Recover(root,marker);});
            RetryBusy(()=>RefreshManifest(root));
        });
    }
    static void Install(string root,Package p) {
        CheckInstallation(root);
        // sf3-net may still be shutting down when the last window exits.
        for(int i=0;;i++) {
            try {CheckIdle(root);break;}
            catch(IOException) when(i<20){System.Threading.Thread.Sleep(100);}
        }
        RetryBusy(()=>VerifyPrepared(p));
        string backup=Path.Combine(p.Stage,"backup");
        Require(!Directory.Exists(backup));
        Directory.CreateDirectory(backup);Regular(backup,true);
        bool legacy=CheckInstallation(root);
        string[] old=new string[Names.Length];
        // Preserve the full relative layout in the backup before replacing anything.
        if(InSystem){Directory.CreateDirectory(SystemDir(backup));Regular(SystemDir(backup),true);}
        if(!legacy) {
            var dir=Path.GetDirectoryName(Target(backup,Emulator));
            Directory.CreateDirectory(dir); Regular(dir,true);
        }
        for(int i=0;i<Names.Length;i++){
            string source=Installed(root,i,legacy);
            string copy=Installed(backup,i,legacy);
            RetryBusy(()=>{
                Regular(source,false);
                using(var f=new FileStream(source,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                    old[i]=Hash(f);
                File.Copy(source,copy,false);
            });
            RetryBusy(()=>Require(HashFile(copy)==old[i]));
        }
#if INSTALL_TEST
        if(File.Exists(Path.Combine(root,"test-hold-replace"))){
            File.WriteAllText(Path.Combine(p.Stage,"test-ready-replace"),"");
            var wait=Stopwatch.StartNew();
            while(!File.Exists(Path.Combine(p.Stage,"test-continue"))){
                Require(wait.ElapsedMilliseconds<6000);
                System.Threading.Thread.Sleep(40);
            }
        }
#endif
        CheckIdle(root);
        Require(CheckInstallation(root)==legacy);
        BeginCommit(root,p,old,legacy);
        int last=-1;
        try {
            for(int i=0;i<Names.Length;i++){
                string source=Installed(root,i,legacy), target=Target(root,i);
                string parent=Path.GetDirectoryName(target);
                if(legacy && i==Emulator) Directory.CreateDirectory(parent);
                // A legacy move can succeed even when a subsequent replace
                // is blocked. Only move once, and include it in rollback.
                if(legacy && i==Emulator) RetryBusy(()=>{
                    CheckIdle(root);
                    Regular(parent,true);Regular(p.Stage,true);
                    Require(HashFile(source)==old[i] && HashFile(p.Item(i))==p.Hashes[i]);
                    File.Move(source,target);
                    last=i;
                });
                RetryBusy(()=>{
                    CheckIdle(root);
                    Regular(parent,true);Regular(p.Stage,true);
                    Require(HashFile(target)==old[i] && HashFile(p.Item(i))==p.Hashes[i]);
                    last=i;File.Replace(p.Item(i),target,null);
                });
                RetryBusy(()=>Require(HashFile(target)==p.Hashes[i]));
#if INSTALL_TEST
                if(File.Exists(Path.Combine(root,"test-rollback-"+i)))throw new IOException("Injected test failure");
                if(File.Exists(Path.Combine(root,"test-interrupt-"+i)))Process.GetCurrentProcess().Kill();
#endif
            }
            RetryBusy(()=>{
                CheckIdle(root);
                using(var child=StartChecked(new ProcessStartInfo(Target(root,Names.Length-1)){
                    WorkingDirectory=root,UseShellExecute=false
                },p.Hashes[Names.Length-1])) Require(child!=null);
            });
        } catch(Exception failure) {
            bool restored=true;
            for(int i=last;i>=0;i--){
                string target=Target(root,i);
                try {
                    Regular(Path.GetDirectoryName(target),true);
                    bool mustRestore=false;
                    RetryBusy(()=>mustRestore=!File.Exists(target)||HashFile(target)!=old[i]);
                    if(mustRestore){
                        string copy=Installed(backup,i,legacy);
                        Regular(Path.GetDirectoryName(copy),true);
                        string restore=Path.Combine(p.Stage,Path.GetFileName(Names[i])+".restore");
                        RetryBusy(()=>{
                            Require(HashFile(copy)==old[i]);
                            File.Copy(copy,restore,false);
                        });
                        RetryBusy(()=>{
                            Regular(Path.GetDirectoryName(target),true);Regular(p.Stage,true);
                            Require(HashFile(restore)==old[i]);
                            if(File.Exists(target))File.Replace(restore,target,null);
                            else File.Move(restore,target);
                        });
                        RetryBusy(()=>Require(HashFile(target)==old[i]));
                    }
                    if(legacy && i==Emulator) RetryBusy(()=>File.Move(target,Installed(root,i,true)));
                } catch(Exception){restored=false;}
            }
            if(restored)File.Delete(Path.Combine(root,Journal));
            throw new IOException((restored?"Предыдущая версия сохранена.":"Не удалось восстановить все файлы. Резервная копия находится в "+backup)+
                Environment.NewLine+failure.Message,failure);
        }
        File.Delete(Path.Combine(root,Journal));
    }
    internal static bool Handle(string[] args) {
        if(args==null || args.Length==0 || args[0]!="--apply-update"){
            OnStartup();return false;
        }
        bool committed=false;
        try {
            uint sender;
            Require(args.Length==1 && Same(Path.GetFileName(Self),Helper));
            Require(GetNamedPipeServerProcessId(GetStdHandle(-11),out sender));
            string stage=Home,leaf=Path.GetFileName(stage);
            Require(Regex.IsMatch(leaf,@"\A\.sf3-update-[0-9a-f]{32}\z"));
            string nonce=leaf.Substring(Prefix.Length);
            var root=Directory.GetParent(stage).FullName;
            CheckInstallation(root);
            Require(HashFile(Self)==HashFile(Target(root,Names.Length-1)));
            var line=Console.ReadLine();
            Require(line!=null && line.Length<512);
            var fields=line.Split(' ');
            Require(fields.Length==4+Names.Length && fields[0]==nonce && sender.ToString()==fields[1]);
            var p=new Package(stage,fields[2],Version.Parse(fields[3]));
            for(int i=0;i<Names.Length;i++)p.Hashes[i]=Normalize(fields[4+i]);
            using(var parent=Process.GetProcessById((int)sender)){
                Require(Same(parent.MainModule.FileName,Target(root,Names.Length-1)));
                VerifyPrepared(p);
                Console.WriteLine("READY "+nonce);Console.Out.Flush();
                Require(Console.ReadLine()=="APPLY "+nonce);
                committed=true;
                Require(parent.WaitForExit(30000),"Клиент ещё работает. Закройте его и повторите обновление.");
            }
            WithInstallLock(root,()=>Install(root,p));
        } catch(Exception error){
            Environment.ExitCode=1;
            if(committed) {
#if INSTALL_TEST
                File.WriteAllText(Path.Combine(Home,"test-error.txt"),error.Message);
#else
                System.Windows.Forms.MessageBox.Show("Не удалось установить обновление SF3 Next."+Environment.NewLine+error.Message,
                    "SF3 Next",System.Windows.Forms.MessageBoxButtons.OK,System.Windows.Forms.MessageBoxIcon.Warning);
#endif
            }
        }
        return true;
    }
}
}

