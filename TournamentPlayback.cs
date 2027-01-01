using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Next {
// Only controller input and frame indices are embedded. The worker rebuilds
// the game from frame zero with the ROMs already verified by GameSetup.
internal sealed class DemoRecording {
    internal readonly int First,Frames,Seconds,Winner;
    internal readonly string Left,Right;
    internal readonly byte[] Input;
    const double Rate=59.59;
    DemoRecording(BinaryReader r){
        Winner=r.ReadInt32();
        if(Winner!=1&&Winner!=2)throw new InvalidDataException();
        First=r.ReadInt32();
        int end=r.ReadInt32();
        if(First<0||end>36000||end-First<60)throw new InvalidDataException();
        Frames=end-First;
        Seconds=(int)Math.Ceiling(Frames/Rate)+1;
        Left=r.ReadString();Right=r.ReadString();
        if(Left.Length>16||Right.Length>16)throw new InvalidDataException();
        Input=r.ReadBytes(end*4);
        if(Input.Length!=end*4)throw new EndOfStreamException();
        for(int i=1;i<Input.Length;i+=2)
            if(Input[i]>0x1f)throw new InvalidDataException();
    }
    static readonly Lazy<DemoRecording[]> reels=new Lazy<DemoRecording[]>(Read);
    static DemoRecording[] Read(){
        var slots=new DemoRecording[24];
        using(var file=typeof(DemoRecording).Assembly.GetManifestResourceStream("arcade.DemoMatches.gz")){
            if(file==null)return null;
            try{
                using(var zip=new GZipStream(file,CompressionMode.Decompress))
                using(var r=new BinaryReader(zip)){
                    if(r.ReadInt32()!=0x314D4453)return null;
                    if(r.ReadInt32()!=slots.Length)return null;
                    for(int i=0;i<slots.Length;i++)slots[i]=new DemoRecording(r);
                    if(zip.ReadByte()!=-1)return null;
                }
            }catch(InvalidDataException){return null;}catch(IOException){return null;}
        }
        return slots;
    }
    internal static DemoRecording For(TourMatch m,int winner){
        if(m==null||m.id<1||m.id>8||m.gameWinners==null||reels.Value==null)return null;
        int n=m.gameWinners.Length;
        if(n>=3){
            // The archive has three recordings per original FT2 pairing.
            // Longer sets reuse another pairing's recording with the exact winning side.
            if(m.target!=3||n>=5)return null;
            int start=((m.id-1)*3+(n-2)*7)%reels.Value.Length;
            for(int i=0;i<reels.Value.Length;i++){
                int pos=(start+i)%reels.Value.Length;
                if(pos/3!=m.id-1&&reels.Value[pos].Winner==winner)return reels.Value[pos];
            }
            return null;
        }
        var tape=reels.Value[(m.id-1)*3+n];
        return tape?.Winner==winner?tape:null;
    }
    internal static int Duration(TourMatch m,int winner)=>For(m,winner)?.Seconds??20;
    internal int Frame(int seconds,long ms)=>Math.Min(Frames-1,(int)((seconds+ms/1000.0)*Rate));
}

internal sealed partial class Shell {
    sealed class DemoDecoder {
        internal readonly Session Worker=new Session(-2,0,null);
        internal int Match,Game;
        internal DemoRecording Recording;
        internal bool Run,Failed;
        internal long Started,SyncAfter;
        internal bool Same(TourMatch m)=>Match==m.id&&Game==m.gameWinners.Length&&
            Recording==DemoRecording.For(m,TournamentDemo.WinnerFor(m))&&(!Run||m.state=="playing");
    }
    readonly List<DemoDecoder> demoDecoders=new List<DemoDecoder>();
    readonly DispatcherTimer demoVideo=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
    int demoMain;
    bool demoSilent,demoOwnsMusic;
    long demoEpoch,demoBorn;
    long DemoNow=>demoEpoch+(age.ElapsedMilliseconds-demoBorn)/1000;
    Image demoPicture;
    TextBlock demoBuffer,demoTime;
    Window demoOutput;
    string demoProblem;
    TourMatch DemoSelected=>demoCup?.Event.matches.FirstOrDefault(m=>m.id==demoMain&&DemoActive(m));
    static bool DemoActive(TourMatch m)=>m.state=="called"||m.state=="playing";
    bool DemoWatching=>tourView=="demo"&&page=="Tournaments"&&demoCup!=null&&
        (demoPanel=="live"||DirectorInDemo||demoOutput!=null||directorWindowId=="local-demo")&&!closing&&!quitting&&current==null&&!IsViewing&&
        offer==null&&!SearchBusy&&TourRunning(demoCup.Event);
    int DemoFrameAt(TourMatch m,DemoRecording clip)=>m.state!="playing"?0:
        clip.Frame(demoCup.SecondsPlayed(m),Math.Max(0,age.ElapsedMilliseconds-demoBorn-(demoCup.Event.now-demoEpoch)*1000));
    void DemoOutputOpen(){
        if(!DemoWatching)return;
        TourShowOutput();
        if(demoOutput!=tourOutput){
            demoOutput=tourOutput;
            demoOutput.Closed+=(s,e)=>{if(ReferenceEquals(s,demoOutput))demoOutput=null;};
        }
        DemoPaint(null,EventArgs.Empty);
    }
    void DemoStopPlayback(bool leave){
        if(leave)demoFailures.Clear();
        if(tourView=="demo"||directorWindowId=="local-demo"){
            DirectorClearFrame();
            if(leave&&directorWindowId=="local-demo")directorWindow?.Close();
        }
        demoVideo.Stop();
        demoVideo.Tick-=DemoPaint;
        foreach(var d in demoDecoders)d.Worker.Stop();
        if(demoPicture!=null)demoPicture.Source=null;
        if(demoOutput!=null){
            TourClearOutput();
            if(leave)demoOutput.Close();
        }
        if(demoOwnsMusic){
            demoOwnsMusic=false;
            if(!closing&&!quitting&&current==null&&!IsViewing)ResumeAfterGame();
        }
    }
    // Called even while closing. Only the worker that this window created may
    // be retired. A replay decoder has no need for the profile's network slot.
    void DemoHousekeeping(){
        if(!DemoWatching&&(demoVideo.IsEnabled||demoOutput!=null||demoDecoders.Count!=0))DemoStopPlayback(true);
        if(demoDecoders.Count==0)return;
        for(int i=demoDecoders.Count-1;i>=0;i--){
            var d=demoDecoders[i];

            if(!d.Worker.Stopping){
                d.Worker.Tick();
                if(d.Worker.Stopping)d.Failed=true;
            }
            if(d.Worker.Stopping){
                d.Worker.Tick();
                if(!d.Worker.Ended)continue;
                d.Worker.Dispose();
                demoDecoders.RemoveAt(i);
                if(d.Failed&&DemoWatching&&demoCup.Event.matches.Any(m=>DemoActive(m)&&d.Same(m)))
                    demoFailures.Add(d.Recording);
            }
        }
    }
    bool demoSingle;
    readonly HashSet<DemoRecording> demoFailures=new HashSet<DemoRecording>();
    void DemoPrepareView(TourEvent e){
        demoPicture=null;demoBuffer=demoTime=null;
        if(DemoSelected==null){
            var pick=e.matches.Where(DemoActive).OrderByDescending(m=>m.state=="playing")
                .ThenBy(m=>m.table).FirstOrDefault();
            demoMain=pick?.id??0;
        }
        if(!DemoWatching||demoMain==0)DemoStopPlayback(!TourRunning(e));
        else {
            foreach(var d in demoDecoders)
                if(!d.Worker.Stopping&&(demoSilent||d.Match!=demoMain))d.Worker.Player.Volume=0;
            if(demoOutput!=null)TourClearOutput();
        }
    }
    void DemoFeedTick(){
        if(!DemoWatching||demoMain==0)return;
        var active=demoCup.Event.matches.Where(DemoActive).OrderByDescending(m=>m.id==demoMain).ToArray();
        // On a memory-constrained machine fall back to the selected table.
        // On a switch it will seek to that table's running game clock.
        int limit=active.Length;
        if(limit>1&&!demoSingle&&!TourWarmMemory())demoSingle=true;
        if(demoSingle)limit=1;
        foreach(var d in demoDecoders){
            if(!active.Take(limit).Any(d.Same)){
                d.Worker.Stop();
                continue;
            }
            if(!d.Worker.Stopping&&d.Match!=demoMain)d.Worker.Player.Volume=0;
        }

        foreach(var m in active.Take(limit)){
            var clip=DemoRecording.For(m,TournamentDemo.WinnerFor(m));
            if(clip==null||demoFailures.Contains(clip))continue;
            var d=demoDecoders.FirstOrDefault(x=>!x.Worker.Stopping&&x.Same(m));
            bool run=m.state=="playing";
            int target=DemoFrameAt(m,clip);
            long now=age.ElapsedMilliseconds;
            if(d==null){
                if(demoDecoders.Count>=limit)break;
                if((demoProblem=Session.Check(-2))!=null)break;
                d=new DemoDecoder{Match=m.id,Game=m.gameWinners.Length,Recording=clip,Run=run,Started=now};
                try{
                    d.Worker.StartDemoReplay(clip.Input,clip.First,target,run);
                    demoDecoders.Add(d);
                }catch(Exception err)when(err is IOException||err is InvalidOperationException||err is UnauthorizedAccessException||
                    err is System.ComponentModel.Win32Exception||err is ArgumentException){
                    d.Worker.Dispose();
                    demoFailures.Add(clip);
                }
                continue;
            }
            var player=d.Worker.Player;
            player.Poll();
            if(player.Frame<0&&now-d.Started>20000){
                d.Failed=true;
                d.Worker.Stop();
                continue;
            }
            // Catch up at most once per second after startup, a step, or a
            // delayed render tick. Never restart a finished tape on unmute.
            if(run&&(!d.Run||(!player.Pending&&!player.Seeking&&player.Frame>=0&&now>=d.SyncAfter&&
                Math.Abs(target-player.Frame)>24))){
                player.Send(target,true,100,0,-1,-1);
                d.Run=true;
                d.SyncAfter=now+1000;
            }
            bool audible=m.id==demoMain&&run&&!demoSilent&&!player.Pending&&!player.Seeking;
            player.Volume=audible?65:0;
        }
        if(!demoDecoders.Any(d=>!d.Worker.Stopping)){
            DemoStopPlayback(false);
            DemoPaint(null,EventArgs.Empty);
            return;
        }
        if(!demoVideo.IsEnabled){
            if(!suspended){PauseForGame();demoOwnsMusic=true;}
            demoVideo.Tick+=DemoPaint;
            demoVideo.Start();
        }
        DemoPaint(null,EventArgs.Empty);
    }
    void DemoPaint(object sender,EventArgs args){
        if(!DemoWatching){
            if(demoBuffer!=null)demoBuffer.Text=TT("Сначала завершите другую игру, поиск или просмотр.","Finish your game, queue or other stream first.");
            return;
        }
        var m=DemoSelected;
        if(m==null)return;
        var d=demoDecoders.FirstOrDefault(x=>!x.Worker.Stopping&&x.Same(m));
        var player=d?.Worker.Player;
        player?.Poll();
        bool ready=d!=null&&d.Run&&player.Frame>=0&&!player.Seeking&&
            Math.Abs(DemoFrameAt(m,d.Recording)-player.Frame)<=36;
        var image=ready?player.Image:null;
        if(demoOutput!=null&&tourOutputPicture!=null)tourOutputPicture.Source=image;
        if(ready){CastArrived(m.id);DirectorShowFrame(player,demoPicture!=null);}
        else if(directorFrame!=null)DirectorClearFrame();
        if(demoPicture==null)return;
        demoPicture.Source=image;
        demoBuffer.Visibility=ready?Visibility.Collapsed:Visibility.Visible;
        if(!ready){
            if(m.state=="called")demoBuffer.Text=(m.reason=="reconnect"?TT("Обрыв связи","Disconnected"):TT("Игроки готовятся","Getting ready"))+"   "+DemoRemaining(m.until);
            else if(demoFailures.Contains(DemoRecording.For(m,TournamentDemo.WinnerFor(m)))||DemoRecording.For(m,TournamentDemo.WinnerFor(m))==null)
                demoBuffer.Text=TT("Не удалось воспроизвести бой. Повторите запуск.","Cannot play this recording. Try again.");
            else if(d==null)demoBuffer.Text=demoProblem??TT("Подготовка записи…","Preparing recording…");
            else demoBuffer.Text=TT("Подключаемся к бою…","Joining the fight…");
        }
        int elapsed=demoCup.SecondsPlayed(m);
        string clock=(elapsed/60).ToString("00")+":"+(elapsed%60).ToString("00");
        if(demoTime!=null&&demoTime.Text!=clock)demoTime.Text=clock;
    }
    Button DemoWatchButton(TourMatch m){
        var watch=ManageButton(Lang.Get("Смотреть бой"),()=>DemoChoose(m),true);
        AutomationProperties.SetAutomationId(watch,"DemoWatch_"+m.id);
        return watch;
    }
    void DemoChoose(TourMatch m){
        if(tourView!="demo"||demoCup==null||!demoCup.Event.matches.Contains(m)||!DemoActive(m))return;
        if(m.id!=demoMain||demoPicture==null)CastStart(demoCup.Event,m);
        demoMain=m.id;
        demoFailures.Remove(DemoRecording.For(m,TournamentDemo.WinnerFor(m)));
        demoLog="";
        DemoTab("live");
    }
    FrameworkElement DemoTableCard(TourEvent e,TourMatch m){
        bool main=m.id==demoMain;
        var tag=TL(m.reason=="reconnect"?TT("Обрыв","Offline"):m.state=="called"?TT("Подготовка","Getting ready"):
            main?TT("В эфире","On air"):TourStatus(m.state),12,m.state=="called"?Gold54:Green54,true);
        var tape=DemoRecording.For(m,TournamentDemo.WinnerFor(m));
        var head=TG("* Auto Auto",TL(Lang.Get("Стол")+" "+m.table+"  /  FT"+m.target,12,Dim54,true),
            TM(DirectorClock(m),4,0,9),tag);
        UIElement Side(string id,int wins,string color){
            var p=e.players.First(x=>x.id==id);
            return TM(TG("32 * Auto",TreeAvatar(p,24),TL(p.name,15,color,true),
                TM(TL(wins.ToString(),16,White54,true),4)),0,5);
        }
        var fighters=TG("* Auto",TL(tape==null?"":tape.Left+"    vs    "+tape.Right,12,Dim54),
            TL(TT("Зрители ","Viewers ")+m.watchers,12,Dim54));
        var card=TB(TS(head,Side(m.left,m.leftWins,Ice54),Side(m.right,m.rightWins,"#FF98AC"),TM(fighters,0,2)),
            main?"#162E3E":Surface54,8,7,main?Ice54:Line54);
        var select=TA("",()=>DemoChoose(m));
        select.Height=double.NaN;select.Margin=select.Padding=new Thickness(0);
        select.HorizontalAlignment=HorizontalAlignment.Stretch;select.VerticalAlignment=VerticalAlignment.Stretch;
        select.ToolTip=Lang.Get("Смотреть бой")+"   ·   "+TourName(e,m.left)+" vs "+TourName(e,m.right);
        select.Cursor=System.Windows.Input.Cursors.Hand;
        AutomationProperties.SetName(select,select.ToolTip.ToString());
        AutomationProperties.SetAutomationId(select,"DemoSelect_"+m.id);
        card.IsHitTestVisible=false;
        var layer=new Grid();
        layer.Children.Add(select);layer.Children.Add(card);
        select.MouseEnter+=(s,k)=>card.BorderBrush=BrushOf(Ice54);
        select.MouseLeave+=(s,k)=>card.BorderBrush=BrushOf(main?Ice54:Line54);
        return TM(layer,0,0,4,6);
    }
    FrameworkElement DemoLive(TourEvent e){
        var selected=DemoSelected;
        if(selected==null){
            if(e.state=="done")return TournamentPodium(e);
            string reason=e.frozen?TT("Все игры остановлены","All games suspended"):
                e.state=="cancelled"||e.state=="open"||e.state=="paused"?DemoStatus(e):
                TT("Сейчас нет активных боёв","No active matches");
            var help=TS(TL(reason,19,White54,true),TM(ManageButton(DemoStaff?TT("Управление","Manage"):TT("Обзор","Overview"),()=>DemoTab(DemoStaff?"staff":"overview")),0,14));
            help.HorizontalAlignment=HorizontalAlignment.Center;help.VerticalAlignment=VerticalAlignment.Center;
            return TG("220 12 * 12 254",DemoChat(e,true),null,TB(help,Ink54,16),null,CastSide(e,null));
        }
        var list=e.matches.Where(DemoActive).OrderBy(m=>m.table).ToArray();
        var cards=TS();cards.VerticalAlignment=VerticalAlignment.Top;
        foreach(var m in list)cards.Children.Add(DemoTableCard(e,m));
        var heading=TM(TL(TT("Столы","Tables")+"   "+list.Length+" / "+e.tables,16,White54,true),1,3,0,12);
        var obs=TA(TT("Окно для OBS","OBS output"),DemoOutputOpen,true);
        AutomationProperties.SetAutomationId(obs,"DemoObs");
        obs.ToolTip=TT("Только игра, без интерфейса клиента. Esc закрывает окно.","Game only. Esc closes the output window.");
        var side=TD(heading,tourScroll=TScroll(cards),TS(TM(obs,0,6,4),CastObsButton()));
        var screen=new Grid{Background=BrushOf("#070A0F"),ClipToBounds=true};
        demoPicture=new Image{Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(demoPicture,BitmapScalingMode.NearestNeighbor);
        demoBuffer=TL(TT("Подготовка записи…","Preparing recording…"),16,Dim54,true,true);
        demoBuffer.TextAlignment=TextAlignment.Center;
        screen.Children.Add(demoPicture);screen.Children.Add(demoBuffer);
        DirectorAttach(screen);
        var right=TL(TourName(e,selected.right),18,"#FF98AC",true);
        right.TextAlignment=TextAlignment.Right;
        var top=TG("* Auto *",TL(TourName(e,selected.left),18,Ice54,true),
            TL(selected.leftWins+"   :   "+selected.rightWins,21,White54,true),right);
        var buttons=TH();
        var mute=ManageButton(demoSilent?TT("Включить звук","Unmute"):TT("Без звука","Mute"),()=>{
            demoSilent=!demoSilent;TourRender(true);
        });
        AutomationProperties.SetAutomationId(mute,"DemoMute");
        buttons.Children.Add(mute);
        if(DemoStaff)buttons.Children.Add(ManageButton(TT("Управлять","Manage"),()=>DemoTab("staff",selected.id)));
        demoTime=TL("00:00",15,White54,true);
        string info=Lang.Get("Стол")+" "+selected.table+"   /   "+TT("Игра ","Game ")+(selected.gameWinners.Length+1)+
            "   /   "+DemoStage(selected);
        var bottom=TS(TG("Auto 12 * Auto",demoTime,null,TL(info,14,Dim54,true),buttons),DirectorTools());
        var main=TD(TM(top,5,0,5,9),TB(screen,"#070A0F",0),TM(bottom,2,9));
        DemoPaint(null,EventArgs.Empty);
        return TG("220 12 * 12 254",DemoChat(e,true),null,main,null,CastSide(e,side));
    }
}
}
