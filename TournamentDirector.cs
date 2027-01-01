using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // All the spectator surfaces share the same decoder. OBS only receives
    // the original bitmap. Optional annotations live on WPF siblings of it.
    bool directorInputs,directorBoxes,manageTree;
    int directorPick,directorInline;
    string directorEvent="";
    Window directorWindow;
    string directorWindowId="";
    Button directorSound;
    Image directorPicture;
    TextBlock directorMessage,directorNames,directorStamp;
    SpectatorOverlay directorLayers,deskLayers;
    ReplayBridge directorFrame;
    readonly List<KeyValuePair<TourMatch,TextBlock>> directorClocks=new List<KeyValuePair<TourMatch,TextBlock>>();
    readonly List<Button> directorToggles=new List<Button>();
    readonly List<Button> windowToggles=new List<Button>();

    // Owned windows would disappear when the client is minimized. Instead
    // stack just our floating views above the active client, without making
    // them system-wide topmost or taking keyboard focus from the chat.
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    readonly List<Window> tourFloats=new List<Window>();
    bool tourStackPending;
    void TrackTourFloat(Window window){
        if(tourFloats.Count==0){
            Activated+=QueueTourStack;
            PreviewMouseDown+=QueueTourStack;
        }
        tourFloats.Add(window);
        window.Activated+=(s,a)=>{
            tourFloats.Remove(window);
            tourFloats.Add(window);
        };
        window.Closed+=(s,a)=>{
            tourFloats.Remove(window);
            if(tourFloats.Count!=0)return;
            Activated-=QueueTourStack;
            PreviewMouseDown-=QueueTourStack;
        };
    }
    void QueueTourStack(object sender,EventArgs args){
        if(tourStackPending||closing||quitting)return;
        tourStackPending=true;
        // Let Windows finish bringing the client forward first. Repeated
        // clicks can raise it even when it already has keyboard focus.
        Dispatcher.BeginInvoke(new Action(()=>{
            tourStackPending=false;
            if(!IsActive||!IsEnabled||WindowState==WindowState.Minimized||closing||quitting)return;
            const uint noSize=0x1,noMove=0x2,noActivate=0x10,noOwnerZOrder=0x200;
            var after=IntPtr.Zero; // HWND_TOP, then behind the last active view
            for(int i=tourFloats.Count-1;i>=0;i--){
                var w=tourFloats[i];
                if(!w.IsVisible||w.WindowState==WindowState.Minimized)continue;
                var handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;
                if(handle!=IntPtr.Zero&&SetWindowPos(handle,after,0,0,0,0,noSize|noMove|noActivate|noOwnerZOrder))
                    after=handle;
            }
        }));
    }

    string DirectorElapsed(TourMatch m){
        if(m==null)return "—";
        if(m.state=="called")return tourView=="demo"?DemoRemaining(m.until):TourClock(m.until,false);
        if(m.state!="playing")return "—";
        long sec;
        if(tourView=="demo"&&demoCup!=null)sec=demoCup.SecondsPlayed(m);
        else if(m.liveSince>0)sec=Math.Max(0,NowTour-m.liveSince);
        else return "—";
        return (sec>=3600?(sec/3600)+":":"")+((sec/60)%60).ToString("00")+":"+(sec%60).ToString("00");
    }
    TextBlock DirectorClock(TourMatch m){
        var label=TL(DirectorElapsed(m),13,Gold54,true);
        label.ToolTip=m.state=="called"?TT("До старта","Time to start"):
            tourView=="demo"?TT("Время игры","Game time"):TT("Время за столом","Time at table");
        AutomationProperties.SetAutomationId(label,"TableClock_"+m.id);
        directorClocks.Add(new KeyValuePair<TourMatch,TextBlock>(m,label));
        return label;
    }
    void DirectorTick(){
        if(directorWindow!=null&&(page!="Tournaments"||
            (tourView=="demo"?demoCup?.Event.id:tourView=="event"?tourEvent?.id:null)!=directorWindowId))
            directorWindow.Close();
        if(page!="Tournaments")return;
        foreach(var item in directorClocks){
            var value=DirectorElapsed(item.Key);
            if(value!=item.Value.Text)item.Value.Text=value;
        }
        if(directorWindow==null)return;
        var local=tourView=="demo";
        var e=local?demoCup.Event:tourEvent;
        var sound=(local?demoSilent:tourMute)?TT("Включить звук","Unmute"):TT("Без звука","Mute");
        if(directorSound.Content as string!=sound)directorSound.Content=sound;
        var m=local?DemoSelected:e.matches.FirstOrDefault(x=>x.id==(tourWatchRequest!=""?tourRequestMatch:hall?.watch?.tourMatch));
        string header=TT("Ожидание трансляции","Waiting for a feed"),stamp="";
        if(m!=null){
            bool synced=!local&&tourShownLeft>=0&&tourShownRight>=0&&tourWatchRequest==""&&
                viewStream==hall?.watch?.stream&&directorPicture.Source!=null;
            header=TourName(e,m.left)+"    "+(synced?tourShownLeft:m.leftWins)+" : "+
                (synced?tourShownRight:m.rightWins)+"    "+TourName(e,m.right);
            stamp=Lang.Get("Стол")+" "+m.table+"     "+DirectorElapsed(m);
        }else DirectorClearFrame();
        if(directorNames.Text!=header){
            directorNames.Text=header;directorWindow.Title="SF3 Next   /   "+header;
        }
        if(directorStamp.Text!=stamp)directorStamp.Text=stamp;
    }
    void DirectorResetView(){
        directorClocks.Clear();directorToggles.Clear();deskLayers=null;
        if(directorWindow==null)directorFrame=null;
    }
    void DirectorClearFrame(){
        directorFrame=null;
        deskLayers?.Update(null,false,false);
        directorLayers?.Update(null,false,false);
        if(directorPicture!=null){
            directorPicture.Source=null;
            directorMessage.Visibility=Visibility.Visible;
        }
    }
    void DirectorShowFrame(ReplayBridge player,bool embedded){
        if(player==null){DirectorClearFrame();return;}
        directorFrame=player;
        if(embedded)deskLayers?.Update(player,directorInputs,directorBoxes);
        if(directorPicture==null)return;
        if(directorPicture.Source!=player.Image)directorPicture.Source=player.Image;
        directorMessage.Visibility=Visibility.Collapsed;
        directorLayers.Update(player,directorInputs,directorBoxes);
    }
    void DirectorMark(Button b){
        bool active=(bool)b.Tag?directorInputs:directorBoxes;
        b.Foreground=BrushOf(active?Gold54:Dim54);
        b.Background=BrushOf(active?"#283D50":Surface54);
        b.BorderBrush=BrushOf(active?"#588AB2":Line54);
        string label=(bool)b.Tag?TT("Нажатия","Inputs"):TT("Хитбоксы","Hitboxes");
        b.Content=(active?"✓  ":"")+label;
        AutomationProperties.SetName(b,label+(active?TT(" включены"," on"):TT(" выключены"," off")));
    }
    WrapPanel DirectorTools(bool detached=false){
        var group=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        foreach(bool input in new[]{true,false}){
            var b=ManageButton("",()=>{
                if(input)directorInputs=!directorInputs;else directorBoxes=!directorBoxes;
                foreach(var item in directorToggles)DirectorMark(item);
                foreach(var item in windowToggles)DirectorMark(item);
                if(directorFrame!=null)DirectorShowFrame(directorFrame,true);
            });
            b.Tag=input;
            b.Width=105;
            AutomationProperties.SetAutomationId(b,(detached?"Window":"Desk")+(input?"Inputs":"Boxes"));
            (detached?windowToggles:directorToggles).Add(b);
            DirectorMark(b);
            group.Children.Add(b);
        }
        if(!detached){
            var pop=ManageButton(TT("В окне  ↗","Pop out  ↗"),DirectorOpen);
            AutomationProperties.SetAutomationId(pop,"WatchWindow");
            group.Children.Add(pop);
        }
        return group;
    }
    void DirectorAttach(Grid screen){
        deskLayers=new SpectatorOverlay{IsHitTestVisible=false};
        screen.Children.Add(deskLayers);
        CastAttach(screen);
    }
    void DirectorOpen(){
        if(tourView!="demo"&&tourLeavePending)return;
        if(directorWindow!=null){
            if(directorWindow.WindowState==WindowState.Minimized)directorWindow.WindowState=WindowState.Normal;
            directorWindow.Activate();return;
        }
        var e=tourView=="demo"?demoCup?.Event:tourEvent;
        if(e==null)return;
        directorWindowId=e.id;
        directorPicture=new Image{Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(directorPicture,BitmapScalingMode.NearestNeighbor);
        directorNames=TL("",16,White54,true);
        directorStamp=TL("",14,Gold54,true);
        directorMessage=TL(TT("Ожидание трансляции","Waiting for a feed"),16,Dim54,true);
        directorMessage.HorizontalAlignment=HorizontalAlignment.Center;
        var area=new Grid{Background=Brushes.Black,ClipToBounds=true};
        area.Children.Add(directorPicture);
        directorLayers=new SpectatorOverlay{IsHitTestVisible=false};
        area.Children.Add(directorLayers);area.Children.Add(directorMessage);
        CastAttach(area,true);
        var head=TM(TG("* Auto",directorNames,directorStamp),14,10,14,10);
        var audio=ManageButton("",()=>{
            if(tourView=="demo"){
                demoSilent=!demoSilent;
                DemoFeedTick();
            }else{
                if(tourLeavePending)return;
                tourMute=!tourMute;
                if(viewSession?.Player!=null)viewSession.Player.Volume=tourMute?0:65;
            }
            TourRender(true);DirectorTick();
        });
        directorSound=audio;
        AutomationProperties.SetAutomationId(audio,"WindowSound");
        var keys=TM(TG("Auto Auto * Auto",DirectorTools(true),audio,null,TL(TT("F11   Во весь экран","F11   Full screen"),13,Dim54)),10,5,14,5);
        var bounds=SystemParameters.WorkArea;
        var win=new Window{Title="SF3 Next",WindowStyle=WindowStyle.SingleBorderWindow,
            ResizeMode=ResizeMode.CanResize,ShowActivated=!Preview,MinWidth=550,MinHeight=320,
            Width=Math.Min(990,bounds.Width*0.87),Height=Math.Min(682,bounds.Height*0.88),
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=BrushOf(Ink54),
            Content=TD(head,area,keys),UseLayoutRounding=true};
        directorWindow=win;
        var old=WindowState.Normal;
        void Full(){
            if(win.WindowStyle==WindowStyle.None){
                win.WindowState=WindowState.Normal;
                win.WindowStyle=WindowStyle.SingleBorderWindow;win.ResizeMode=ResizeMode.CanResize;
                win.WindowState=old;head.Visibility=keys.Visibility=Visibility.Visible;
            }else{
                old=win.WindowState;win.WindowState=WindowState.Normal;
                win.WindowStyle=WindowStyle.None;win.ResizeMode=ResizeMode.NoResize;
                head.Visibility=keys.Visibility=Visibility.Collapsed;win.WindowState=WindowState.Maximized;
            }
        }
        area.MouseLeftButtonDown+=(s,a)=>{if(a.ClickCount==2){Full();a.Handled=true;}};
        win.PreviewKeyDown+=(s,a)=>{
            if(a.Key==Key.F11||a.Key==Key.Escape&&win.WindowStyle==WindowStyle.None){
                if(!a.IsRepeat)Full();a.Handled=true;
            }else if(a.Key==Key.Escape&&!a.IsRepeat){a.Handled=true;win.Close();}
        };
        Closed+=DirectorClose;
        win.Closed+=(s,a)=>{
            Closed-=DirectorClose;
            CastDetach(ref castPopCover);castWindowScreen=null;
            windowToggles.Clear();directorWindow=null;directorWindowId="";
            directorLayers=null;directorSound=null;directorPicture=null;directorNames=directorMessage=directorStamp=null;
        };
        if(Preview){
            win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=win.Top=-30000;
        }
        TrackTourFloat(win);
        win.Show();DirectorTick();
        if(tourView=="demo")DemoPaint(null,EventArgs.Empty);
        else TourFrame(null,EventArgs.Empty);
    }
    void DirectorClose(object sender,EventArgs e)=>directorWindow?.Close();
    bool DirectorInDemo=>demoPanel=="staff"&&manageTree&&directorEvent==demoCup?.Event.id&&
        directorInline>0&&directorInline==directorPick&&directorPick==demoMain;
    bool DirectorCanWatch(TourEvent e,TourMatch m)=>InDemo(e)?DemoActive(m):
        m.state=="playing"&&m.live&&!TourIn(m);
    void DirectorSelect(TourEvent e,TourMatch m,bool play,bool pop){
        if(!InDemo(e)&&(tourView!="event"||e.id!=tourEvent?.id||tourTab!="staff"))return;
        // Don't move the selection while a different table request is in
        // flight. The server may reject it, leaving the old stream active.
        if(!InDemo(e)&&play){
            if(tourWatchRequest!=""||tourLeavePending||changingView){
                TourNotice(TT("Дождитесь переключения стола.","Wait for the table switch."));return;
            }
            if(TourIsWatching(e)&&!TourEmbedded(hall.watch)){
                TourNotice(TT("Закройте просмотр в FBNeo и выберите стол заново.","Close the FBNeo viewer and select the table again."));return;
            }
            if(!TourIsWatching(e)||hall.watch.tourMatch!=m.id){
                TourWatch(e,m,null,true);
                if(tourWatchRequest!=e.id||tourRequestMatch!=m.id)return;
            }
        }
        if(!manageTree||directorPick!=m.id)manageExtra=0;
        manageTree=true;managePick="";manageRoster=false;
        manageExtraTab="";directorEvent=e.id;directorPick=m.id;directorInline=play?m.id:0;
        if(play&&InDemo(e)){
            if(demoMain!=m.id)CastStart(e,m);
            demoMain=m.id;demoFailures.Clear();demoLog="";
        }
        TourRender();
        if(pop&&directorInline>0)DirectorOpen();
    }
    void DirectorTree(TourEvent e){
        manageExtraTab="";manageTree=true;managePick="";manageRoster=false;manageExtra=0;
        directorPick=directorInline=InDemo(e)?(DemoWatching?demoMain:0):
            TourIsWatching(e)&&TourEmbedded(hall.watch)?hall.watch.tourMatch:0;
        directorEvent=e.id;
        TourRender();
    }
    FrameworkElement DirectorPanel(TourEvent e,bool closed){
        var m=e.matches.FirstOrDefault(x=>x.id==directorPick)??
            e.matches.FirstOrDefault(x=>x.state=="playing"&&DirectorCanWatch(e,x))??
            e.matches.FirstOrDefault(x=>x.state=="called"||x.state=="review")??e.matches.First();
        directorPick=m.id;
        var tree=TournamentBracket(e,x=>DirectorSelect(e,x,DirectorCanWatch(e,x),false),side:true);
        var details=TS();
        details.VerticalAlignment=VerticalAlignment.Top;
        var title=TL(TT("Матч #","Match #")+m.id+"    /    "+TourStage(m.stage)+" "+m.round,14,Ice54,true);
        details.Children.Add(TM(TG("* Auto",title,m.state=="playing"?DirectorClock(m):null),3,0,9,7));
        bool can=DirectorCanWatch(e,m);
        bool show=can&&(InDemo(e)?DirectorInDemo:!tourLeavePending&&
            (tourWatchRequest!=""?tourWatchRequest==e.id&&tourRequestMatch==m.id:
                TourIsWatching(e)&&TourEmbedded(hall.watch)&&hall.watch.tourMatch==m.id));
        if(show){
            var surface=new Grid{Background=Brushes.Black,ClipToBounds=true,Height=213};
            var picture=new Image{Stretch=Stretch.Uniform,Tag=m.id};
            RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.NearestNeighbor);
            var loading=TL(TT("Подключаемся к бою…","Joining the fight…"),14,Dim54,true);
            loading.HorizontalAlignment=HorizontalAlignment.Center;
            surface.Children.Add(picture);surface.Children.Add(loading);
            DirectorAttach(surface);
            details.Children.Add(TM(TB(surface,"#070A0F",0),0,0,5,4));
            var tools=DirectorTools();
            var stop=ManageButton(TT("Стоп","Stop"),()=>{
                if(InDemo(e)){directorInline=0;directorWindow?.Close();DemoStopPlayback(true);TourRender();}
                else TourStopFromControl();
            });
            AutomationProperties.SetAutomationId(stop,"DirectorStop");
            tools.Children.Add(stop);
            details.Children.Add(TM(tools,0,0,0,6));
            if(InDemo(e)){
                demoPicture=picture;demoBuffer=loading;demoTime=null;DemoPaint(null,EventArgs.Empty);
            }else{
                tourPicture=picture;tourBuffer=loading;tourShownLeft=tourShownRight=-1;
                TourFrame(null,EventArgs.Empty);
            }
        }else if(can&&(InDemo(e)||!tourLeavePending)){
            var buttons=TH();
            DirectorButtons(buttons,e,m);details.Children.Add(TM(buttons,0,0,0,6));
        }
        details.Children.Add(ManagePair(e,m,closed,true));
        details.Children.Add(TM(TL(TT("Выберите пару в сетке для просмотра и судейства.",
            "Select a match in the bracket to watch or make a ruling."),13,Dim54,false,true),5,7,10));
        return TG("* 14 410",tree,null,tourScroll=TScroll(details));
    }
    void DirectorButtons(Panel buttons,TourEvent e,TourMatch m){
        var play=ManageButton(TT("Смотреть здесь","Watch here"),()=>DirectorSelect(e,m,true,false),true);
        var pop=ManageButton(TT("В окне  ↗","Pop out  ↗"),()=>DirectorSelect(e,m,true,true));
        AutomationProperties.SetAutomationId(play,"DirectorWatch_"+m.id);
        AutomationProperties.SetAutomationId(pop,"DirectorWindow_"+m.id);
        buttons.Children.Add(play);buttons.Children.Add(pop);
    }
}
}
