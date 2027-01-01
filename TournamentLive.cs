using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Next {
internal sealed partial class Shell {
    // Only the server-selected match gets a feed. The spare decoder builds
    // a local character-select checkpoint with no opponent, sound or network.
    string tourDesk="", tourWatchRequest="";
    bool tourMute, tourLeavePending;
    int tourRequestMatch;
    Image tourPicture;
    TextBlock tourBuffer,tourScore;
    long tourLeaveRetry;
    int tourShownLeft=-1,tourShownRight=-1;
    readonly DispatcherTimer tourVideo=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(14)};
    bool TourIsWatching(TourEvent e)=>!tourLeavePending&&e!=null&&hall?.watch!=null&&hall.watch.tournament==e.id;
    bool TourEmbedded(BroadcastState v)=>v!=null&&!string.IsNullOrEmpty(v.tournament)&&v.tournament==tourDesk;
    Session tourSpare,tourRetiring;
    long tourSpareStarted, tourNextWarm;
    bool tourWarmIdle;
    int tourSerial;
    bool TourCanWarm(){
        if(closing||quitting||Preview||page!="Tournaments"||tourView!="event"||(tourTab!="live"&&!(tourTab=="staff"&&manageTree))||
            tourEvent==null||!connected||wire==null||tourLeavePending||current!=null||offer!=null||
            PlayingReplay||SearchBusy||AtSpace||myTable!=null||hall?.directWatch!=true)return false;
        // The current decoder is also the next one. Don't load another ROM
        // while a table is playing or a retired worker is being collected.
        if(viewSession!=null||tourRetiring!=null)return false;
        if(tourEvent.state!="live"&&tourEvent.state!="paused")return false;
        // Do not keep loading ROMs while watching one remaining table.
        return tourEvent.matches.Any(m=>(m.state=="called"||m.state=="playing")&&
            !TourIn(m)&&m.id!=(hall?.watch?.tourMatch??0));
    }
    void TourReleaseIdle(){
        if(tourSpare==null)return;
        tourSpare.Stop();
        tourSpare.Tick();
        if(tourSpare.Ended){tourSpare.Dispose();tourSpare=null;}
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx([System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] ulong[] status);
    static bool TourWarmMemory(){
        // MEMORYSTATUSEX is a pair of DWORDs followed by seven ULONGLONGs.
        ulong[] status=new ulong[8];status[0]=64;
        return GlobalMemoryStatusEx(status)&&status[2]>=1024UL*1024*1024;
    }
    void TourWarmTick(){
        if(tourRetiring!=null){
            tourRetiring.Tick();
            if(tourRetiring.Ended){tourRetiring.Dispose();tourRetiring=null;}
        }
        bool active=TourCanWarm();
        if(!active||viewSession!=null||tourWatchRequest!="")tourWarmIdle=false;
        var now=age.ElapsedMilliseconds;
        if(tourSpare!=null){
            if(!active||!tourSpare.DeskAvailable||now-tourSpareStarted>100000){
                TourReleaseIdle();
                if(active&&now-tourSpareStarted>100000){
                    tourWarmIdle=viewSession==null&&tourWatchRequest=="";
                    tourNextWarm=now+10000;
                }
            }
            return;
        }
        if(!active||now<tourNextWarm||tourRetiring!=null)return;
        if(tourWarmIdle)return;
        if(viewSession!=null&&viewSession.TournamentScreen==false)return;
        // Don't speculate on machines already short on physical memory.
        if(!TourWarmMemory()){tourNextWarm=now+5000;return;}
        string dir=Testing?System.IO.Path.Combine(lab,"warm"+(++tourSerial)):null;
        tourSpareStarted=now;tourNextWarm=now+600;
        try{
            tourSpare=new Session(-1,0,dir,account);
            tourSpare.Hud=new MatchHud(HudOptions.LoadMask(lab),1,"","","","",dir,"","",true);
            tourSpare.WarmDesk();
        }catch(Exception){
            tourNextWarm=now+30000;
            TourReleaseIdle();
        }
    }
    // One stable, borderless capture target across tables. Its content is
    // just the decoder bitmap. The score and roster stay on the main desk.
    Window tourOutput;
    Image tourOutputPicture;
    int tourOutputMatch;
    string tourOutputStream;
    void TourOutputClosed(object sender,EventArgs args){
        if(tourOutput!=null)tourOutput.Close();
    }
    void TourShowOutput(){
        if(tourView!="demo"&&tourLeavePending)return;
        if(tourOutput!=null){
            if(tourOutput.WindowState==WindowState.Minimized)tourOutput.WindowState=WindowState.Normal;
            tourOutput.Activate();
            return;
        }
        var picture=new Image{Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.NearestNeighbor);
        var work=SystemParameters.WorkArea;
        double scale=Math.Min(3,Math.Min(work.Width/384,work.Height/224));
        if(scale>=1)scale=Math.Floor(scale);
        var output=new Window{Title="SF3 Next | OBS",Content=picture,ShowActivated=false,
            Background=Brushes.Black,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            Width=384*scale,Height=224*scale,UseLayoutRounding=true};
        // No owner: minimizing the main window should not minimize the feed.
        tourOutputPicture=picture;
        tourOutput=output;
        Closed+=TourOutputClosed;
        output.MouseLeftButtonDown+=(s,a)=>{
            if(a.ButtonState==System.Windows.Input.MouseButtonState.Pressed)output.DragMove();
        };
        output.PreviewKeyDown+=(s,a)=>{
            if(a.Key==System.Windows.Input.Key.Escape){a.Handled=true;output.Close();}
        };
        output.Closed+=(s,a)=>{
            Closed-=TourOutputClosed;
            if(viewSession?.TournamentScreen==true)viewSession.Player?.CleanTourFeed(false);
            TourClearOutput();
            tourOutput=null;tourOutputPicture=null;castCleanCover=null;
        };
        if(viewSession?.TournamentScreen==true)viewSession.Player?.CleanTourFeed(true);
        CastObs();
        TrackTourFloat(output);
        output.Show();
    }
    void TourClearOutput(){
        if(tourOutputPicture!=null)tourOutputPicture.Source=null;
        tourOutputStream=null;tourOutputMatch=0;
    }
    void TourBindScreen(){
        var player=viewSession.Player;
        player.CleanTourFeed(tourOutput!=null);
        tourShownLeft=tourShownRight=-1;
        player.Volume=tourMute?0:65;
        tourVideo.Tick-=TourFrame;
        tourVideo.Tick+=TourFrame;
        tourVideo.Start();
        TourFrame(null,EventArgs.Empty);
    }
    void TourUnbindScreen(){
        if(tourView!="demo")DirectorClearFrame();
        TourClearOutput();
        tourVideo.Stop();
        tourVideo.Tick-=TourFrame;
        if(tourPicture!=null)tourPicture.Source=null;
        if(tourBuffer!=null)tourBuffer.Visibility=Visibility.Visible;
    }
    void TourFrame(object sender,EventArgs args){
        var player=viewSession?.Player;
        var stream=hall?.watch;
        if(player==null||viewSession.Stopping||tourLeavePending||closing||quitting||
            stream==null||stream.stream!=viewStream||tourEvent==null||tourEvent.id!=stream.tournament||
            page!="Tournaments"||tourWatchRequest!=""){
            if(tourOutputMatch!=0)TourClearOutput();
            if(tourView!="demo"&&directorFrame!=null)DirectorClearFrame();
            return;
        }
        int match=stream.tourMatch;
        bool embedded=(tourTab=="live"||tourTab=="staff"&&manageTree)&&tourPicture?.Tag is int id&&id==match;
        if(!embedded&&tourOutput==null&&directorWindow==null)return;
        bool fresh=player.Poll();
        if(player.Frame<0||player.Seeking||!viewSession.FreshTourPicture){
            if(tourOutputMatch!=0)TourClearOutput();
            return;
        }
        if(!fresh&&(directorWindow==null||directorPicture.Source!=null)&&(!embedded||tourPicture.Source!=null)&&
            (tourOutput==null||(tourOutputStream==viewStream&&tourOutputMatch==match)))return;
        CastArrived(match);
        DirectorShowFrame(player,embedded);
        if(embedded){
            if(tourPicture.Source!=player.Image)tourPicture.Source=player.Image;
            tourBuffer.Visibility=Visibility.Collapsed;
        }
        // Score the frame FBNeo has reached, even if the master already
        // announced the result while the spectator was catching up.
        var hud=viewSession.Hud;
        if(hud!=null&&hud.WatchFrame>0){
            // The score and the feed number belong to this exact bitmap.
            // A volume update cannot blank a paused or completed match.
            int? left=player.RoundStart[0]>0?player.RoundStart[1]:hud.WatchedWins(1);
            int? right=player.RoundStart[0]>0?player.RoundStart[2]:hud.WatchedWins(2);
            if(left.HasValue&&right.HasValue&&(tourShownLeft!=left||tourShownRight!=right)){
                tourShownLeft=left.Value;tourShownRight=right.Value;
                if(embedded&&tourScore!=null)tourScore.Text=tourShownLeft+"   :   "+tourShownRight;
            }
        }
        // An old frame may still contain the SF3 Next HUD. Do not bind
        // the surface until this exact decoder acknowledges the clean feed.
        if(tourOutput!=null&&!player.Pending&&tourOutputPicture.Source!=player.Image){
            tourOutputStream=viewStream;tourOutputMatch=match;
            tourOutputPicture.Source=player.Image;
        }
    }
    void TourWatch(TourEvent e,TourMatch m,TextBlock pendingLabel=null,bool stay=false){
        if(tourEvent?.id!=e.id||tourView!="event"||!m.live||m.state!="playing"||TourIn(m))return;
        if(TourIsWatching(e)&&hall.watch.tourMatch==m.id){if(!stay)TourTab("live");return;}
        if(!connected||wire==null||Preview||hall?.tourVersion!=1)return;
        if(tourBusy||changingView||tourLeavePending){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
        if(AtSpace||current!=null||SearchBusy||offer!=null||myTable!=null||PlayingReplay){
            TourNotice(TourError("tour_busy"));return;
        }
        tourDesk=tourWatchRequest=e.id;tourRequestMatch=m.id;
        CastStart(e,m);
        DirectorClearFrame();
        TourClearOutput();
        // Submit first. Rebuilding the entire bracket, chat and image twice
        // per switch delayed the signed watch request on slower machines.
        TourSend("watch",new{id=e.id,match=m.id});
        if(stay)return;
        if(tourTab!="live"||pendingLabel==null)TourTab("live");
        else if(tourWatchRequest==e.id){
            pendingLabel.Text=TT("Загрузка…","Loading…");
            pendingLabel.Foreground=BrushOf(Gold54);
        }
    }
    void TourStopFromControl(){
        TourStopWatch();
        if(tourLeavePending&&tourView=="event"&&page=="Tournaments")TourRender(true);
    }
    void TourStopWatch(){
        CastStop();
        if(tourView!="demo"){
            DirectorClearFrame();directorWindow?.Close();
            if(viewSession?.TournamentScreen==true&&viewSession.Player!=null)viewSession.Player.Volume=0;
            if(tourPicture!=null)tourPicture.Source=null;
            if(tourBuffer!=null){
                tourBuffer.Text=TT("Просмотр остановлен","Stopped watching");
                tourBuffer.Visibility=Visibility.Visible;
            }
        }
        TourClearOutput();
        if(tourDesk=="")tourDesk=hall?.watch?.tournament??"";
        if(tourDesk=="")return;
        tourLeavePending=true;tourLeaveRetry=0;
        TourCheckLeave();
    }
    void TourCheckLeave(){
        // Keep the intent until a successful snapshot confirms the unsubscribe.
        if(!tourLeavePending||tourWatchRequest!=""||changingView||closing||quitting||!connected)return;
        if(hall?.watch==null||hall.watch.tournament!=tourDesk){
            tourLeavePending=false;tourDesk="";return;
        }
        if(wire!=null&&current==null&&offer==null&&age.ElapsedMilliseconds>=tourLeaveRetry){
            tourLeaveRetry=age.ElapsedMilliseconds+1200;
            ChangeView(0);
        }
    }
    void TourWatchReply(bool success){
        if(!success)CastStop();
        string id=tourWatchRequest;
        tourWatchRequest="";tourRequestMatch=0;
        if(tourLeavePending){TourCheckLeave();return;}
        if(!success&&connected&&!TourEmbedded(hall?.watch))tourDesk="";
        if(tourView=="event"&&tourEvent?.id==id&&page=="Tournaments"){
            // Let the new stream prime before the automatic standings request.
            tourNext=success&&tourTab=="live"&&TourEmbedded(hall?.watch)?age.ElapsedMilliseconds+1400:0;
            TourRender(true);
        }
    }
    // Called on ordinary lobby snapshots as well as manual switches. The
    // previous emulator may still be closing while a new stream is accepted.
    void TourStreamChanged(BroadcastState before,BroadcastState after){
        if(before?.stream!=after?.stream||before?.tourMatch!=after?.tourMatch){
            TourClearOutput();
            if(tourView!="demo")DirectorClearFrame();
        }
        if(tourWatchRequest!=""||closing||quitting)return;
        if(tourDesk!=""&&!TourEmbedded(after)){tourDesk="";tourLeavePending=false;}
        if(before?.stream==after?.stream)return;
        if(page=="Tournaments"&&tourView=="event"&&tourEvent!=null&&
           (before?.tournament==tourEvent.id||after?.tournament==tourEvent.id)){
            tourNext=0;TourRender(true);
        }
    }
    FrameworkElement TourLive(TourEvent e){
        bool active=TourIsWatching(e);
        if(!active&&tourOutput!=null&&tourWatchRequest=="")TourClearOutput();
        int currentMatch=active?hall.watch.tourMatch:0;
        var list=e.matches.Where(m=>m.state=="playing").OrderBy(m=>m.table).ThenBy(m=>m.id).ToArray();
        // The retiring table may stay subscribed during the result delay.
        // Never attach another live pair to the last frame of this match.
        var selected=active?e.matches.FirstOrDefault(m=>m.id==currentMatch)
            :list.FirstOrDefault(m=>m.id==tourRequestMatch)
            ??list.FirstOrDefault(m=>m.live&&!TourIn(m))??list.FirstOrDefault();
        var column=new StackPanel();
        foreach(var m in list){
            bool main=m.id==currentMatch, loading=tourRequestMatch==m.id&&tourWatchRequest==e.id;
            TextBlock label=TL(loading?TT("Загрузка…","Loading…"):main?TT("В эфире","On air"):
                m.live?"● LIVE":TT("Запуск","Starting"),12,loading?Gold54:main||m.live?Green54:Dim54,true);
            var head=TG("* Auto Auto",TL(Lang.Get("Стол")+" "+m.table+"  ·  FT"+m.target,12,Dim54,true),
                TM(DirectorClock(m),4,0,9),label);
            UIElement Seat(string id,int wins,string color){
                var person=e.players.FirstOrDefault(p=>p.id==id)??new TourPlayer{name=TourName(e,id)};
                return TM(TG("31 * Auto",TreeAvatar(person,24),TL(person.name,14,color,true),TM(TL(wins.ToString(),16,White54,true),5)),0,5);
            }
            var detail=TS(head,Seat(m.left,m.leftWins,Ice54),Seat(m.right,m.rightWins,"#FF98AC"),
                TM(TL(TourStage(m.stage)+"  "+m.round+"   ·   "+TT("Зрители ","Viewers ")+m.watchers,12,Dim54),0,6));
            var card=TB(detail,main?"#162E3E":Surface54,10,7,main?Ice54:Line54);
            bool selectable=m.live&&!main&&!TourIn(m);
            if(selectable){
                var choose=TA("",()=>TourWatch(e,m,label));
                choose.Height=double.NaN;choose.Margin=new Thickness(0);choose.Padding=new Thickness(0);
                choose.HorizontalAlignment=HorizontalAlignment.Stretch;choose.VerticalAlignment=VerticalAlignment.Stretch;
                choose.ToolTip=Lang.Get("Смотреть бой")+"   ·   "+TourName(e,m.left)+" vs "+TourName(e,m.right);
                choose.Cursor=System.Windows.Input.Cursors.Hand;
                System.Windows.Automation.AutomationProperties.SetName(choose,choose.ToolTip.ToString());
                System.Windows.Automation.AutomationProperties.SetAutomationId(choose,"TourWatch_"+m.id);
                card.IsHitTestVisible=false;
                var layer=new Grid();
                layer.Children.Add(choose);layer.Children.Add(card);
                choose.MouseEnter+=(s,k)=>card.BorderBrush=BrushOf(Ice54);
                choose.MouseLeave+=(s,k)=>card.BorderBrush=BrushOf(Line54);
                column.Children.Add(TM(layer,0,0,5,8));
            }else column.Children.Add(TM(card,0,0,5,8));
        }
        if(list.Length==0)column.Children.Add(TM(TL(TT("Бои появятся здесь после запуска.","Matches appear here once they start."),14,Dim54,false,true),2,8,7));
        tourScroll=TScroll(column);
        var heading=TM(TG("* Auto",TL(TT("Сейчас играют","Live matches"),15,White54,true),
            TL(list.Length.ToString(),15,Green54,true)),0,6,9,10);
        var obs=TA(TT("Окно для OBS","OBS output"),TourShowOutput,true);
        obs.ToolTip=TT("Только игра. Захват окна SF3 Next | OBS. Перетащите мышью, Esc закрывает окно.",
                       "Game only. Capture SF3 Next | OBS. Drag to move, press Esc to close.");
        obs.HorizontalAlignment=HorizontalAlignment.Stretch;
        System.Windows.Automation.AutomationProperties.SetAutomationId(obs,"TourObsOutput");
        var tables=TD(TS(heading,TM(obs,0,0,5,3),TM(CastObsButton(),0,0,5,7)),tourScroll);

        var screen=new Grid{Background=BrushOf("#070A0F"),ClipToBounds=true};
        string help=tourLeavePending?TT("Просмотр остановлен","Stopped watching"):list.Length==0?(e.state=="done"?TT("Турнир завершён","Event finished"):TT("Ожидаем начало боёв","Waiting for matches"))
            :active||tourWatchRequest==e.id?TT("Подключаемся к бою…","Connecting to the match…")
            :TT("Выберите стол справа","Choose a table on the right");
        tourPicture=new Image{Stretch=Stretch.Uniform,Tag=currentMatch};
        RenderOptions.SetBitmapScalingMode(tourPicture,BitmapScalingMode.NearestNeighbor);
        screen.Children.Add(tourPicture);
        tourBuffer=TL(help,17,Dim54,true,true);tourBuffer.TextAlignment=TextAlignment.Center;
        screen.Children.Add(tourBuffer);
        DirectorAttach(screen);
        tourShownLeft=tourShownRight=-1;
        tourScore=selected==null?null:TL(active&&TourEmbedded(hall.watch)?"—":selected.leftWins+"   :   "+selected.rightWins,21,White54,true);
        if(active&&viewSession?.Player!=null&&viewStream==hall.watch.stream)TourFrame(null,EventArgs.Empty);
        var controls=TH();
        if(active){
            if(viewSession?.TournamentScreen==true||tourDesk==e.id){
                var mute=TA(tourMute?TT("Включить звук","Unmute"):TT("Без звука","Mute"),()=>{
                    if(tourLeavePending)return;
                    tourMute=!tourMute;
                    if(viewSession?.Player!=null)viewSession.Player.Volume=tourMute?0:65;
                    TourRender(true);
                });
                controls.Children.Add(mute);
            }else tourBuffer.Text=TT("Бой открыт в окне FBNeo","Match open in FBNeo");
            controls.Children.Add(TA(TT("Остановить","Stop"),TourStopFromControl));
        }else if(selected!=null&&selected.live&&!TourIn(selected)){
            var watch=TA(Lang.Get("Смотреть бой"),()=>TourWatch(e,selected),true);
            watch.IsEnabled=!tourLeavePending&&tourWatchRequest=="";
            controls.Children.Add(watch);
        }
        string status=selected!=null?Lang.Get("Стол")+" "+selected.table+"   /   "+TourStage(selected.stage)+" "+selected.round+"   /   FT"+selected.target:
            TT("Прямой эфир","Live coverage");
        var tools=DirectorTools();
        if(tourLeavePending||active&&!TourEmbedded(hall.watch)){
            tools.Visibility=Visibility.Collapsed;
            obs.IsEnabled=false;
        }
        var bottom=TS(TM(TG("* Auto",TL(status,14,Dim54,true),controls),3,7,0,0),TM(tools,3,4));
        var scoreboard=selected==null?TL(e.name,17,White54,true):(FrameworkElement)TG("* Auto *",
            TL(TourName(e,selected.left),17,Ice54,true),TM(tourScore,15,0,15),
            new TextBlock{Text=TourName(e,selected.right),FontSize=17,Foreground=BrushOf("#FF98AC"),FontWeight=FontWeights.Bold,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,TextTrimming=TextTrimming.CharacterEllipsis});
        var layout=TD(TM(scoreboard,5,4,5,12),TB(screen,"#070A0F",0),bottom);
        return TG("0.94* 14 2.6* 14 255",TB(TourChat(e),Surface54,10),null,layout,null,CastSide(e,tables));
    }
}
}
