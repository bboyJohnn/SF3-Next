using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Reflection;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

[assembly: AssemblyTitle("SF3 Next")]
#if SF3_QA
[assembly: AssemblyMetadata("SF3_QA","1")]
#endif
[assembly: AssemblyVersion("0.9.97.0")]
[assembly: AssemblyFileVersion("0.9.97.0")]
namespace Next {
internal sealed partial class Shell : Window {
    readonly FrameworkElement ui;
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(200)};
    static readonly string Root=UpdateInstall.InstallRoot;
    static readonly string PreviewDir=Path.Combine(Path.GetTempPath(),"sf3-next-preview");
    readonly string mode,runDir,lab;
    bool Preview=>mode=="--preview";
    readonly bool live, hallTest;
    bool Testing=>lab!=null;
    bool Normal=>!Testing&&!Preview;
    readonly Stopwatch age=Stopwatch.StartNew();
    Session current;
    bool SocialTest,SpacesTest;
    bool closing,started,passed,shared;
    Process guest;
    string previousRoute="";
    string page="Hall",settingsBack="Hall",copied="";
    int ticks;
    T Q<T>(string name) where T:class=>ui.FindName(name) as T??throw new InvalidOperationException(name);
    Button B(string name)=>Q<Button>(name);
    TextBlock T(string name)=>Q<TextBlock>(name);
    Slider D(string name)=>Q<Slider>(name);
    TextBox Input=>Q<TextBox>("Code");
    void See(string name,bool value)=>Q<UIElement>(name).Visibility=value?Visibility.Visible:Visibility.Collapsed;
    void On(string name,Action action) {
        var b=B(name);
        if(b.ToolTip!=null)AutomationProperties.SetName(b,b.ToolTip.ToString());
        b.Click+=(s,e)=>action();
    }
    void Press(string name)=>B(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    void Notify(string msg,bool error=true) {
        T("Message").Text=msg;
        T("Message").Foreground=BrushOf(error?"#FFB261":"#78DCD4");
    }
    static Brush BrushOf(string value)=>Palette.Paint(value);
    void ShowPage(string next) {
        if(next=="Invite"&&(FromHall||SearchBusy||AtSpace||myTable!=null||changingView||IsViewing||hall?.viewerOnly==true))next="Hall";
        if((next=="Hall"||next=="Training"||next=="Invite")&&current!=null&&!FromHall)next="Session";
        if(PlayingReplay&&page=="Replays")return;
        if(PlayingReplay)next="Replays";
        if(next!="Friends"&&page=="Friends")CloseSocial(false);
        if(next!="Settings")CloseNotices();
        if(next=="Settings"&&page!="Settings"&&page!="Session")
            settingsBack=page;
        if(next=="Session"&&page!="Session"&&page!="Settings")
            settingsBack=page=="Training"?"Training":"Hall";
        if(next!=page){CloseEmotes();if(SpaceFormVisible&&!spacePending)CloseSpaceForm();}
        page=next;
        See("MatchPage",next=="Match");
        See("Lounge",next=="Hall");See("Regular",next!="Hall");
        See("FriendsPage",next=="Friends");
        if(next=="Hall"||next=="Match"||(next=="Ratings"||next=="Friends")&&current==null)StartLobby();
        MarkPage();
        bool session=next=="Session"&&current!=null;
        bool invite=next=="Invite"&&current==null;
        See("SessionView",session||invite);
        See("RoomPanel",session);
        See("InviteEntry",invite);
        See("Options",next=="Settings");
        ShowBoards(next);
        if(next=="Tournaments"&&current==null)StartLobby();
        TourPage(next);
        if(next=="Friends")OpenSocial();
        if(next=="Settings") {
            ShowEmulatorPanel();
            RefreshEmulatorHealth();
        }
    }
    void RefreshEmulatorHealth(){
        emulatorPane.emulatorHealth.Text=Session.Check(0)??profileFailure??Session.Check(account>0?account:1)??Lang.Get("FBNeo и ROM найдены. Профилей на ПК — ")+Enumerable.Range(1,8).Count(i=>File.Exists(ProfileKeys.Key(Session.Local,i)))+".\n"+Lang.Get("Лобби, просмотр и передача повторов — через Relay. После принятия матча возможно прямое соединение (P2P).");
    }
    void GoBack(){
        if(current!=null&&!FromHall){ShowPage("Session");return;}
        ShowPage(page=="Settings"?settingsBack:"Hall");
    }
    void ReturnAfterGame(Session ended){
        // Only a session that still owns the screen may change it on exit.
        if(page=="Session"){
            if(ended.ControlTest)ShowPage("Settings");
            else if(ended.Training)ShowPage("Training");
            else if(ended.Standalone)ShowPage("Settings");
            else if(ended.Failed&&ended.Side==2)ShowPage("Invite");
            else if(wire==null&&mode=="--offline")ShowPage("Training"); // stay offline
            else ShowPage("Hall");
        }else MarkPage();
        if(page=="Invite")Notify(ended.Result,ended.Failed);
        else if(page=="Hall")Info(ended.Result);
        else if(ended.Failed&&page=="Settings")emulatorPane.Status(ended.Result,Primer.Line);
        else if(ended.Failed&&page=="Training")practicePanel.Message(ended.Result,Primer.Line);
    }
    void StartControlTest(string fighter,int side) {
        if(Preview||side<1||side>2)return;
        int selected=Array.IndexOf(Fighters,fighter);
        if(selected<0)return;
        if(current!=null||closing||FromHall||AtSpace||spacePending||SearchBusy||offer!=null||placing||
            tablePending||myTable!=null||changingView||IsViewing||PlayingReplay){
            emulatorPane.Status(Lang.Get("Для запуска завершите матч, поиск или просмотр и выйдите из комнаты."),Primer.Line);
            return;
        }
        // The resolver in sf3_training.h supplies defaults for omitted keys.
        // dummy=0 passes through P2 input. Keep the inactive P2 still in a P1 test.
        int rival=selected==0?11:0;
        var preset=string.Format(CultureInfo.InvariantCulture,
            "fighter1={0}\r\nfighter2={1}\r\nsuper1=0\r\nsuper2=0\r\nstage=0\r\ndummy={2}\r\ninputs=1\r\ntimer=1\r\n",
            side==1?selected:rival,side==2?selected:rival,side==1?1:0);
        Save();
        Begin(0,training:true,controlConfig:preset);
    }
    void Begin(int side,string directCode=null,bool training=false,bool standalone=false,string controlConfig=null) {
        if(current!=null||closing)return;
        if(!FromHall&&(SearchBusy||AtSpace||spacePending||offer!=null||placing||tablePending||myTable!=null||changingView||IsViewing||hall?.viewerOnly==true)){ShowPage("Hall");Info(Lang.Get("Сначала ответьте на вызов."));return;}
        var code=directCode??Input.Text.Trim().ToUpperInvariant();
        if(side==2&&!Session.Valid(code)) {
            Notify(Lang.Get("Введите 8 латинских букв или цифр."));
            Input.Focus();Input.SelectAll();return;
        }
        Notify("");copied="";
        // The declined first reservation and the real game must not share
        // a test stop marker, stats or a create-only FBNeo configuration.
        var sessionLab=SearchTest&&invitationCount==1?Path.Combine(runDir,"reservation"+account):lab;
        var session=current=new Session(side,MatchDelay(),sessionLab,side==0?0:account!=0?account:mode=="--join-local-p1"?1:0,controlConfig!=null);
        try {
            session.Training=training;session.Standalone=standalone;
            if(training)session.TrainingConfig=controlConfig??TrainingConfig();
            session.Broadcast=FromHall&&side==1;
            session.InHall=FromHall;
            session.AutomaticGameDelay=side>0&&FromHall&&inputDelay==AutomaticDelay;
            if(FromHall&&side>0)session.AwaitScore=AwaitFinalScore;
            session.Ranked=FromHall&&offer?.matched==true;
            if(side>0){StartSeries(side);SetupMatchHud(session,side);}
            session.Start(code);Input.Clear();started=true;
            if(!FromHall)SuspendLobby();
            T("Seat").Text=standalone?Lang.Get("FBNEO    /    ЭМУЛЯТОР"):training?Lang.Get("FBNEO    /    ТРЕНИРОВКА"):side==0?Lang.Get("FBNEO    /    ОФЛАЙН"):side==1?Lang.Get("ИГРОК 1    /    ХОСТ"):Lang.Get("ИГРОК 2    /    ГОСТЬ");
            RefreshRoom();ShowPage(FromHall?"Hall":"Session");
        } catch(Exception e) {
            ClientDiagnostics.Record(Incident.StartGame,e);
            session.Stop(e is InvalidOperationException||e is IOException?e.Message:Lang.Get("Ошибка запуска. Проверьте права на папку игры."),true);
            if(!FromHall){RefreshRoom();ShowPage("Session");}
        }
    }
    void RefreshRoom() {
        var a=current;
        bool invited=!FromHall&&a.Code.Length!=0;
        See("InvitePanel",invited);
        if(Testing&&a.Running&&previousRoute!=a.Route){previousRoute=a.Route;Note("ROUTE "+a.Details);}
        T("Invite").Text=invited?a.Code:"";
        B("Copy").Content=copied==a.Code?Lang.Get("Код скопирован"):Lang.Get("Скопировать код");
        B("Stop").IsEnabled=!a.Stopping;
        B("Stop").Content=a.Running?Lang.Get("Завершить игру"):invited?Lang.Get("Закрыть комнату"):Lang.Get("Отменить");
        T("Phase").Text=a.Stopping?Lang.Get("Завершение…"):a.Running?(a.Training?Lang.Get("Тренировка"):Lang.Get("Игра запущена")):invited?Lang.Get("Ждём соперника"):Lang.Get("Подключение…");
        T("Hint").Text=a.Stopping?Lang.Get("Дождитесь закрытия окна FBNeo и сетевой сессии."):a.Running&&a.Training?Lang.Get("F2  Выбор за второго игрока     ·     F3  Сброс боя\nF4  Выбор бойцов     ·     F5  Управление"):a.Running?Lang.Get("Игра открыта в отдельном окне FBNeo. Закройте его, чтобы вернуться в зал."):invited?Lang.Get("Передайте код второму игроку. Как только он войдёт, игра запустится у обоих."):Lang.Get("Устанавливаем соединение с сервером комнат.");
        T("Live").Text=invited?Lang.Get("Код действует ещё  ")+TimeSpan.FromSeconds(a.Remaining).ToString(@"m\:ss"):a.Running?(a.Online?"GGPO   ·   "+a.Details:Lang.Get("Локальный режим")):"";


        if(a.Running)PauseForGame();
        if(FromHall)DrawOffer();
    }
    bool closeAfterWarm;
    void Update() {
        ticks++;
        if(Preview){CheckUi();return;}
        // Leaving the lobby is asynchronous. Once shutdown has committed the
        // result, do not run the test sequencer again while waiting for HTTPS.
        DemoHousekeeping();
        TourWarmTick();
        if(closing&&current==null&&viewSession==null){
            if(closeAfterWarm&&tourSpare==null&&tourRetiring==null&&demoDecoders.Count==0){closeAfterWarm=false;Close();}
            return;
        }
        if(ticks%10==0)TryBackground();
        if(PlayingReplay){ReplayTick();return;}
        WatchTick();TourTick();DemoFeedTick();
        if(current?.Online==true)SeriesTick();
        HallTick();
        if(ReplayTest)return;
        if(SpacesTest&&!closing){if(SearchTest)CheckSearchTest();else if(privatePairTest)CheckPrivatePair();else CheckSpaces();}
        if(Testing&&!SpacesTest){if(SocialTest){CheckSocial();return;}if(ProfileTest){CheckPlayerProfiles();return;}if(WatchTest)TestBroadcast();else if(FourTest)TestTables();else if(hallTest)TestHallStep();else TestStep();}
        if(current==null)return;
        var a=current;
        try{a.Tick();}catch(Exception e){ClientDiagnostics.Record(Incident.GameTick,e);a.Stop(Lang.Get("Ошибка при обмене данными с FBNeo или sf3-net."),true);}
        if(!a.Ended){RefreshRoom();return;}
        if(a.Online)SeriesTick();
        if(Testing&&!SpacesTest) {
            Note(a.Failed?"ERROR "+a.Result:"DONE");
            Environment.ExitCode=passed&&!a.Failed?0:1;
            closing=FourTest||!hallTest||!passed||a.Failed;
            if(hallTest&&!closing)waitingReturn=true;
        }
        var controls=a.ControlChanges;
        if(controls!=null)emulatorPane.ImportControls(controls);
        if(a.Hud!=null&&a.Online)a.Health.PeakRollback=a.Hud.Peak;
        a.Dispose();current=null;copied="";T("Invite").Text="";
        CompleteHealth(a);
        if(FromHall)FinishMatch(a);
        else if(!closing){B("Hall").IsEnabled=true;nextPoll=0;}
        if(closing){
            if(Testing&&!a.Failed&&(a.Training||a.Standalone)){
                ReturnAfterGame(a);
                ui.UpdateLayout();
                var expected=a.Training&&!a.ControlTest?"Training":"Settings";
                bool restored=page==expected&&Q<FrameworkElement>(expected=="Training"?"TrainingPage":"Options").IsVisible&&
                    !Q<Border>("SessionView").IsVisible&&
                    (!a.Training||a.ControlTest||a.TrainingConfig==TrainingConfig());
                Note("RETURN "+page+" preserved="+restored);
                if(!restored)Environment.ExitCode=1;
                else Capture(a.Training?"training-return-0919":"settings-return-0919");
            }
            Close();return;
        }

        ResumeAfterGame();
        if(!a.InHall)ReturnAfterGame(a);
    }
    void Maximize() {
        var area=SystemParameters.WorkArea;
        MaxWidth=area.Width;MaxHeight=area.Height;
        WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        B("Max").Content=WindowState==WindowState.Maximized?"\uE923":"\uE922";
    }
    // Only the two-process test harness starts a second client.
    void StartTestGuest() {
        if(!Testing||!live||current==null||!Session.Valid(current.Code))return;
        if(guest!=null&&!guest.HasExited)return;
        try{
            guest?.Dispose();
            string options="--test-join "+Path.GetFileName(runDir).Substring("sf3client-".Length);
            guest=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,options){
                UseShellExecute=false,WorkingDirectory=Root,RedirectStandardInput=true,CreateNoWindow=true
            });
            using(var pipe=guest.StandardInput)pipe.WriteLine(current.Code);
        }catch(Exception){current.Stop(Lang.Get("Окно гостя закрыто"),true);}
    }
    void Paste() {
        try {
            var code=Clipboard.GetText().Trim().ToUpperInvariant();
            if(!Session.Valid(code)){Notify(Lang.Get("В буфере обмена нет кода из 8 символов."));return;}
            Input.Text=code;Input.Focus();Input.CaretIndex=code.Length;
        }catch(System.Runtime.InteropServices.COMException){Notify(Lang.Get("Буфер обмена занят. Попробуйте ещё раз."));}
    }
    void Copy() {
        if(current==null||current.Code.Length==0)return;
        try{Clipboard.SetText(current.Code);copied=current.Code;B("Copy").Content=Lang.Get("Код скопирован");}
        catch(System.Runtime.InteropServices.COMException){B("Copy").Content=Lang.Get("Повторить копирование");}
    }
    internal Shell(string[] args) {
        mode=args.FirstOrDefault()??"";
        if(mode.Length==12&&mode.StartsWith("--test-seat",StringComparison.Ordinal)&&mode[11]>='1'&&mode[11]<='9')testSeat=mode[11]-'0';
        if(args.Length==2&&(FourTest||new[]{"--test-host","--test-join","--test-offline","--test-play1","--test-play2"}.Contains(mode))&&Guid.TryParseExact(args[1],"N",out Guid id)) {
            runDir=Path.Combine(Path.GetTempPath(),"sf3client-"+id.ToString("N"));
            if(!Directory.Exists(runDir)||(File.GetAttributes(runDir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            lab=Path.Combine(runDir,mode=="--test-play1"?"Play1":mode=="--test-play2"?"Play2":FourTest?"P"+testSeat:mode=="--test-join"?"P2":"P1");
            if(Directory.Exists(lab))throw new IOException();
            Directory.CreateDirectory(lab);
            live=File.Exists(Path.Combine(runDir,"live"));
            RoomTablesTest=FourTest&&File.Exists(Path.Combine(runDir,"room-tables"));
            SearchTest=FourTest&&File.Exists(Path.Combine(runDir,"search"));
            SpacesTest=SearchTest||FourTest&&File.Exists(Path.Combine(runDir,"spaces"));
            privatePairTest=SpacesTest&&File.Exists(Path.Combine(runDir,"private-pair"));
            guestCloses=privatePairTest&&File.Exists(Path.Combine(runDir,"guest-closes"));
            SocialTest=FourTest&&File.Exists(Path.Combine(runDir,"social"));
            ProfileTest=FourTest&&File.Exists(Path.Combine(runDir,"profiles"));
            WatchTest=FourTest&&File.Exists(Path.Combine(runDir,"spectator"));
            hallTest=FourTest||File.Exists(Path.Combine(runDir,"lobby"));
            Note("START");
        }
        if(testSeat==9&&!WatchTest&&!ProfileTest)testSeat=0;
        if(!Normal)Environment.ExitCode=2;
        Palette.Apply(this,Normal?Palette.Read(PaletteFile):0);
        Title="SF3 Next";Background=BrushOf(Primer.Canvas);WindowStyle=WindowStyle.None;
        ResizeMode=Normal?ResizeMode.CanResize:ResizeMode.CanMinimize;
        var area=SystemParameters.WorkArea;
        if(Normal){
            MinWidth=Math.Min(1000,Math.Floor(area.Width*.97));
            MinHeight=Math.Min(600,Math.Floor(area.Height*.97));
            System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{
                ResizeBorderThickness=new Thickness(5),CaptionHeight=0,CornerRadius=new CornerRadius(0),
                GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false
            });
        }
        Width=Normal?Math.Min(area.Width*.97,1664):1320;
        Height=Normal?Math.Min(area.Height*.97,980):800;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        if(!Normal) {
            ShowInTaskbar=false; ShowActivated=false;
            if(Preview){WindowStartupLocation=WindowStartupLocation.Manual;Left=-30000;Top=-30000;Directory.CreateDirectory(PreviewDir);}
        }
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            Content=ui=ReadView(stream);
        ApplyArcade();
        On("Min",()=>WindowState=WindowState.Minimized);On("Max",Maximize);On("Quit",Close);
        Q<Border>("Top").MouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount==2)Maximize();
            else if(WindowState==WindowState.Normal&&e.LeftButton==MouseButtonState.Pressed)DragMove();
        };
        foreach(string tab in new[]{"Hall","Tournaments","Replays","Ratings","Settings"})On(tab,()=>{if(tab=="Hall")SelectMatches(true);ShowPage(tab);});
        On("Back",()=>{Save();GoBack();});
        On("OpenNotices",ShowNotices);
        On("Join",()=>Begin(2));On("Offline",()=>Begin(0));
        On("Paste",Paste);On("Copy",Copy);
        On("Stop",()=>{ConcedeActiveGame();current?.Stop(current.Running?Lang.Get("Игра завершена."):Lang.Get("Комната закрыта."));});
        Input.TextChanged+=(s,e)=>{See("Prompt",Input.Text.Length==0);Notify("");};
        Input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Press("Join");e.Handled=true;}};
        DataObject.AddPastingHandler(Input,(s,e)=>{
            var text=e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if(text==null||!Session.Valid(text.Trim().ToUpperInvariant())){e.CancelCommand();Notify(Lang.Get("Нужен код из 8 латинских букв или цифр."));}
            else if(text.Trim()!=text){e.CancelCommand();Input.Text=text.Trim().ToUpperInvariant();}
        });
        InitNavigation();
        ControlsChanged+=options=>current?.SwitchControls(options);
        InitStartupPanel();InitHealth();InitMedia();InitLobby();InitTraining();InitSpaces();InitEmulatorPanel();InitMatchmaking();InitInvitation();InitLayout();InitSpectator();InitBoards();
        On("OpenErrorLogs",()=>{
            try{
                var dir=ClientDiagnostics.Folder();
                using(var window=Process.Start(new ProcessStartInfo(dir){UseShellExecute=true})){}
            }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.ComponentModel.Win32Exception||e is InvalidOperationException){
                MessageBox.Show(this,TT("Не удалось открыть папку отчётов.","Could not open the reports folder."),"SF3 Next");
            }
        });
        Activated+=(s,e)=>{if(social!=null)RefreshSocial();};
        Closing+=async(s,e)=>{
            CloseSocial(false);ClosePlayerCard();
            DemoStopPlayback(true);
            if(tourSpare!=null)tourSpare.Stop();
            if(viewSession!=null){e.Cancel=true;closing=true;viewSession.Stop();return;}
            if(current==null&&(tourSpare!=null||tourRetiring!=null||demoDecoders.Count>0)){
                e.Cancel=true;closing=closeAfterWarm=true;return;
            }
            if(current!=null){e.Cancel=true;ConcedeActiveGame();closing=true;current.Stop();ShowPage(FromHall?"Hall":"Session");return;}
            if(wire!=null){
                e.Cancel=true;if(quitting)return;closing=true;
                await LeaveHall();_ = Dispatcher.BeginInvoke(new Action(Close));
            }
        };
        Closed+=(s,e)=>{timer.Stop();Save();invitationSound.Close();player.Close();guest?.Dispose();};
        Loaded+=(s,e)=>{
            if(Normal)SelectMatches(mode=="--viewer"||mode=="--lobby");
            if(ReplayTest){timer.Start();RunReplayCheck();return;}
            // The chat is the initial view. Only explicit join shortcuts need a legacy invitation.
            if(!hallTest&&(mode=="--join"||mode=="--join-local"||mode=="--join-local-p1"||mode=="--test-join")){
                ShowPage("Invite");Input.Focus();
            }else if(mode=="--create")Begin(1);
            else if(mode=="--offline")Press("Offline");
            else if(mode=="--training"){Press("Training");Press("StartTraining");}
            else {
                if(Preview)SelectMatches(false);
                ShowPage("Hall");
            }
            if(mode=="--join-local"||mode=="--join-local-p1"||live&&mode=="--test-join"){
                Left=Math.Min(SystemParameters.WorkArea.Right-Width,Left+60);
                Top=Math.Min(SystemParameters.WorkArea.Bottom-Height,Top+35);
                var value=Console.IsInputRedirected?Console.ReadLine():null;
                if(value!=null&&Session.Valid(value)){Input.Text=value;Input.CaretIndex=8;Notify(Lang.Get("Код из первого окна. Нажмите «Войти по коду»."),false);}
            }
            timer.Start();
        };
        timer.Tick+=(s,e)=>Update();
    }
    void Note(string line) {File.AppendAllText(Path.Combine(lab,"state.txt"),line+Environment.NewLine);}
    // The test runner launches two independent WPF processes on a private desktop.
    long emulatorCloseAfter;
    void TestStep() {
        string signal=Path.Combine(runDir,"end"),exchange=Path.Combine(runDir,"invite");
        if(File.Exists(signal)||age.Elapsed.TotalSeconds>105) {
            if(current==null){Environment.ExitCode=1;Close();return;}
            if(!current.Stopping)Press("Stop");
            return;
        }
        if(live&&guest!=null&&guest.HasExited&&!passed&&current!=null){current.Stop(Lang.Get("Окно гостя закрыто"),true);return;}
        if(!started&&current==null) {
            if(mode=="--test-join") {
                if(live) {
                    if(!Session.Valid(Input.Text)){Note("ERROR pipe");Environment.ExitCode=1;Close();return;}
                    Note("LOCAL PREFILL");
                } else {
                    if(!File.Exists(exchange))return;
                    var text=File.ReadAllText(exchange);File.Delete(exchange);
                    Input.Text=text.ToLowerInvariant();
                }
                Press("Join");
            } else if(mode=="--test-offline"&&File.Exists(Path.Combine(runDir,"control-test"))){
                Press("Settings");
                emulatorPane.VerifyControlLaunch(int.Parse(File.ReadAllText(Path.Combine(runDir,"control-test"))));
                if(current==null||!current.Training||!current.ControlTest)throw new InvalidDataException("Control test");
            } else if(mode=="--test-offline"&&File.Exists(Path.Combine(runDir,"video"))){
                int preset=int.Parse(File.ReadAllText(Path.Combine(runDir,"video")));
                Press("Settings");emulatorPane.VerifyLaunch(Math.Max(0,preset),preset<0);
                if(preset<0){
                    if(current==null||!current.Standalone)throw new InvalidDataException("FBNeo launch");
                    emulatorCloseAfter=age.ElapsedMilliseconds+3800;
                }else{Press("Training");practicePanel.TestExercise(1);Press("StartTraining");}
            } else if(mode=="--test-offline"&&File.Exists(Path.Combine(runDir,"training"))){Press("Training");practicePanel.TestExercise(int.Parse(File.ReadAllText(Path.Combine(runDir,"training"))));Capture("training-test-0919");Press("StartTraining");}
            else if(mode=="--test-host")Begin(1);
            else Press("Offline");
        }
        if(emulatorCloseAfter>0&&age.ElapsedMilliseconds>=emulatorCloseAfter&&current!=null&&current.CloseTestWindow()){
            Note("EMULATOR_WINDOW");emulatorCloseAfter=0;
        }
        if(current!=null&&current.Code.Length>0&&!shared) {
            if(File.Exists(Path.Combine(runDir,"cancel"))) {
                T("Invite").Text="••••••••";  // Never capture a real invitation in a report.
                Directory.CreateDirectory(PreviewDir);
                Capture("room");
                Note("CANCEL");passed=true;shared=true;Press("Stop");return;
            }
            if(live)StartTestGuest();
            else {
                string pending=exchange+".part";
                File.WriteAllText(pending,T("Invite").Text);File.Move(pending,exchange);
            }
            shared=true;Note("CREATED");
        }
        if(current!=null&&current.Running&&!passed) {
            Note("GAME "+current.Details);passed=true;
        }
    }
    void Capture(string name) {
        ui.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)Math.Round(ui.ActualWidth),(int)Math.Round(ui.ActualHeight),96,96,PixelFormats.Pbgra32);
        // WPF keeps keyboard focus adorners above the content presenter.
        Visual target=ui;
        if(navMode&&navRing!=null&&VisualTreeHelper.GetParent(navRing) is System.Windows.Documents.AdornerLayer layer
           &&VisualTreeHelper.GetParent(layer) is FrameworkElement host&&host.IsAncestorOf(ui)
           &&Math.Abs(host.ActualWidth-ui.ActualWidth)<1&&Math.Abs(host.ActualHeight-ui.ActualHeight)<1)
            target=host;
        bitmap.Render(target);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(PreviewDir);
        using(var file=File.Create(Path.Combine(PreviewDir,name+".png")))encoder.Save(file);
    }
    void CheckReturnNavigation(){
        // Drive the real tab and return handlers without starting a game or network process.
        void Expect(string expected,string content){
            ui.UpdateLayout();
            if(page!=expected||!Q<FrameworkElement>(content).IsVisible||
                Q<Border>("SessionView").IsVisible!=(expected=="Session"||expected=="Invite"))
                throw new InvalidDataException("Navigation "+page+" instead of "+expected);
        }
        void Finish(bool training,bool standalone,string switchTab=null){
            using(var local=new Session(0,0,PreviewDir){Training=training,Standalone=standalone}){
                current=local;
                try{
                    ShowPage("Session");Expect("Session","RoomPanel");
                    if(switchTab!=null)Press(switchTab);
                }finally{current=null;}
                ReturnAfterGame(local);
            }
        }
        Press("Training");Press("Settings");Expect("Settings","Options");
        var options=Q<Grid>("Options");
        ((Button)FindControl(options,"Emulator_tabFBNeo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ui.UpdateLayout();
        var scale=FindControl(options,"Emulator_nWindowSize") as ComboBox;
        if(scale==null||scale.Items.Count<2)throw new InvalidDataException("Scale picker");
        int selected=scale.SelectedIndex;
        scale.IsDropDownOpen=true;
        scale.SelectedIndex=(selected+1)%scale.Items.Count;
        scale.IsDropDownOpen=false;
        Expect("Settings","Options");
        scale.SelectedIndex=selected;
        ((Button)FindControl(options,"Emulator_tab5")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ui.UpdateLayout();
        CheckNotices();
        Press("Back");Expect("Training","TrainingPage");
        Finish(true,false);Expect("Training","TrainingPage");
        Press("Settings");Finish(false,true);Expect("Settings","Options");
        GoBack();Expect("Training","TrainingPage");
        Finish(true,false,"Settings");Expect("Settings","Options");
        Press("Hall");Expect("Hall","Lounge");
        if(ui.FindName("StartPanel")!=null||ui.FindName("DirectRoom")!=null||!B("Offline").IsVisible||
            !B("NewRoom").IsVisible||!B("ByCode").IsVisible)throw new InvalidDataException("Lobby actions");
        Finish(false,false);Expect("Hall","Lounge");
        Press("MainChat");
    }
    void CheckUi() {
        if(Lang.Code!="ru"){if(ticks==1)CheckLanguage();return;}
        if(ticks==1){
            File.WriteAllText(Path.Combine(PreviewDir,"layout.txt"),"");
            CheckWinnerReport();CheckArcadeResults();CheckArcade();CheckMenuInput();Capture("preview");CheckNavigation();CheckReturnNavigation();Press("Training");Capture("training-0919");CheckTrainingUi();CheckPageSizes("TrainingPage","training");
            Press("Hall");Capture("hall-0919");Press("MainChat");Capture("chat-0919");CheckGeneralChat();CheckTournamentUi();CheckLocalProfile();CheckTierPreview();CheckReplayPage();
            Press("FindGame");Capture("search-offline-0919");CheckInvitationPreview();Press("Settings");CheckEmulatorPanel();Capture("settings");CheckPageSizes("Options","settings");CheckPersonalization();
            if(ui.FindName("Gallery")!=null||ui.FindName("GalleryView")!=null)throw new InvalidDataException("Gallery not removed");
            ShowPage("Invite");ui.UpdateLayout();
            if(!Input.IsVisible)throw new Exception("Invitation layout");
            Input.Text=Lang.Get("ПРОБА");Press("Join");
            if(current!=null||T("Message").Text.Length==0)throw new Exception("validation");
            Input.Clear();Press("MainChat");PlaySong();
        }
        if((ticks>5&&(songs.Count==0||player.Position.TotalMilliseconds>150))||ticks>55) {
            bool valid=player.Position.TotalMilliseconds>150;
            int custom=portraits.Values.Count(x=>x is FormatConvertedBitmap&&x.Format==PixelFormats.Pbgra32);
            int transparent=0;
            foreach(var face in portraits.Values.OfType<FormatConvertedBitmap>()){
                var rgba=new byte[face.PixelWidth*face.PixelHeight*4];face.CopyPixels(rgba,face.PixelWidth*4,0);
                if(!Enumerable.Range(0,rgba.Length/4).Any(i=>rgba[i*4+3]==255))throw new InvalidDataException("Empty portrait");
                if(Enumerable.Range(0,rgba.Length/4).Any(i=>rgba[i*4+3]==0))transparent++;
            }
            if(Directory.Exists(Path.Combine(Root,@"art-library\User\Portraits"))&&custom!=Fighters.Length)
                throw new InvalidDataException("Custom portraits "+custom);
            CheckHealth();
            var summary="UI checkpoints=ok peerWriter=ok bundledPortraits="+Fighters.Length+" portraits="+custom+" transparent="+transparent+" wallpapers="+WallpaperList.Items.Count+" languages="+languageChoice.Items.Count+" primer-line top=#EAC54F section=#F78166 fonts=2 menu="+NavTabs.Length+" roster=right rosterSide=both rosterWidth=ok rosterCompact=18 rosterModes=icons,bars rosterPreferences=ok sessionStrip=ranked,challenge,room,watch roomCode=ok tournaments=ok bracket=ok calendar=ok podium=ok nestedTabs=16 noto=24 draft=ok roomChat=ok home settings gallery=removed musicRestore=ok training hall chat profile=isolated fighterReports=20 arcadeSeries=ok tierEdges=16 promotions=4 grades=5 layout=4x4 training=6 settings=5 appearance=ok fbneoTabs=5 hud=12 navigation=ok keyboard=ok gamepadMenu=ok legacyPanel=absent settingsCombo=ok challengeGuard=ok liveCard=ok matchup=ok invitations=ok cue=ok searchImage=ok selection=ok replayFilter=ok invalidCode=blocked tracks="+songs.Count+" artwork="+arts.Count+" mediaMs="+(int)player.Position.TotalMilliseconds;
            int old=song;
            if(songs.Count>0){
                PauseForGame();valid&=resume&&!playing;ResumeAfterGame();valid&=playing;PauseMusic();
                valid=valid&&old==song&&!playing;
            }else{
                PauseForGame();ResumeAfterGame();
                valid=!playing&&!TrackList.IsEnabled&&!LoopSong.IsEnabled&&!D("Volume").IsEnabled&&!B("Mute").IsEnabled;
                summary+=" localAudio=absent";
            }
            if(Directory.Exists(Path.Combine(Images,"Avatars"))&&arts.Count==0)valid=false;
            File.WriteAllText(Path.Combine(PreviewDir,"preview.txt"),summary+" palettes=19 notices=3 sourceArchive=ok pauseResume="+(valid?"ok":"failed")+" passed="+valid);
            Environment.ExitCode=valid?0:1;Close();
        }
    }
    [STAThread] public static int Main(string[] args) {
        try {
            if(UpdateInstall.Handle(args))return Environment.ExitCode;
            ClientDiagnostics.Attach();
#if SF3_QA
            var app=new Application();
            if(!LabRun(args))return RunInteractive(app,args);
            app.Run(new Shell(args));
            return Environment.ExitCode;
#else
            // The portable build has no entry point into the private UI / network fixtures.
            if(args.Any(a=>a=="--preview"||a.StartsWith("--test-",StringComparison.Ordinal)))return 2;
            return RunInteractive(new Application(),args);
#endif
        } catch(Exception ex) {
            ClientDiagnostics.Record(Incident.Startup,ex);
            if(args.FirstOrDefault()=="--preview")File.WriteAllText(Path.Combine(PreviewDir,"preview.txt"),ex.ToString());
            else if(args.Length==2&&args[0].StartsWith("--test-seat")&&args[0].Length==12&&
                    args[0][11]>='1'&&args[0][11]<='9'&&Guid.TryParseExact(args[1],"N",out Guid testId)){
                var dir=Path.Combine(Path.GetTempPath(),"sf3client-"+testId.ToString("N"),"P"+args[0][11]);
                if(Directory.Exists(dir))File.AppendAllText(Path.Combine(dir,"state.txt"),
                    "ERROR "+ex.GetBaseException().GetType().Name+" "+ex.GetBaseException().StackTrace+Environment.NewLine);
            }
            else if(args.Length==0||!args[0].StartsWith("--test-"))MessageBox.Show(Lang.Get("Не удалось открыть SF3 Next.\n")+ex.GetBaseException().Message,"SF3 Next");
            return 3;
        }
    }
}
}
