using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace Next {
internal sealed partial class StartupDialog : Window {
    internal enum Kind {Start,Folder,Update,Diagnostics}
    internal static Func<StartupDialog,string> RestoreAccount {get;set;}
    readonly GameSetup config;
    readonly TextBlock unavailable=Text("",13,"#FFCC80");
    readonly TextBlock notes=Text("",14,"#C9D1D9");
    readonly ScrollViewer changelog=new ScrollViewer{MaxHeight=156,Margin=new Thickness(0,10,0,0),
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Kind mode;
    readonly Func<bool> idle;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly StackPanel form=new StackPanel(),body=new StackPanel(),box=new StackPanel();
    readonly TextBox name=new TextBox(),folder=new TextBox();
    readonly ComboBox startupLanguage;
    readonly Button restore;
    Exception updateFailure;
    static string RestoreCaption()=>Lang.Code=="ru"?"Восстановить аккаунт":"Restore account";
    readonly TextBlock heading=Text("",25,"#F0F6FC",true),info=Text("",14,"#ADB9C9");
    readonly TextBlock release=Text("",14,"#C9D1D9",true);
    readonly ProgressBar busy=new ProgressBar{Height=3,IsIndeterminate=true,Foreground=Color("#EAC54F"),Background=Color("#242E3C")};
    readonly Button pick=ActionButton("Выбрать папку",false),confirm=ActionButton("Проверить и продолжить",true),
        update=ActionButton("Обновить и перезапустить",true),later=ActionButton("Позже",false);
    readonly StackPanel transferPanel=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,14,0,4)};
    readonly TextBlock amount=Text("",15,"#F0F6FC",true),speed=Text("",15,"#79C0FF",true),percent=Text("",15,"#EAC54F",true);
    readonly ProgressBar downloadBar=new ProgressBar{Minimum=0,Maximum=100,Height=7,Margin=new Thickness(0,9,0,0),
        Foreground=Color("#EAC54F"),Background=Color("#303842"),BorderThickness=new Thickness(0)};
    ReleaseClient candidate;
    bool retryCheck;
    bool closed,writing,checking;
    internal bool Installing {get;private set;}
    static SolidColorBrush Color(string s)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
    static TextBlock Text(string text,double size,string color,bool bold=false)=>new TextBlock{
        Text=Lang.Get(text),Foreground=Color(color),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    static Button ActionButton(string caption,bool primary) {
        var b=new Button{Content=Lang.Get(caption),MinHeight=38,Padding=new Thickness(15,8,15,8),FontWeight=FontWeights.SemiBold,
            Background=Color(primary?"#EAC54F":"#212A36"),Foreground=Color(primary?"#0D1117":"#E6EDF3"),
            BorderBrush=Color(primary?"#EAC54F":"#394554"),Cursor=Cursors.Hand};
        b.Template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
        <Border Name='edge' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='{TemplateBinding Padding}' CornerRadius='6'>
        <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>
        <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.86'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#79C0FF'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.7'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='edge' Property='Opacity' Value='0.55'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
        return b;
    }
    static void Edit(TextBox t,string label,string value){
        t.Text=value;t.FontSize=14;t.Padding=new Thickness(10,6,10,6);t.MinHeight=38;t.VerticalContentAlignment=VerticalAlignment.Center;
        t.BorderBrush=Color("#435064");t.Background=Color("#0D1117");t.Foreground=Color("#F0F6FC");t.CaretBrush=t.Foreground;
        t.IsUndoEnabled=true;
        AutomationProperties.SetName(t,Lang.Get(label));
    }
    static TextBlock Label(string key){
        var t=Text(key,14,"#E6EDF3",true);t.Margin=new Thickness(0,16,0,6);return t;
    }
    internal StartupDialog(GameSetup state,Kind kind,Func<bool> canInstall=null){
        config=state;mode=kind;idle=canInstall??(()=>true);
        Icon=ClientTheme.Emblem;
        Title="SF3 Next   /   "+ReleaseClient.Current.ToString(3);
        FontFamily=new FontFamily("Segoe UI");FontSize=14;
        Background=Color("#161B22");Width=Math.Min(606,SystemParameters.WorkArea.Width*.96);
        SizeToContent=SizeToContent.Height;MaxHeight=SystemParameters.WorkArea.Height*.94;
        ResizeMode=ResizeMode.CanMinimize;WindowStartupLocation=mode==Kind.Start?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
        UseLayoutRounding=true;
        var host=new DockPanel();
        DockPanel.SetDock(busy,Dock.Top);host.Children.Add(busy);
        host.Children.Add(new ScrollViewer{Focusable=false,Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=MaxHeight-49});
        Content=host;
        KeyboardNavigation.SetTabNavigation(host,KeyboardNavigationMode.Cycle);
        name.TabIndex=0;folder.TabIndex=1;pick.TabIndex=2;confirm.TabIndex=3;update.TabIndex=4;later.TabIndex=5;
        body.Margin=new Thickness(28,22,28,24);
        var header=new DockPanel();
        var emblem=new Image{Source=Icon,Width=32,Height=32,Margin=new Thickness(0,0,9,0)};
        RenderOptions.SetBitmapScalingMode(emblem,BitmapScalingMode.HighQuality);
        DockPanel.SetDock(emblem,Dock.Left);header.Children.Add(emblem);
        var version=Text("v"+ReleaseClient.Current.ToString(3),13,"#95A3B5",true);
        DockPanel.SetDock(version,Dock.Right);header.Children.Add(version);
        header.Children.Add(Text("SF3 NEXT    /    3RD STRIKE",13,"#EAC54F",true));body.Children.Add(header);
        var welcome=new DockPanel{Margin=new Thickness(0,9,0,0)};
        if(mode==Kind.Start&&config.First){
            // The main shell's theme isn't loaded yet. Use the same control and startup palette.
            Resources["PaletteText"]=Color("#E6EDF3");Resources["PaletteBlue"]=Color("#79C0FF");
            Resources["PaletteRaised"]=Color("#212A36");Resources["PaletteBorder"]=Color("#394554");
            Resources["PaletteCanvas"]=Color("#0D1117");Resources["PalettePanel"]=Color("#161B22");
            Resources["PaletteSubtle"]=Color("#303842");Resources["PaletteMuted"]=Color("#ADB9C9");
            startupLanguage=Shell.LanguageMenu("StartupLanguage");
            startupLanguage.Width=176;startupLanguage.TabIndex=6;
            startupLanguage.Margin=new Thickness(8,0,0,0);
            startupLanguage.Visibility=Visibility.Collapsed;
            startupLanguage.SelectionChanged+=ChooseLanguage;
            DockPanel.SetDock(startupLanguage,Dock.Right);welcome.Children.Add(startupLanguage);
        }
        welcome.Children.Add(heading);body.Children.Add(welcome);
        info.Margin=new Thickness(0,8,0,4);body.Children.Add(info);
        // Offer updates before any nickname, ROM or registration is required.
        box.Margin=new Thickness(0,16,0,0);body.Children.Add(box);
        body.Children.Add(diagnostics);
        body.Children.Add(form);
        form.Children.Add(verified);
        unavailable.Visibility=Visibility.Collapsed;
        unavailable.Margin=new Thickness(0,8,0,0);
        AutomationProperties.SetAutomationId(unavailable,"UpdateUnavailable");
        form.Children.Add(unavailable);
        Edit(name,"Введите ник",config.Nick);name.MaxLength=20;
        if(kind==Kind.Start&&config.First){
            form.Children.Add(Label("Введите ник"));form.Children.Add(name);
        }
        form.Children.Add(Label("Папка с игрой"));
        var row=new DockPanel();
        DockPanel.SetDock(pick,Dock.Right);pick.Margin=new Thickness(8,0,0,0);row.Children.Add(pick);
        Edit(folder,"Папка с игрой",kind==Kind.Folder?GameSetup.Active:config.Folder);
        row.Children.Add(folder);form.Children.Add(row);
        var hint=Text("Укажите папку с файлами sfiii3.zip и sfiii3nr1.zip.",13,"#ADB9C9");
        hint.Margin=new Thickness(0,7,0,0);form.Children.Add(hint);
        if(mode==Kind.Folder)confirm.Content=Lang.Get("Сохранить папку");
        confirm.IsDefault=true;confirm.Margin=new Thickness(0,21,0,0);
        form.Children.Add(confirm);
        if(mode==Kind.Start && config.First && RestoreAccount!=null){
            restore=ActionButton(RestoreCaption(),false);
            restore.Margin=new Thickness(0,8,0,0);
            AutomationProperties.SetAutomationId(restore,"RestoreAccount");
            restore.Click+=(s,e)=>{
                if(checking || closed)return;
                try{Lang.EnsurePreference();}
                catch(Exception ex)when(ex is IOException||ex is UnauthorizedAccessException){
                    SetStatus("Не удалось сохранить язык.",true);return;
                }
                var restored=RestoreAccount?.Invoke(this);
                if(string.IsNullOrEmpty(restored))return;
                name.Text=restored;
                name.IsReadOnly=true;
                restore.IsEnabled=false;
                folder.Focus();
            };
            form.Children.Add(restore);
        }
        box.Children.Add(release);
        changelog.Content=notes;
        notes.LineHeight=20;
        AutomationProperties.SetAutomationId(notes,"ReleaseNotes");
        box.Children.Add(changelog);
        var stats=new DockPanel();
        DockPanel.SetDock(percent,Dock.Right);stats.Children.Add(percent);
        DockPanel.SetDock(speed,Dock.Right);speed.Margin=new Thickness(10,0,20,0);stats.Children.Add(speed);
        stats.Children.Add(amount);
        transferPanel.Children.Add(stats);transferPanel.Children.Add(downloadBar);
        box.Children.Add(transferPanel);
        AutomationProperties.SetAutomationId(amount,"DownloadAmount");
        AutomationProperties.SetAutomationId(speed,"DownloadSpeed");
        AutomationProperties.SetAutomationId(percent,"DownloadPercent");
        AutomationProperties.SetAutomationId(downloadBar,"DownloadProgress");
        AutomationProperties.SetAutomationId(release,"UpdateVersion");
        AutomationProperties.SetAutomationId(update,"InstallUpdate");
        AutomationProperties.SetAutomationId(later,"UpdateLater");
        var buttons=new WrapPanel{Margin=new Thickness(0,12,0,0)};
        later.Margin=new Thickness(9,0,0,0);buttons.Children.Add(update);buttons.Children.Add(later);box.Children.Add(buttons);
        box.Visibility=Visibility.Collapsed;
        form.Visibility=kind==Kind.Folder?Visibility.Visible:Visibility.Collapsed;
        heading.Text=Lang.Get(kind==Kind.Folder?"Папка с игрой":kind==Kind.Update?"Обновления":state.First?"Добро пожаловать":"Подготовка к запуску");
        pick.Click+=(s,e)=>Browse();
        confirm.Click+=async(s,e)=>await Accept();
        update.Click+=async(s,e)=>{if(retryCheck)await CheckStart();else await Install();};
        later.Click+=(s,e)=>ContinueStartup();
        ContentRendered+=Begin;
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&!writing){e.Handled=true;Close();}};
        Closing+=(s,e)=>{if(writing)e.Cancel=true;};
        Closed+=(s,e)=>{closed=true;stop.Cancel();};
    }
    void ChooseLanguage(object sender,SelectionChangedEventArgs args){
        if(!(startupLanguage.SelectedItem is ComboBoxItem item)||(string)item.Tag==Lang.Code)return;
        try{Lang.Change((string)item.Tag,true);}
        catch(Exception ex)when(ex is IOException||ex is UnauthorizedAccessException){
            foreach(ComboBoxItem option in startupLanguage.Items)
                if((string)option.Tag==Lang.Code){startupLanguage.SelectedItem=option;break;}
            SetStatus("Не удалось сохранить язык.",true);return;
        }
        // Translate labels in place. Never replace the draft or repeat startup checks.
        Shell.RefreshLabels(form);
        AutomationProperties.SetName(startupLanguage,Lang.Get("Язык клиента"));
        heading.Text=Lang.Get("Добро пожаловать");
        verified.Text="✓  "+Lang.Get("Все компоненты готовы");
        if(restore!=null)restore.Content=RestoreCaption();
        if(updateFailure!=null)ShowUpdateFailure();
        if(Lang.IsLabel(info.Text))info.Text=Lang.Refresh(info.Text);
        else SetStatus(GameSetup.Describe(romIssue),romIssue!=null);
    }
    void ShowUpdateFailure(){
        unavailable.Text=UpdateProblem(updateFailure)+(Lang.Code=="ru"?" Можно продолжить и проверить обновления позже в настройках."
            :" Continue now and check again later in Settings.");
        unavailable.Visibility=Visibility.Visible;
    }
    void Browse(){
        using(var d=new System.Windows.Forms.FolderBrowserDialog{Description=Lang.Get("Папка с игрой"),ShowNewFolderButton=false}){
            string current=GameSetup.Normalize(folder.Text);
            if(Directory.Exists(current))d.SelectedPath=current;
            if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK){folder.Text=d.SelectedPath;folder.CaretIndex=folder.Text.Length;}
        }
    }
    void SetStatus(string message,bool error=false){
        info.Text=Lang.Get(message);
        info.Foreground=Color(error?"#FFAA91":"#ADB9C9");
    }
    void Lock(bool value){
        if(startupLanguage!=null)startupLanguage.IsEnabled=!value;
        checking=value;form.IsEnabled=!value;busy.IsIndeterminate=value;busy.Value=value?0:100;
        update.IsEnabled=later.IsEnabled=!value;
    }
    static string UpdateProblem(Exception error){
        bool ru=Lang.Code=="ru";
        if(error is ReleaseClient.RateLimited quota){
            string when=quota.RetryAt.LocalDateTime.ToString("G");
            return ru?"GitHub временно ограничил запросы. Повторите после "+when+"."
                :"GitHub has limited requests. Try again after "+when+".";
        }
        var web=error as System.Net.WebException;
        if(error is TimeoutException||error is OperationCanceledException||web?.Status==System.Net.WebExceptionStatus.Timeout)
            return ru?"GitHub не ответил вовремя. Повторите проверку позже.":"GitHub timed out. Check again later.";
        if(web?.Status==System.Net.WebExceptionStatus.TrustFailure||web?.Status==System.Net.WebExceptionStatus.SecureChannelFailure)
            return ru?"Не удалось установить защищённое соединение с GitHub (TLS). Проверьте дату и время Windows."
                :"Could not establish a secure connection to GitHub (TLS). Check the Windows date and time.";
        if(web?.Status==System.Net.WebExceptionStatus.NameResolutionFailure||web?.Status==System.Net.WebExceptionStatus.ProxyNameResolutionFailure)
            return ru?"Не удалось определить адрес GitHub или прокси. Проверьте DNS и настройки прокси."
                :"Could not resolve GitHub or the proxy. Check DNS and proxy settings.";
        // WebException inherits InvalidOperationException. Check it before
        // classifying malformed release metadata so a proxy outage is actionable.
        if(web!=null)
            return (ru?"Не удалось подключиться к GitHub. Проверьте доступ к api.github.com и настройки прокси."
                :"Could not connect to GitHub. Check access to api.github.com and the proxy settings.")+" ("+web.Status+")";
        if(error is ReleaseClient.HttpFailure response)
            return (ru?"Не удалось получить ответ от GitHub":"GitHub request failed")+" (HTTP "+response.Status+").";
        if(error is InvalidDataException||error is ArgumentException||error is InvalidOperationException)
            return ru?"Не удалось проверить данные выпуска GitHub. Повторите проверку позже."
                :"Could not verify the GitHub release information. Check again later.";
        return ru?"Не удалось связаться с GitHub. Проверьте доступ к api.github.com."
            :"Could not reach GitHub. Check access to api.github.com.";
    }
    async Task<ReleaseClient> CheckOnline(){
        using(var c=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
            int timeout=mode==Kind.Start?5500:12000;
            c.CancelAfter(timeout);
            var task=Task.Run(()=>ReleaseClient.Check(c.Token));
            if(await Task.WhenAny(task,Task.Delay(timeout+200,c.Token))!=task){
                c.Cancel();
                _=task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException();
            }
            return await task;
        }
    }
    async void Begin(object sender,EventArgs args){
        ContentRendered-=Begin;
        if(mode==Kind.Folder){Lock(false);folder.Focus();SetStatus("Укажите папку с файлами sfiii3.zip и sfiii3nr1.zip.");return;}
        if(mode==Kind.Start||mode==Kind.Diagnostics){await InspectSystem();return;}
        await CheckStart();
    }
    string romIssue;
    async Task CheckStart(){
        if(checking||closed)return;
        Lock(true);
        retryCheck=false;
        candidate=null;
        box.Visibility=Visibility.Collapsed;
        form.Visibility=Visibility.Collapsed;
        SetStatus("Проверяем обновления…");
        var remote=CheckOnline();
        if(mode==Kind.Start){
            string path=GameSetup.Normalize(folder.Text);
            romIssue=await Task.Run(()=>GameSetup.Inspect(path));
            if(romIssue==null)GameSetup.Active=path;
        }
        string issue=null;
        try{candidate=await remote;}catch(Exception ex){updateFailure=ex;retryCheck=true;issue=UpdateProblem(ex);}
        if(closed)return;
        Lock(false);
        // GitHub and the lobby are independent. If the optional check fails,
        // keep setup usable and let existing players reach their lobby directly.
        if(candidate==null&&mode==Kind.Start){
            if(retryCheck)ShowUpdateFailure();
            ContinueStartup();return;
        }
        heading.Text=Lang.Get("Обновления");
        SetStatus(retryCheck?issue:
            candidate==null?"Установлена последняя версия":"Обновление из GitHub Releases",retryCheck);
        box.Visibility=Visibility.Visible;
        release.Visibility=candidate==null?Visibility.Collapsed:Visibility.Visible;
        release.Text=candidate==null?"":string.Format(Lang.Get("Доступна версия {0}"),candidate.Version.ToString(3))+"   ·   "+ReleaseClient.Repo;
        notes.Text=candidate?.Notes??"";
        changelog.Visibility=notes.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        changelog.ScrollToTop();
        update.Content=Lang.Get(retryCheck?"Повторить":"Обновить и перезапустить");
        update.Visibility=retryCheck||candidate!=null?Visibility.Visible:Visibility.Collapsed;
        update.IsDefault=false;
        later.Margin=new Thickness(update.Visibility==Visibility.Visible?9:0,0,0,0);
        later.Content=Lang.Get(mode==Kind.Update&&candidate==null?"Закрыть":retryCheck?"Открыть клиент":"Позже");
        later.IsDefault=true;
        later.Focus();
    }
    void ContinueStartup(){
        if(checking||closed)return;
        box.Visibility=Visibility.Collapsed;
        candidate=null;
        later.IsDefault=false;
        if(mode!=Kind.Start||romIssue==null&&!config.First){DialogResult=true;return;}
        heading.Text=Lang.Get(config.First?"Добро пожаловать":"Проверьте файлы игры");
        form.Visibility=Visibility.Visible;
        if(startupLanguage!=null)startupLanguage.Visibility=Visibility.Visible;
        SetStatus(romIssue!=null?GameSetup.Describe(romIssue):"Игра проверена",romIssue!=null);
        if(config.First){name.Focus();name.SelectAll();}else folder.Focus();
    }
    void DrawTransfer(long received,long size,double bytesPerSecond){
        bool ru=Lang.Code=="ru";
        string mb=ru?"МБ":"MB";
        amount.Text=string.Format("{0:0.00} / {1:0.00} {2}",received/1e6,size/1e6,mb);
        speed.Text=bytesPerSecond>=1e6
            ?string.Format("{0:0.00} {1}",bytesPerSecond/1e6,ru?"МБ/с":"MB/s")
            :string.Format("{0:0} {1}",bytesPerSecond/1000,ru?"КБ/с":"kB/s");
        downloadBar.Value=100.0*received/size;
        percent.Text=(100*received/size)+" %";
    }
    async Task Accept(){
        if(checking)return;
        string nick=mode==Kind.Start&&config.First?name.Text.Trim():null;
        if(nick!=null&&TextPolicy.Blocked(nick)){
            SetStatus("Уберите запрещённые слова из ника.",true);name.Focus();return;
        }
        if(nick!=null&&!GameSetup.ValidNick(nick)){
            SetStatus("Ник должен содержать от 2 до 20 символов. Разрешены русские и латинские буквы, цифры, дефис и подчёркивание.",true);
            name.Focus();return;
        }
        var path=GameSetup.Normalize(folder.Text);
        Lock(true);SetStatus("Проверяем файлы игры…");
        try{
            string issue=await Task.Run(()=>GameSetup.Inspect(path));
            if(closed)return;
            if(issue!=null){romIssue=issue;SetStatus(GameSetup.Describe(issue),true);Lock(false);folder.Focus();return;}
            if(!idle()){SetStatus("Закройте игру и другие окна клиента перед обновлением.",true);return;}
            if(nick!=null)Lang.EnsurePreference();
            config.Remember(path,nick);
            DialogResult=true;
        }catch(Exception){SetStatus("Не удалось сохранить настройки. Проверьте права доступа.",true);}
        finally{Lock(false);}
    }
    async Task Install(){
        if(checking||candidate==null)return;
        if(!idle()){SetStatus("Закройте игру и другие окна клиента перед обновлением.",true);return;}
        Lock(true);
        SetStatus("Загрузка обновления…");
        string stage=null;
        var plan=candidate;
        var progress=new ReleaseClient.Transfer();
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        long previousBytes=0,previousMs=0;
        double rate=0;
        void Paint(){
            long bytes=progress.Bytes,now=clock.ElapsedMilliseconds;
            if(bytes<previousBytes){previousBytes=0;previousMs=now;rate=0;}
            if(now-previousMs>=500||bytes==plan.Size&&bytes!=previousBytes){
                rate=1000.0*(bytes-previousBytes)/Math.Max(1L,now-previousMs);
                previousMs=now;previousBytes=bytes;
            }
            DrawTransfer(bytes,plan.Size,rate);
            if(bytes==plan.Size){
                SetStatus("Проверяем обновление…");
                timer.Stop();
            }
        }
        timer.Tick+=(s,e)=>Paint();
        busy.IsIndeterminate=false;
        transferPanel.Visibility=Visibility.Visible;
        Paint();timer.Start();
        try{
            stage=await Task.Run(()=>plan.Download(stop.Token,progress));
            if(!closed)Paint();
            if(closed)return;
            if(!idle()){SetStatus("Закройте игру и другие окна клиента перед обновлением.",true);return;}
            writing=true;
            UpdateInstall.Launch(stage,plan.Digest,plan.Version);
            Installing=true;stage=null;writing=false;
            DialogResult=false;
        }catch(Exception ex){
            if(!closed){
                SetStatus(ex is System.Net.WebException||ex is ReleaseClient.HttpFailure||ex is ReleaseClient.RateLimited?UpdateProblem(ex):
                    "Не удалось установить обновление. Текущая версия сохранена.",true);
                update.Content=Lang.Get("Повторить");
            }
        }finally{
            timer.Stop();
            transferPanel.Visibility=Visibility.Collapsed;
            writing=false;
            if(stage!=null)UpdateInstall.Discard(stage);
            if(!closed)Lock(false);
        }
    }
}
}
