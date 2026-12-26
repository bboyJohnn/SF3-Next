using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Windows;

namespace Next {
internal sealed class StartupProfile : IDisposable {
    internal readonly int Number;
    internal Mutex Seat;
    internal string Failure;
    readonly bool provision;
    static readonly string KeyDirectory=ProfileKeys.Folder(Session.Local);
    static string Key(int number)=>ProfileKeys.Key(Session.Local,number);
    static string Receipt(int number)=>Path.Combine(Session.Local,"client","account-"+number+".id");
    // Slot numbers belong to a Windows data directory, not to the server.
    internal static string Slot(int n)=>ProfileKeys.Slot(Session.Local,n);
    internal StartupProfile(int first) {
        // This runs before choosing a slot, reading setup or offering account restore.
        // Never allow an unreadable old key to look like a brand-new player.
        try{ProfileKeys.Migrate(Session.Local);}
        catch(ProfileKeys.Busy e){
            throw new InvalidOperationException(Lang.Get("Закройте другие окна SF3 Next и запустите клиент снова для переноса профилей."),e);
        }catch(ProfileKeys.Conflict e){
            throw new InvalidOperationException(string.Format(Lang.Get("В папках relay-test и profiles разные ключи p{0}.key. Оба сохранены. Проверьте резервные копии."),e.Seat),e);
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){
            string problem=Lang.Get("Перенос профилей не завершён. Проверьте ключи и доступ к папкам, затем повторите запуск.");
            if(e is ProfileKeys.InvalidKey invalid)problem+=" (p"+invalid.Seat+".key)";
            throw new InvalidOperationException(problem+Environment.NewLine+Session.Local,e);
        }
        bool empty=first==1&&!File.Exists(Key(1))&&(File.Exists(Receipt(1))||!Enumerable.Range(2,8).Any(n=>File.Exists(Key(n))));
        for(int n=first;n<=9;n++){
            if(!File.Exists(Key(n))&&!(empty&&n==1))continue;
            var slot=new Mutex(false,Slot(n));
            bool mine=false;
            try{mine=slot.WaitOne(0);}catch(AbandonedMutexException){mine=true;}
            if(mine){Number=n;Seat=slot;provision=empty;break;}
            slot.Dispose();
        }
    }
    static bool RegularKey(string path){
        var info=new FileInfo(path);
        return info.Exists&&info.Length==32&&(info.Attributes&FileAttributes.ReparsePoint)==0;
    }
    // A receipt helps distinguish a brand-new installation from a lost key.
    // The local ID is informational only and never authorizes a request.
    internal static void Record(int number,string id){
        if(number<1||number>9||id==null||!Regex.IsMatch(id,@"\A[0-9a-f]{16}\z"))return;
        try{
            var dest=Receipt(number);
            if(File.Exists(dest))return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(Encoding.ASCII.GetBytes(id),0,16);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Prepare(){
        if(Number==0)return;
        string broken=Lang.Get("Ключ профиля отсутствует или повреждён. Восстановите его из своей резервной копии.");
        Failure=Lang.Get("Не удалось создать ключ профиля. Проверьте доступ к локальной папке.");
        try{
            string dest=Key(Number);
            if(!provision||File.Exists(dest)){
                Failure=RegularKey(dest)?null:broken;
                return;
            }
            if(File.Exists(Receipt(Number))){Failure=broken;return;}
            var root=UpdateInstall.SystemDir(UpdateInstall.InstallRoot);
            string exe=Path.Combine(root,"sf3-net.exe");
            if(!File.Exists(exe)){Failure=Lang.Get("Рядом с клиентом нужен sf3-net.exe.");return;}
            if(!File.Exists(Path.Combine(root,"server","relay","ca.der"))){
                Failure=Lang.Get("Нет сертификата server\\relay\\ca.der.");return;
            }
            Directory.CreateDirectory(KeyDirectory);
            if((File.GetAttributes(Session.Local)&FileAttributes.ReparsePoint)!=0||
               (File.GetAttributes(KeyDirectory)&FileAttributes.ReparsePoint)!=0)return;
            string temp=Path.Combine(KeyDirectory,Guid.NewGuid().ToString("N")+".tmp");
            try{
                var config=new System.Diagnostics.ProcessStartInfo(exe,"keygen \""+temp+"\""){
                    WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardOutput=true,RedirectStandardError=true
                };
                using(var child=System.Diagnostics.Process.Start(config)){
                    if(child==null)return;
                    if(!child.WaitForExit(6000)){
                        if(!child.HasExited){child.Kill();child.WaitForExit(1000);}
                        return;
                    }
                    if(child.ExitCode!=0||!RegularKey(temp))return;
                }
                // Atomic publication without replacing any existing player key.
                File.Move(temp,dest);
                Failure=null;
                // Failed video setup must never invalidate a successfully created key.
                try { EmulatorOptions.InitializeNewProfile(Path.Combine(Session.Local,"standalone")); }
                catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||
                    e is System.Security.SecurityException){System.Diagnostics.Trace.TraceWarning("SF3 Next: video settings unavailable.");}
            }finally{
                if(File.Exists(temp))File.Delete(temp);
            }
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||
              e is System.ComponentModel.Win32Exception||e is InvalidOperationException){}
    }
    public void Dispose(){
        if(Seat!=null){Seat.ReleaseMutex();Seat.Dispose();Seat=null;}
    }
}

internal sealed class GameSetup {
    internal static readonly string DefaultFolder=Path.Combine(UpdateInstall.InstallRoot,"ROMs");
    internal static string Active=DefaultFolder;
    internal readonly string Config,NickFile,FolderFile;
    internal readonly int Number;
    internal readonly string Nick,Folder;
    internal readonly bool First;
    internal GameSetup(string config,int account) {
        Config=config;Number=account==0?1:account;
        NickFile=Path.Combine(config,"profile-"+Number+".txt");
        FolderFile=Path.Combine(config,"rom-directory.txt");
        var name=Read(NickFile);
        var path=Read(FolderFile);
        Folder=string.IsNullOrEmpty(path)?DefaultFolder:path;
        Nick=ValidNick(name)?name:"";
        First=Nick.Length==0||string.IsNullOrEmpty(path);
    }
    static string Read(string path){
        try{
            var f=new FileInfo(path);
            if(f.Exists&&f.Length<=4096&&(f.Attributes&FileAttributes.ReparsePoint)==0)
                return File.ReadAllText(path,Encoding.UTF8).Trim();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return "";
    }
    internal static bool ValidNick(string name)=>!string.IsNullOrEmpty(name)&&!TextPolicy.Blocked(name)&&Regex.IsMatch(name,@"\A[A-Za-zА-Яа-яЁё0-9_-]{2,20}\z");
    internal static string Normalize(string raw){
        try{
            string s=(raw??"").Trim().Trim('"');
            if(s.Length<3||s.IndexOfAny(new[]{'\0','\r','\n','"'})>=0||
                !Regex.IsMatch(s,@"\A(?:[a-zA-Z]:[\\/]|\\\\[^\\?.][^\\]*\\[^\\]+)"))return "";
            string full=Path.GetFullPath(s);
            string file=Path.GetFileName(full);
            if(file.Equals("sfiii3.zip",StringComparison.OrdinalIgnoreCase)||file.Equals("sfiii3nr1.zip",StringComparison.OrdinalIgnoreCase))
                full=Path.GetDirectoryName(full);
            while(full.Length>Path.GetPathRoot(full).Length&&full.EndsWith("\\"))full=full.Substring(0,full.Length-1);
            return full;
        }catch(ArgumentException){}catch(IOException){}catch(NotSupportedException){}catch(System.Security.SecurityException){}
        return "";
    }
    internal static string Inspect(string folder){
        if(string.IsNullOrEmpty(folder))return "folder";
        if(folder.Length>226)return "long";
        if(Encoding.Default.GetString(Encoding.Default.GetBytes(folder))!=folder)return "encoding";
        return RomCheck.Validate(folder);
    }
    internal static string Describe(string error){
        if(error==null)return Lang.Get("Игра проверена");
        if(error=="long")return Lang.Get("Слишком длинный путь к игре.");
        if(error=="encoding")return Lang.Get("Папка недоступна. Укажите новое расположение игры.")+" (Windows "+Encoding.Default.WebName+")";
        var parts=error.Split(':');
        if(parts.Length!=2)return Lang.Get("Папка недоступна. Укажите новое расположение игры.");
        string format;
        switch(parts[1]){
            case "missing":format="Не найден файл {0}.";break;
            case "access":format="Нет доступа к файлу {0}. Закройте архив и повторите проверку.";break;
            case "corrupt":format="Архив {0} повреждён или не читается.";break;
            case "version":format="Версия {0} не подходит. Нужна Japan 990512, No CD.";break;
            default:format="В архиве {0} есть повторяющиеся или лишние файлы.";break;
        }
        return string.Format(Lang.Get(format),parts[0]);
    }
    static void Write(string file,string value){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,value,new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    // Called only for the same normalized folder that just passed the full audit.
    internal void Remember(string folder,string name){
        if(name!=null&&!ValidNick(name))throw new ArgumentException();
        if(name!=null&&name!=Read(NickFile))Write(NickFile,name);
        if(folder!=Read(FolderFile))Write(FolderFile,folder);
        Active=folder;
    }
    internal static string IniLine(string folder)=>"szAppRomPaths[0] "+folder.TrimEnd('\\')+"\\";
}

internal sealed partial class Shell {
    internal static bool LabRun(string[] args){
        return args.FirstOrDefault()=="--preview"||
            (args.Length==2&&Regex.IsMatch(args[0],@"\A--test-(seat[1-9]|host|join|offline|play[12])\z")&&Guid.TryParseExact(args[1],"N",out _));
    }
    static StartupProfile startupProfile;
    static int RunInteractive(Application app,string[] args){
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        using(var lease=new StartupProfile(args.FirstOrDefault()=="--viewer"?9:1)){
            startupProfile=lease;
            var config=new GameSetup(Path.Combine(Session.Local,"client"),lease.Number);
            if(lease.Number==0&&config.First){
                MessageBox.Show(Lang.Get("Этот профиль занят в другом окне."),"SF3 Next");
                return 0;
            }
            StartupDialog.RestoreAccount=owner=>AccountWindow.Run(owner,lease.Number,false);
            var setup=new StartupDialog(config,StartupDialog.Kind.Start);
            if(setup.ShowDialog()!=true)return 0;
            lease.Prepare();
            var window=new Shell(args);
            app.MainWindow=window;
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            return app.Run(window);
        }
    }
    bool SetupIdle()=>current==null&&viewSession==null&&offer==null&&!SearchBusy&&!closing&&!quitting;
    void InitStartupPanel(){
        InitAccountTools();
        T("GameFolderValue").Text=GameSetup.Active;
        T("GameFolderValue").ToolTip=GameSetup.Active;
        On("GameFolderEdit",()=>ShowStartupDialog(StartupDialog.Kind.Folder));
        On("CheckSystem",()=>ShowStartupDialog(StartupDialog.Kind.Diagnostics));
        On("CheckVersion",()=>ShowStartupDialog(StartupDialog.Kind.Update));
    }
    void ShowStartupDialog(StartupDialog.Kind kind){
        if(!Normal)return;
        if(!SetupIdle()){MessageBox.Show(this,Lang.Get("Закройте игру и другие окна клиента перед обновлением."),"SF3 Next");return;}
        var dialog=new StartupDialog(new GameSetup(Path.Combine(Session.Local,"client"),account),kind,SetupIdle){Owner=this};
        dialog.ShowDialog();
        if(dialog.Installing){Close();return;}
        T("GameFolderValue").Text=GameSetup.Active;
        T("GameFolderValue").ToolTip=GameSetup.Active;
        ShowPage("Settings");
    }
}
}
