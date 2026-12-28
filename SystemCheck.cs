using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Next {
internal sealed class SystemCheck {
    internal const string Windows="https://www.microsoft.com/software-download/windows11";
    internal const string Framework="https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48";
    const string FrameworkHelp="https://learn.microsoft.com/dotnet/framework/install/how-to-determine-which-versions-are-installed";
    internal const string DirectX="https://www.microsoft.com/en-us/download/details.aspx?id=35";
    internal const string Drivers="https://support.microsoft.com/en-us/windows/update-drivers-through-device-manager-in-windows-ec62f46c-ff14-c91d-eead-d7126dc1f7b6";
    internal const string Update="https://support.microsoft.com/en-us/windows/deployment/updates-lifecycle/install-windows-updates";
    internal const string Client="https://github.com/"+ReleaseClient.Repo+"/releases/latest";
    const string Repair="Скачайте архив клиента и полностью распакуйте его в новую папку.";
    const string Retry="Не удалось завершить проверку. Повторите попытку.";
    const string Access="Нет доступа для записи. Выберите папку с правами на запись.";
    const string UpdateWindows="Установите обновления Windows и перезагрузите компьютер.";
    internal sealed class Item {
        internal readonly string Title,Message,Link;
        internal readonly bool Required;
        internal Item(string title,string message,string link,bool required){
            Title=title;Message=message;Link=link;Required=required;
        }
    }
    internal readonly List<Item> Items=new List<Item>();
    internal bool Blocked=>Items.Exists(i=>i.Required);
    void Add(string title,string message,string link=null,bool required=false){
        Items.Add(new Item(title,message,link,required));
    }
    const int Unreadable=-1,Denied=-2;
    static int DecodeRelease(RegistryValueKind kind,object raw){
        return kind==RegistryValueKind.DWord && raw is int release && release>=0 ? release : Unreadable;
    }
    static int ReadVersion(string path,string key,bool dword){
        try{
            using(var hklm=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
            using(var sub=hklm.OpenSubKey(path)){
                if(sub==null)return 0;
                var raw=sub.GetValue(key,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(!dword)return int.TryParse(Convert.ToString(raw),out int value)?value:0;
                // GetValue also returns null for unsupported types. Only a genuinely
                // absent Release should send the player to the installer.
                if(raw==null && !Array.Exists(sub.GetValueNames(),n=>string.Equals(n,key,StringComparison.OrdinalIgnoreCase)))return 0;
                return DecodeRelease(sub.GetValueKind(key),raw);
            }
        }catch(Exception e)when(e is UnauthorizedAccessException||e is System.Security.SecurityException){return Denied;}
        catch(IOException){return Unreadable;}
    }
    internal void Platform(bool x64,int build,int release){
        if(!x64||(build>0&&build<10240))
            Add("Windows x64","Нужна 64-разрядная Windows 10 или 11.",Windows,true);
        else if(build<=0)Add("Windows",Retry);
        if(release<0)Add(".NET Framework  /  HKLM · Release",release==Denied?"Нет доступа к настройкам.":Retry,FrameworkHelp,true);
        else if(release<528040)Add(".NET Framework 4.8","Установите .NET Framework 4.8 или новее и перезапустите клиент.",Framework,true);
    }
    internal void Graphics(bool dx9,string status){
        switch(status){
            case null:break;
            case "d3dx9":Add("Direct3D 9 Alt  /  D3DX9_43.dll","Установите DirectX для старых игр или выберите Direct3D 11 в настройках эмулятора.",DirectX);break;
            case "compiler":Add("Direct3D 11  /  D3DCompiler",UpdateWindows,Update);break;
            case "dx9":case "dx11":Add(dx9?"Direct3D 9":"Direct3D 11",UpdateWindows,Update);break;
            case "driver":Add(dx9?"Direct3D 9":"Direct3D 11","Обновите драйвер видеокарты или смените видеодрайвер в настройках эмулятора.",Drivers);break;
            default:Add("DirectX",Retry);break;
        }
    }
    static bool Writable(string dir){
        try{
            Directory.CreateDirectory(dir);
            using(var probe=new FileStream(Path.Combine(dir,".sf3-"+Guid.NewGuid().ToString("N")+".tmp"),
                FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))probe.WriteByte(0);
            return true;
        }catch(Exception e)when(IsFileError(e)){return false;}
    }
    static bool IsFileError(Exception e)=>e is UnauthorizedAccessException||e is IOException||
        e is System.Security.SecurityException||e is ArgumentException||e is NotSupportedException||e is CryptographicException;
    void Binary(string path,string expected){
        try{
            if(!File.Exists(path)){Add(string.Format(Lang.Get("Не найден файл {0}."),Path.GetFileName(path)),Repair,Client,true);return;}
            using(var input=File.OpenRead(path)){
                if(input.Length>=1024&&input.Length<=192L*1024*1024){
                    if(expected==null)return;
                    using(var sha=SHA256.Create()){
                        var digest=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
                        if(string.Equals(expected,digest,StringComparison.OrdinalIgnoreCase))return;
                    }
                }
            }
        }catch(Exception e)when(IsFileError(e)){}
        Add(string.Format(Lang.Get("Не удалось проверить файл {0}."),Path.GetFileName(path)),Repair,Client,true);
    }
    void Certificate(string path){
        string name=UpdateInstall.InSystem?@"system\server\relay\ca.der":@"server\relay\ca.der";
        // Optional for offline play and independent builds without a hosted relay.
        try{
            if(File.Exists(path)&&new FileInfo(path).Length<=65536){
                byte[] der=File.ReadAllBytes(path);
                if(der.Length>0&&X509Certificate2.GetCertContentType(der)==X509ContentType.Cert){
                    using(var cert=new X509Certificate2(der)){
                        var ext=cert.Extensions["2.5.29.19"] as X509BasicConstraintsExtension;
                        if(ext!=null&&ext.CertificateAuthority&&!cert.HasPrivateKey){
                            var now=DateTime.Now;
                            if(now<cert.NotBefore||now>cert.NotAfter)
                                Add("Relay  /  "+name,"Проверьте дату и время компьютера.",Client);
                            return;
                        }
                    }
                }
            }
        }catch(Exception e)when(IsFileError(e)){}
        Add("Relay  /  "+name,Repair,Client);
    }
    internal void Files(string root,string local,string emulator,string[] pins){
        string system=UpdateInstall.SystemDir(root);
        Binary(Path.Combine(system,"sf3-net.exe"),pins?[0]);
        if(UpdateInstall.InSystem)Binary(Path.Combine(root,"SF3-Next.exe"),pins?[2]);
        Binary(emulator,pins?[1]);
        Certificate(Path.Combine(system,"server","relay","ca.der"));
        if(!Writable(Path.Combine(local,"client"))||!Writable(Path.Combine(local,"standalone")))
            Add("Данные профиля",Access,null,true);
        // Installing updates requires write access here, playing does not.
        if(!Writable(root) || (UpdateInstall.InSystem && (!Writable(system) || !Writable(Path.GetDirectoryName(emulator)))))Add("Папка клиента",Access);
    }
    internal static SystemCheck Inspect(){
        var result=new SystemCheck();
        try{
            result.Platform(Environment.Is64BitOperatingSystem,
                ReadVersion(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",dword:false),
                ReadVersion(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",dword:true));
            result.Files(UpdateInstall.InstallRoot,Session.Local,Session.EmulatorPath,UpdateInstall.ComponentHashes());
        }catch(Exception){result.Add("SF3 Next",Retry,Client,true);}
        try{
            bool dx9=EmulatorOptions.Load()["nVidSelect"]==1;
            result.Graphics(dx9,GraphicsProbe.Check(dx9));
        }catch(Exception){result.Graphics(false,"unknown");}
        return result;
    }
}

internal sealed partial class StartupDialog {
    readonly StackPanel diagnostics=new StackPanel{Visibility=Visibility.Collapsed};
    readonly TextBlock verified=Text("✓  "+Lang.Get("Все компоненты готовы"),13,"#56D99B",true);
    async Task InspectSystem(){
        if(closed||checking)return;
        Lock(true);
        diagnostics.Visibility=Visibility.Collapsed;
        form.Visibility=Visibility.Collapsed;
        verified.Visibility=Visibility.Collapsed;
        heading.Text=Lang.Get("Проверка системы");
        SetStatus("Проверяем компоненты…");
        var report=await Task.Run(()=>SystemCheck.Inspect());
        if(closed)return;
        Lock(false);
        if(report.Items.Count==0&&mode==Kind.Start){
            verified.Visibility=Visibility.Visible;
            verified.Margin=new Thickness(0,0,0,3);
            heading.Text=Lang.Get(config.First?"Добро пожаловать":"Подготовка к запуску");
            await CheckStart();
            return;
        }
        ShowDiagnostics(report);
    }
    void ShowDiagnostics(SystemCheck report){
        diagnostics.Children.Clear();
        diagnostics.Visibility=Visibility.Visible;
        AutomationProperties.SetAutomationId(diagnostics,"SystemReport");
        bool ok=report.Items.Count==0;
        SetStatus(ok?"Все компоненты готовы":report.Blocked?"Требуется исправление":"Можно продолжить",!ok);
        if(ok){
            info.Foreground=Color("#56D99B");
            var list=Text("Windows x64    /    .NET Framework    /    DirectX\nFBNeo    /    Iroh    /    Relay CA",14,"#C9D1D9");
            list.LineHeight=24;
            diagnostics.Children.Add(list);
        }
        foreach(var item in report.Items){
            var card=new StackPanel();
            var label=Text(item.Title,15,item.Required?"#FFA18D":"#EAC54F",true);
            card.Children.Add(label);
            var description=Text(item.Message,14,"#D0D9E3");
            description.Margin=new Thickness(0,5,0,0);
            card.Children.Add(description);
            if(item.Link!=null){
                var link=ActionButton(Lang.Get("Открыть ссылку")+"  ↗  "+new Uri(item.Link).Host,false);
                link.Margin=new Thickness(0,11,0,0);
                link.ToolTip=item.Link;
                link.FontSize=13;
                link.HorizontalAlignment=HorizontalAlignment.Left;
                link.Click+=(s,e)=>OpenHelp(item.Link,card,link);
                var links=new WrapPanel();
                links.Children.Add(link);
                var copy=ActionButton("Скопировать ссылку",false);
                copy.FontSize=13;
                copy.Margin=new Thickness(7,11,0,0);
                copy.Click+=(s,e)=>{
                    try{Clipboard.SetText(item.Link);copy.Content=Lang.Get("Готово");}
                    catch(System.Runtime.InteropServices.COMException){copy.Content=item.Link;}
                };
                links.Children.Add(copy);
                card.Children.Add(links);
            }
            diagnostics.Children.Add(new Border{Background=Color("#0D1117"),CornerRadius=new CornerRadius(7),
                Padding=new Thickness(15,13,15,13),Margin=new Thickness(0,8,0,0),Child=card});
        }
        var actions=new WrapPanel{Margin=new Thickness(0,18,0,4)};
        diagnostics.Children.Add(actions);
        var retry=ActionButton("Повторить",true);
        if(!ok){
            retry.IsDefault=true;
            retry.Margin=new Thickness(0,0,10,5);
            retry.Click+=async(s,e)=>await InspectSystem();
            actions.Children.Add(retry);
        }
        bool proceed=mode==Kind.Start&&!report.Blocked;
        var leave=ActionButton(proceed?"Открыть клиент":"Закрыть",ok);
        leave.IsDefault=ok;
        leave.Click+=async(s,e)=>{
            if(checking||closed)return;
            if(!proceed){Close();return;}
            diagnostics.Visibility=Visibility.Collapsed;
            await CheckStart();
        };
        actions.Children.Add(leave);
        (ok?leave:retry).Focus();
    }
    static void OpenHelp(string url,StackPanel card,Button link){
        // Only constants from the built-in report are used. Never launch an installer.
        try{
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
        }catch(Exception e)when(e is System.ComponentModel.Win32Exception||e is InvalidOperationException||e is System.Security.SecurityException){
            link.Visibility=Visibility.Collapsed;
            var raw=new TextBox{Text=url,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};
            card.Children.Add(raw);
            raw.Focus();raw.SelectAll();
        }
    }
}
}
